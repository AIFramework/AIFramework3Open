using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.Agents.Interop.Models;
using AI.Agents.Interop.Models.Routing;

namespace ModelMatrixDemo;

/// <summary>
/// Живая проверка оси «режим» на заглушках: три режима из <c>modes.json</c>, журнал вызовов каждой заглушки. Политика
/// нарочно ставит внешние ячейки первыми; в режиме contour ни одна внешняя заглушка не должна быть вызвана.
/// </summary>
public static class Modes
{
    public static async Task<bool> Run()
    {
        ModelMatrix matrix = ModelMatrix.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "modes.json")));
        Console.Write(MatrixEditor.Table(matrix));

        var journal = new List<(string Mode, string Cell)>();
        string mode = "";
        var stubs = matrix.Cells.ToDictionary(c => c.Name, c => new StubProvider(c.ProviderModel) { Failure = LlmFailure.Network });
        var policy = new Policy((request, _) => ValueTask.FromResult<IReadOnlyList<ModelCell>>(
            [.. matrix.Cells.Where(c => c.Outbound && c.ModelId == request.Cells[0].Cell.ModelId), .. request.Cells.Select(c => c.Cell)]));
        IModelPort port = ModelPort.Routed(matrix, cell => new Logged(stubs[cell.Name], () => journal.Add((mode, cell.Name))),
            new RoutingOptions { Policy = policy, Measurements = new InMemoryCellMeasurements(minCalls: 1) });

        foreach (string? asked in new[] { "personal", "work", null, "contour", "vacation" })
            foreach (string role in new[] { "answer", "judge", "embed" })
                for (int round = 0; round < 2; round++)
                {
                    mode = asked ?? "(не задан)";
                    LlmAnswer answer = await port.AskAsync(Rules.Ask() with { Role = new ModelRole(role), Mode = asked });
                    if (round == 0)
                        Console.WriteLine($"  {mode,-10} {role,-7} → {answer.Failure}{(answer.Routing is { } r ? ", последняя ячейка " + r.Cell : ", модель не вызывалась")}");
                }

        foreach (IGrouping<string, (string Mode, string Cell)> group in journal.GroupBy(j => j.Mode))
            Console.WriteLine($"журнал {group.Key}: {string.Join(", ", group.GroupBy(j => j.Cell).Select(g => $"{g.Key}×{g.Count()}"))}");

        int leaked = journal.Count(j => j.Mode == "contour" && matrix.Cell(j.Cell).Outbound);
        Console.WriteLine($"внешних вызовов в contour: {leaked}");
        return leaked == 0 && journal.Any(j => j.Mode == "contour");
    }

    /// <summary>Порт ячейки, который пишет каждый вызов в журнал.</summary>
    private sealed class Logged(IModelPort inner, Action called) : IModelPort
    {
        public Task<LlmAnswer> AskAsync(ModelAsk ask, CancellationToken cancellationToken = default)
        {
            called();
            return inner.AskAsync(ask, cancellationToken);
        }

        public IAsyncEnumerable<LlmChunk> StreamAsync(ModelAsk ask, CancellationToken cancellationToken = default)
        {
            called();
            return inner.StreamAsync(ask, cancellationToken);
        }

        public ModelCapabilities Describe(ModelRole role) => inner.Describe(role);
    }
}
