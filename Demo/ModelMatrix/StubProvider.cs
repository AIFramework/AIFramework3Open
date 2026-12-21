using System.Runtime.CompilerServices;
using AI.Agents.Contracts.Models;

namespace ModelMatrixDemo;

/// <summary>
/// Синтетический провайдер-заглушка одной ячейки: задержка, сбой, расход (цена) и поле model ответа управляются
/// снаружи. Сети нет.
/// </summary>
public sealed class StubProvider(string model) : IModelPort
{
    private readonly string _model = model;

    /// <summary>Задержка до первого токена.</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.FromMilliseconds(5);

    /// <summary>Сбой следующих вызовов; null — отвечает.</summary>
    public LlmFailure? Failure { get; set; }

    /// <summary>Поле model ответа; по умолчанию — имя модели у провайдера, null — провайдер его не прислал.</summary>
    public string? AnswerModel { get; set; } = model;

    /// <summary>Токены ответа: от них зависит стоимость по цене ячейки.</summary>
    public long OutputTokens { get; set; } = 100;

    /// <summary>Сколько раз вызывали.</summary>
    public int Calls { get; private set; }

    public async Task<LlmAnswer> AskAsync(ModelAsk ask, CancellationToken cancellationToken = default)
    {
        Calls++;
        await Task.Delay(Delay, cancellationToken);
        return Failure is { } failure
            ? new LlmAnswer
            {
                Status = LlmStatus.Failed, Failure = failure, FailureText = LlmFailureTexts.For(failure, null), FailureDetail = $"заглушка {_model}: {failure}",
            }
            : new LlmAnswer
            {
                Status = LlmStatus.Ok,
                Text = "ответ " + _model,
                Model = AnswerModel,
                Usage = new ModelUsage { InputTokens = 1000, OutputTokens = OutputTokens },
            };
    }

    public async IAsyncEnumerable<LlmChunk> StreamAsync(ModelAsk ask, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        LlmAnswer answer = await AskAsync(ask, cancellationToken);
        if (answer.Text != null)
            yield return new LlmChunk.Text { Chunk = answer.Text };
        yield return new LlmChunk.Final { Answer = answer };
    }

    public ModelCapabilities Describe(ModelRole role) => new() { ToolCalling = true, Images = false, Audio = false, StructuredOutput = false, Streaming = true };
}
