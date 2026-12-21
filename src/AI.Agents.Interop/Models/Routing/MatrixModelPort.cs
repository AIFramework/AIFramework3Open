using System.Runtime.CompilerServices;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using Serilog;

namespace AI.Agents.Interop.Models.Routing;

/// <summary>
/// Порт модели по матрице «модель × провайдер» — единственное место, где роль сопоставляется с моделью, а модель —
/// с провайдером. Порядок: режим вызова → цепочка пары «роль × режим» → допустимые ячейки (режим, условия,
/// выключение) → порядок от политики → вызов → при сбое следующая ячейка, затем следующая модель.
/// </summary>
/// <remarks>
/// <para>
/// Режим решается здесь и только здесь, до политики порядка: незнакомый режим — итог с кодом
/// <see cref="LlmFailure.UnknownMode"/>, пустая цепочка — <see cref="LlmFailure.RoleUnavailable"/>; ячейка, которой
/// нет в режиме, в запрос политики не попадает, а вернуть ее политика не может (отказ
/// <see cref="PolicyRefusal.ForeignCell"/>).
/// </para>
/// <para>
/// Запасные ячейки, выключение и повторы делает только этот порт; политика отвечает лишь за порядок, и ее ответ
/// проверяется. Переходить ли после сбоя, решает <see cref="ModelFallback"/>, как и без матрицы.
/// </para>
/// <para>
/// Итог: фактическая модель — <see cref="LlmAnswer.Model"/>, стоимость — <see cref="ModelUsage.Cost"/> по всем
/// попыткам (токены × цена ячейки), ячейка и отметки — <see cref="LlmAnswer.Routing"/>. Поток: следующая ячейка
/// берется, только если прежняя не отдала ни одного кадра.
/// </para>
/// </remarks>
internal sealed class MatrixModelPort : IModelPort
{
    private readonly ModelMatrix _matrix;
    private readonly Dictionary<ModelCell, IModelPort> _ports;
    private readonly RoutingOptions _options;
    private readonly ICellStateStore _state;
    private readonly ICellMeasurements _measurements;
    private readonly TimeProvider _time;
    private readonly ILogger? _log;

    public MatrixModelPort(ModelMatrix matrix, Func<ModelCell, IModelPort> portOf, RoutingOptions? options, ILogger? log)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        ArgumentNullException.ThrowIfNull(portOf);
        _matrix = matrix;
        _ports = new Dictionary<ModelCell, IModelPort>(ReferenceEqualityComparer.Instance);
        foreach (ModelCell cell in matrix.Cells.Where(c => c.Enabled))
            _ports[cell] = portOf(cell) ?? throw new ArgumentException($"Для ячейки {cell.Name} не дан порт.", nameof(portOf));

        _options = options ?? new RoutingOptions();
        if (_options.PolicyTimeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(options), _options.PolicyTimeout, "Предел времени политики должен быть больше нуля.");
        _time = _options.Time ?? TimeProvider.System;
        _state = _options.State ?? new InMemoryCellStateStore(_time);
        _measurements = _options.Measurements ?? new InMemoryCellMeasurements();
        _log = log;
    }

    private ILogger Logger => _log ?? Log.Logger;

    public async Task<LlmAnswer> AskAsync(ModelAsk ask, CancellationToken cancellationToken = default)
    {
        var call = new Call(this, ask);
        if (call.Refusal is { } refusal)
            return await call.RecordAsync(refusal, cancellationToken).ConfigureAwait(false);
        await foreach (ModelCell cell in call.CellsAsync(cancellationToken).ConfigureAwait(false))
        {
            long started = _time.GetTimestamp();
            LlmAnswer answer = await (OwnsSchema(ask)
                ? SchemaCall.AskAsync(_ports[cell], ask, cell.SchemaDelivery, cancellationToken)
                : _ports[cell].AskAsync(ask, cancellationToken)).ConfigureAwait(false);
            if (await call.AttemptAsync(cell, answer, started, firstFrame: null, shown: false, cancellationToken).ConfigureAwait(false))
                break;
        }

        return await call.RecordAsync(call.Final(), cancellationToken).ConfigureAwait(false);
    }

    public async IAsyncEnumerable<LlmChunk> StreamAsync(ModelAsk ask, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (OwnsSchema(ask))
        {
            // Значение по схеме отдается целиком после проверки: показанный кусок неверного ответа не забрать назад.
            yield return new LlmChunk.Final { Answer = await AskAsync(ask, cancellationToken).ConfigureAwait(false) };
            yield break;
        }

        var call = new Call(this, ask);
        if (call.Refusal is { } refusal)
        {
            yield return new LlmChunk.Final { Answer = await call.RecordAsync(refusal, cancellationToken).ConfigureAwait(false) };
            yield break;
        }

        await foreach (ModelCell cell in call.CellsAsync(cancellationToken).ConfigureAwait(false))
        {
            long started = _time.GetTimestamp();
            long? firstFrame = null;
            LlmAnswer? answer = null;
            await foreach (LlmChunk frame in _ports[cell].StreamAsync(ask, cancellationToken).ConfigureAwait(false))
            {
                if (frame is LlmChunk.Final final)
                {
                    answer = final.Answer;
                    break;
                }

                firstFrame ??= _time.GetTimestamp();
                yield return frame;
            }

            answer ??= new LlmAnswer { Status = LlmStatus.Failed, Failure = LlmFailure.Network, FailureDetail = $"Поток ячейки {cell.Name} кончился без итога." };
            bool done = await call.AttemptAsync(cell, answer, started, firstFrame, shown: firstFrame != null, cancellationToken).ConfigureAwait(false);
            if (done || firstFrame != null)
                break;
        }

        yield return new LlmChunk.Final { Answer = await call.RecordAsync(call.Final(), cancellationToken).ConfigureAwait(false) };
    }

    /// <summary>Схема есть, способ выдачи не выбран: автомат по схеме идет на каждую ячейку со способом ячейки.</summary>
    private static bool OwnsSchema(ModelAsk ask) => ask.Schema != null && ask.Delivery == null;

    /// <summary>
    /// Возможности первой допустимой ячейки роли: в режиме <see cref="ModelMatrix.DefaultMode"/>, а если там роль
    /// недоступна или режима нет — в первом по порядку файла режиме, где цепочка не пуста.
    /// </summary>
    public ModelCapabilities Describe(ModelRole role)
    {
        MatrixMode[] modes = [.. _matrix.Modes.OrderBy(m => m.Name == ModelMatrix.DefaultMode ? 0 : 1)];
        foreach (MatrixMode mode in modes)
            if (_matrix.ChainFor(role, mode.Name, taskKind: null).Cells is [ModelCell first, ..])
                return _ports[first].Describe(role);
        throw new InvalidOperationException($"Роль {role} недоступна ни в одном режиме матрицы: все ее цепочки пусты.");
    }

    /// <summary>Один вызов: план ячеек, попытки, итог.</summary>
    private sealed class Call(MatrixModelPort port, ModelAsk ask)
    {
        private readonly ModelAsk _ask = ask ?? throw new ArgumentNullException(nameof(ask));
        private readonly ChainRow _row = port._matrix.ChainFor(ask.Role, ask.Mode, ask.TaskKind);
        private readonly long _inputEstimate = (port._options.InputEstimate ?? RoutingOptions.EstimateInputTokens)(ask);
        private readonly List<RoutingMark> _marks = [];
        private readonly List<(decimal? Cost, string? Currency)> _costs = [];
        private ModelUsage? _spent;
        private LlmAnswer? _last;
        private ModelCell? _lastCell;
        private readonly List<CallAttempt> _attempts = [];

        /// <summary>
        /// Итог без вызова модели (<see cref="ChainRow.Refusal"/>): режима нет, вид не объявлен, роль в режиме недоступна;
        /// <see langword="null"/> — можно звать.
        /// </summary>
        public LlmAnswer? Refusal => _row.Refusal is { } failure ? Refused(failure, _row.RefusalText!) : null;

        /// <summary>Ячейки по порядку вызова; следующая модель планируется, только когда до нее дошло.</summary>
        public async IAsyncEnumerable<ModelCell> CellsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            ModelCell? nearest = null;
            DateTimeOffset nearestUntil = DateTimeOffset.MaxValue;
            bool admissibleSeen = false;
            foreach (IGrouping<string, ModelCell> model in _row.Cells.GroupBy(c => c.ModelId, StringComparer.Ordinal))
            {
                ModelCell[] admissible = [.. model.Where(Fits)];
                admissibleSeen |= admissible.Length > 0;
                var available = new List<ModelCell>();
                foreach (ModelCell cell in admissible)
                {
                    CellState state = await port._state.GetAsync(cell, cancellationToken).ConfigureAwait(false);
                    if (state.Available)
                        available.Add(cell);
                    else if (state.CoolingUntil is { } until && until < nearestUntil)
                        (nearest, nearestUntil) = (cell, until);
                }

                if (available.Count == 0)
                    continue;
                foreach (ModelCell cell in await OrderAsync(model.Key, available, cancellationToken).ConfigureAwait(false))
                    yield return cell;
            }

            if (!admissibleSeen)
                throw new InvalidOperationException(
                    $"В матрице нет допустимой ячейки для вызова роли {_ask.Role} в режиме {_row.Mode}: условия допуска, инструменты, окно контекста или предел ответа.");
            if (_last == null && nearest != null)
            {
                _marks.Add(RoutingMark.AllCellsCooling);
                yield return nearest;
            }
        }

        /// <summary>Учесть попытку; <see langword="true"/> — это итог вызова, дальше не идти.</summary>
        public async Task<bool> AttemptAsync(ModelCell cell, LlmAnswer answer, long started, long? firstFrame, bool shown, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(answer);
            decimal? cost = cell.CostOf(answer.Usage);
            _spent = ModelUsage.Sum(_spent, answer.Usage);
            _costs.Add((cost, cell.Price?.Currency));
            (CellFailure? failure, bool next, LlmAnswer result) = Judge(cell, answer, cost, shown);
            _last = result;
            _lastCell = cell;
            _attempts.Add(new CallAttempt
            {
                Cell = cell.Name, Status = result.Status, Failure = result.Failure, Structured = result.Structured, Detail = DetailOf(result),
            });

            if (failure != null || result.Status != LlmStatus.Failed)
                await port._state.ReportAsync(cell, failure, cancellationToken).ConfigureAwait(false);
            await port._measurements.RecordAsync(Measure(cell, answer, started, firstFrame, failure), cancellationToken).ConfigureAwait(false);

            if (next)
                port.Logger.Warning("Матрица моделей: роль {Role}, ячейка {Cell} — сбой {Failure}, переход дальше: {Text}",
                    _ask.Role.Name, cell.Name, failure, DetailOf(result));
            return !next;
        }

        /// <summary>Итог вызова: последняя попытка, расход и стоимость по всем попыткам, ячейка и отметки.</summary>
        public LlmAnswer Final()
        {
            LlmAnswer last = _last ?? throw new InvalidOperationException("Ни одна ячейка не вызвана.");
            string[] currencies = [.. _costs.Where(c => c.Cost != null && c.Currency != null).Select(c => c.Currency!).Distinct(StringComparer.Ordinal)];
            decimal? cost = null;
            if (currencies.Length > 1)
                _marks.Add(RoutingMark.MixedCurrency);
            else if (_costs.Any(c => c.Cost != null))
                cost = _costs.Sum(c => c.Cost ?? 0);

            ShownModel shown = _lastCell!.Shown;
            return last with
            {
                Model = last.Model ?? _lastCell.ProviderModel,
                Usage = _spent == null ? null : _spent with { Cost = cost },
                Routing = new RoutingOutcome { Cell = _lastCell.Name, Marks = [.. _marks.Distinct()], ChainTaskKind = _row.TaskKind },
                Shown = shown,
                // Показной текст — фраза кода и публичное имя; что сказала ячейка (любой порт, в том числе чужой), — служебное.
                FailureText = last.Failure is { } code ? LlmFailureTexts.For(code, shown) : null,
                FailureDetail = DetailOf(last),
            };
        }

        /// <summary>Записать итог вызова в журнал (если он есть) и вернуть итог.</summary>
        public async Task<LlmAnswer> RecordAsync(LlmAnswer answer, CancellationToken cancellationToken)
        {
            if (port._options.Journal is { } journal)
                await journal.WriteAsync(new CallRecord
                {
                    At = port._time.GetUtcNow(),
                    Role = _ask.Role,
                    Mode = _row.Mode,
                    TaskKind = _ask.TaskKind,
                    ChainTaskKind = _row.TaskKind,
                    Status = answer.Status,
                    Failure = answer.Failure,
                    Structured = answer.Structured,
                    Shown = new CallShown { Model = answer.Shown, Text = answer.FailureText },
                    Service = new CallService { Cell = _lastCell?.Name, ProviderModel = answer.Model, Detail = answer.FailureDetail, Attempts = _attempts },
                }, cancellationToken).ConfigureAwait(false);
            return answer;
        }

        /// <summary>Служебный текст сбоя: <c>FailureDetail</c>, а у чужого порта, который его не знает, — его <c>FailureText</c>.</summary>
        private static string? DetailOf(LlmAnswer answer) => answer.FailureDetail ?? (answer.Failure == null ? null : answer.FailureText);

        /// <summary>Требования запроса к ячейке строки; допуск в режиме уже проверил <see cref="ModelMatrix.ChainFor"/>.</summary>
        private bool Fits(ModelCell cell) =>
            (_ask.Tools is not { Count: > 0 } || cell.SupportsTools)
            && (_ask.MaxTokens == null || _ask.MaxTokens <= cell.MaxOutputTokens)
            && _inputEstimate + (_ask.MaxTokens ?? cell.MaxOutputTokens) <= cell.ContextWindow; // без предела ответ может занять предел ячейки

        /// <summary>Сбой ячейки, переходить ли дальше и что вернуть, если это итог.</summary>
        private (CellFailure? Failure, bool Next, LlmAnswer Result) Judge(ModelCell cell, LlmAnswer answer, decimal? cost, bool shown)
        {
            if (answer.Status == LlmStatus.Failed)
            {
                bool cured = ModelFallback.TryNext(answer);
                // Ответ не по схеме — дело схемы и модели, а не исправности ячейки: дальше по цепочке, но без выключения.
                CellFailure? failure = !cured || answer.Failure == LlmFailure.SchemaViolation ? null
                    : shown ? CellFailure.StreamBroken : FailureOf(answer.Failure!.Value);
                return (failure, cured && !shown, answer);
            }

            if (port._options.CheckSubstitution)
            {
                if (answer.Model == null)
                    _marks.Add(RoutingMark.SubstitutionUnchecked);
                else if (!string.Equals(answer.Model, cell.ProviderModel, StringComparison.Ordinal))
                    return Refused(CellFailure.ModelSubstituted, $"Ячейка {cell.Name}: ответила модель {answer.Model}, ожидалась {cell.ProviderModel}.");
            }

            if (cell.Admission.MaxCostPerCall is { } limit && cost > limit)
                return Refused(CellFailure.OverPriceLimit, $"Ячейка {cell.Name}: стоимость {cost} {cell.Price!.Currency} выше предела {limit}.");

            return (null, false, answer);

            // Ответ есть, но ячейка его не заслужила: показанный поток уже не заменить, иначе — следующая ячейка.
            (CellFailure?, bool, LlmAnswer) Refused(CellFailure failure, string text) =>
                (failure, !shown, answer with { Status = LlmStatus.Failed, Failure = LlmFailure.Other, FailureText = null, FailureDetail = text });
        }

        /// <summary>Отказ без вызова модели: модели нет, показной текст — одна фраза кода.</summary>
        private static LlmAnswer Refused(LlmFailure failure, string detail) =>
            new() { Status = LlmStatus.Failed, Failure = failure, FailureText = LlmFailureTexts.For(failure, null), FailureDetail = detail };

        private static CellFailure FailureOf(LlmFailure failure) => failure switch
        {
            LlmFailure.Access => CellFailure.KeyRefused,
            LlmFailure.RateLimit => CellFailure.QuotaExhausted,
            _ => CellFailure.Unavailable,
        };

        private CellMeasurement Measure(ModelCell cell, LlmAnswer answer, long started, long? firstFrame, CellFailure? failure)
        {
            ModelUsage? usage = answer.Usage;
            long cached = usage?.CachedInputTokens ?? 0;
            TimeSpan? ttft = firstFrame == null ? null : port._time.GetElapsedTime(started, firstFrame.Value);
            double? speed = null;
            if (firstFrame != null && usage != null)
            {
                double seconds = port._time.GetElapsedTime(firstFrame.Value).TotalSeconds;
                speed = seconds > 0 ? usage.OutputTokens / seconds : null;
            }

            return new CellMeasurement
            {
                Cell = cell,
                At = port._time.GetUtcNow(),
                ContextTokens = usage?.InputTokens ?? _inputEstimate,
                UncachedInputTokens = (usage?.InputTokens ?? 0) - cached,
                CachedInputTokens = cached,
                OutputTokens = usage?.OutputTokens ?? 0,
                TimeToFirstToken = ttft,
                TokensPerSecond = speed,
                Failure = failure,
            };
        }

        /// <summary>Порядок допустимых ячеек модели: политика, если есть замеры; иначе статический.</summary>
        private async Task<IReadOnlyList<ModelCell>> OrderAsync(string model, List<ModelCell> cells, CancellationToken cancellationToken)
        {
            IModelOrderPolicy? policy = port._options.Policy;
            if (policy == null)
                return cells;

            var candidates = new List<CellCandidate>(cells.Count);
            foreach (ModelCell cell in cells)
                candidates.Add(new CellCandidate { Cell = cell, Stats = await port._measurements.StatsAsync(cell, _inputEstimate, cancellationToken).ConfigureAwait(false) });

            IReadOnlyList<ModelCell> ordered = cells;
            PolicyRefusal? refusal = null;
            bool asked = candidates.Any(c => c.Stats != null);
            if (!asked)
                _marks.Add(RoutingMark.StaticOrderNoStats);
            else
            {
                var request = new OrderRequest
                {
                    Role = _ask.Role,
                    TaskKind = _ask.TaskKind,
                    Mode = _row.Mode,
                    InputTokens = _inputEstimate,
                    ExpectedOutputTokens = _ask.MaxTokens,
                    ExpectedCacheShare = RoutingOptions.CacheShare(_ask),
                    Cells = candidates,
                };
                (ordered, refusal) = await AskPolicyAsync(policy, request, cells, cancellationToken).ConfigureAwait(false);
                if (refusal != null)
                {
                    _marks.Add(RoutingMark.PolicyRefused);
                    port.Logger.Warning("Матрица моделей: роль {Role}, модель {Model} — отказ политики {Refusal}, статический порядок",
                        _ask.Role.Name, model, refusal);
                }
            }

            if (port._options.Journal is { } journal)
                await journal.WriteAsync(new RoutingDecision
                {
                    At = port._time.GetUtcNow(),
                    Role = _ask.Role,
                    ModelId = model,
                    Offered = [.. cells.Select(c => c.Name)],
                    Ordered = [.. ordered.Select(c => c.Name)],
                    Refusal = refusal,
                    PolicyAsked = asked,
                    ChainTaskKind = _row.TaskKind,
                }, cancellationToken).ConfigureAwait(false);
            return ordered;
        }

        private async Task<(IReadOnlyList<ModelCell> Order, PolicyRefusal? Refusal)> AskPolicyAsync(
            IModelOrderPolicy policy, OrderRequest request, List<ModelCell> cells, CancellationToken cancellationToken)
        {
            IReadOnlyList<ModelCell>? answer;
            using var timer = new CancellationTokenSource(port._options.PolicyTimeout, port._time);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timer.Token);
            try
            {
                answer = await policy.OrderAsync(request, linked.Token).AsTask().WaitAsync(linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException) when (timer.IsCancellationRequested)
            {
                return (cells, PolicyRefusal.Timeout);
            }
            catch (Exception e)
            {
                port.Logger.Warning(e, "Матрица моделей: политика порядка бросила исключение");
                return (cells, PolicyRefusal.Exception);
            }

            if (answer == null || answer.Count == 0)
                return (cells, PolicyRefusal.Empty);
            if (answer.Any(c => !cells.Any(o => ReferenceEquals(o, c))))
                return (cells, PolicyRefusal.ForeignCell);
            if (answer.Count != cells.Count || answer.Distinct(ReferenceEqualityComparer.Instance).Count() != cells.Count)
                return (cells, PolicyRefusal.Subset);
            return (answer, null);
        }
    }
}
