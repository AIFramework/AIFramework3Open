using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.Agents.Interop.Models;
using AI.Agents.Interop.Models.Routing;

namespace ModelMatrixDemo;

/// <summary>Примеры по правилу: каждый — один метод до 30 строк на синтетической матрице и заглушках.</summary>
public static class Rules
{
    /// <summary>Матрица примеров, заглушка на каждую ячейку и часы, которые двигает пример.</summary>
    public sealed class Bench
    {
        public ModelMatrix Matrix { get; } = ModelMatrix.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "matrix.json")));
        public Dictionary<string, StubProvider> Stubs { get; } = [];
        public ManualClock Clock { get; } = new();

        public StubProvider this[string cell] => Stubs[cell];

        public Bench()
        {
            foreach (ModelCell cell in Matrix.Cells)
                Stubs[cell.Name] = new StubProvider(cell.ProviderModel);
        }

        public IModelPort Port(RoutingOptions? options = null) =>
            ModelPort.Routed(Matrix, cell => Stubs[cell.Name], options is { Time: not null } ? options : (options ?? new RoutingOptions()) with { Time = Clock });
    }

    public static ModelAsk Ask(string text = "вопрос") => new()
    {
        Role = ModelRole.Decide,
        Messages = [new ModelMessage { Role = MessageRole.User, Parts = [new MessagePart.Text { Content = text, Origin = new() { Kind = AI.Agents.Contracts.Tools.OriginKind.Trusted } }] }],
        ToolMode = ToolMode.None,
    };

    public static string Line(LlmAnswer a) =>
        $"{a.Status}, ячейка {a.Routing?.Cell}, модель {a.Model}, стоимость {a.Usage?.Cost:0.######}, отметки [{string.Join(", ", a.Routing?.Marks ?? [])}]";

    /// <summary>Сбой ячейки — следующая ячейка, ячейки модели кончились — следующая модель.</summary>
    public static async Task Fallback()
    {
        var bench = new Bench();
        bench["m-large@alpha"].Failure = LlmFailure.Network;
        bench["m-small@alpha"].Failure = LlmFailure.RateLimit;

        LlmAnswer answer = await bench.Port().AskAsync(Ask());

        Console.WriteLine("m-large@alpha: сеть, m-small@alpha: квота → " + Line(answer));
    }

    /// <summary>N сбоев подряд — ячейка выключена на T; после срока проба; удача пробы — ячейка снова в строю.</summary>
    public static async Task Cooldown()
    {
        var bench = new Bench();
        IModelPort port = bench.Port();
        bench["m-large@alpha"].Failure = LlmFailure.Network;
        bench["m-small@alpha"].Failure = LlmFailure.Network;

        for (int i = 1; i <= 4; i++)
            Console.WriteLine($"вызов {i}: {Line(await port.AskAsync(Ask()))}");

        bench.Clock.Now += TimeSpan.FromSeconds(60);
        bench["m-small@alpha"].Failure = null;
        bench["m-large@alpha"].Failure = null;
        Console.WriteLine("через 60 с, проба: " + Line(await port.AskAsync(Ask())));
        Console.WriteLine($"m-large@alpha вызвана {bench["m-large@alpha"].Calls} раз: 3 сбоя до выключения и проба");
    }

    /// <summary>Ответила не та модель — сбой ячейки; поля model нет — отметка «не проверено», не сбой.</summary>
    public static async Task Substitution()
    {
        var bench = new Bench();
        bench["m-large@alpha"].AnswerModel = "vendor/m-large-lite";
        bench["m-small@alpha"].AnswerModel = null;

        LlmAnswer answer = await bench.Port().AskAsync(Ask());

        Console.WriteLine("m-large@alpha подменила модель, m-small@alpha не прислала model → " + Line(answer));
    }

    /// <summary>Фактическая стоимость выше предела ячейки — сбой ячейки; деньги попытки все равно учтены.</summary>
    public static async Task PriceLimit()
    {
        var bench = new Bench();
        bench["m-large@alpha"].OutputTokens = 200_000; // 200К × 8.00 / 1М = 1.60 > предела 1.00

        LlmAnswer answer = await bench.Port().AskAsync(Ask());

        Console.WriteLine("m-large@alpha дороже предела → " + Line(answer));
    }

    /// <summary>Политика вернула не перестановку — статический порядок матрицы и отметка; решение — в журнале.</summary>
    public static async Task PolicyRefusal()
    {
        var bench = new Bench();
        var measurements = new InMemoryCellMeasurements(minCalls: 1);
        foreach (ModelCell cell in bench.Matrix.Cells)
            await measurements.RecordAsync(new CellMeasurement { Cell = cell, At = bench.Clock.Now, ContextTokens = 10, UncachedInputTokens = 10, CachedInputTokens = 0, OutputTokens = 10 }, default);
        var journal = new ConsoleJournal();
        var policy = new Policy((request, _) => ValueTask.FromResult<IReadOnlyList<ModelCell>>([]));

        LlmAnswer answer = await bench.Port(new RoutingOptions { Policy = policy, Measurements = measurements, Journal = journal }).AskAsync(Ask());

        Console.WriteLine("политика вернула пустой порядок → " + Line(answer));
    }

    /// <summary>Порядок по замерам: до набора замеров — статический, потом — быстрейшая ячейка первой.</summary>
    public static async Task OrderByMeasurements()
    {
        var bench = new Bench();
        bench["m-small@alpha"].Delay = TimeSpan.FromMilliseconds(40);
        bench["m-small@beta"].Delay = TimeSpan.FromMilliseconds(2);
        var policy = new Policy((r, _) => ValueTask.FromResult<IReadOnlyList<ModelCell>>(
            [.. r.Cells.OrderBy(c => c.Stats?.TimeToFirstToken ?? TimeSpan.MaxValue).Select(c => c.Cell)]));
        var options = new RoutingOptions { Policy = policy, Measurements = new InMemoryCellMeasurements(minCalls: 3), Time = TimeProvider.System };
        IModelPort port = bench.Port(options);
        ModelAsk ask = Ask() with { Role = ModelRole.Write };

        // Вызовы 2, 4, 6: alpha дает сбой (до выключения нужно 2 подряд), beta отвечает вместо нее и набирает замеры.
        for (int i = 1; i <= 7; i++)
        {
            bench["m-small@alpha"].Failure = i < 7 && i % 2 == 0 ? LlmFailure.Network : null;
            LlmAnswer answer = (await port.StreamAsync(ask).OfType<LlmChunk.Final>().LastAsync()).Answer;
            if (i is 1 or 7)
                Console.WriteLine($"вызов {i}: {Line(answer)}");
        }
    }
}
