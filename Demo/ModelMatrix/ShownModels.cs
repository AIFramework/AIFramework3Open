using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.Agents.Interop.Models;
using AI.Agents.Interop.Models.Routing;

namespace ModelMatrixDemo;

/// <summary>Публичное имя модели (<c>publicName</c> в <c>tasks.json</c>) и одна запись итога вызова на каждый исход.</summary>
public static class ShownModels
{
    public static async Task Run()
    {
        ModelMatrix book = ModelMatrix.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "tasks.json")));
        var journal = new Records();
        IModelPort port = ModelPort.Routed(book, c => new StubProvider(c.ProviderModel) { Failure = LlmFailure.RateLimit }, new RoutingOptions { Journal = journal });
        var ask = new ModelAsk { Role = new ModelRole("write"), Messages = [], ToolMode = ToolMode.None, Mode = "work" };
        foreach (string kind in new[] { "doc-text", "doc-txt" })
        {
            LlmAnswer answer = await port.AskAsync(ask with { TaskKind = kind });
            CallRecord r = journal.Last!;
            Console.WriteLine($"  {kind}: человеку «{answer.FailureText}»; служебно: {r.Service.Detail}; попытки {string.Join(", ", r.Service.Attempts.Select(a => a.Cell))}");
        }
    }

    private sealed class Records : IRoutingJournal
    {
        public CallRecord? Last { get; private set; }
        public ValueTask WriteAsync(RoutingDecision decision, CancellationToken cancellationToken) => ValueTask.CompletedTask;
        public ValueTask WriteAsync(CallRecord record, CancellationToken cancellationToken) { Last = record; return ValueTask.CompletedTask; }
    }
}
