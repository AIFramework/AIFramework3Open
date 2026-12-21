using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;

namespace ModelMatrixDemo;

/// <summary>
/// Точная цепочка по виду задачи (<c>tasks.json</c>): точная строка, иначе общая; незнакомый вид — отказ кодом;
/// в contour внешние ячейки не попадают в строку.
/// </summary>
public static class TaskChains
{
    public static Task Run()
    {
        ModelMatrix book = ModelMatrix.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "tasks.json")));
        var asks = new (string Mode, string? Kind)[] { ("work", null), ("work", "doc-text"), ("work", "doc-layout"), ("work", "doc-txt"), ("contour", "doc-text") };
        foreach ((string mode, string? kind) in asks)
        {
            ChainRow row = book.ChainFor(new ModelRole("write"), mode, kind);
            string choice = row.Refusal is { } refusal
                ? $"отказ {refusal}: {row.RefusalText}"
                : $"{(row.TaskKind == null ? "общая" : "точная")} строка, ячейки {string.Join(", ", row.Cells.Select(c => c.Name))}";
            Console.WriteLine($"  {mode,-8} {kind ?? "(без вида)",-11} → {choice}");
        }

        return Task.CompletedTask;
    }
}
