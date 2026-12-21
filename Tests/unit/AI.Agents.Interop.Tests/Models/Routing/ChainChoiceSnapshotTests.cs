using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.Agents.Interop.Models;
using Xunit;

namespace AI.Agents.Interop.Tests.Models.Routing;

/// <summary>
/// Снимок выбора ячеек: книга без новых полей (точных цепочек нет, сужение — старое admission у ячеек) ведет себя
/// как до записки MAS 21.12. Все ячейки отвечают сбоем сети, поэтому порт проходит цепочку целиком и порядок вызовов —
/// это и есть выбор. Эталон снят до правки (работа 1) и сверяется после; обновление — только явно:
/// AI_CHAIN_GOLDEN_UPDATE=1.
/// </summary>
public sealed class ChainChoiceSnapshotTests
{
    /// <summary>Синтетика: режимы personal, work, contour; провайдеры alpha, beta (наружу), local (свой); старое сужение.</summary>
    public const string Book = """
        {
          "aif": {
            "schemaVersion": 2,
            "modes": { "personal": { "outboundAllowed": true }, "work": { "outboundAllowed": true }, "contour": { "outboundAllowed": false } },
            "providers": {
              "alpha": { "outbound": true, "modes": ["personal"] },
              "beta": { "outbound": true, "modes": ["personal", "work"] },
              "local": { "outbound": false, "modes": ["personal", "work", "contour"] }
            },
            "models": {
              "m-small": { "cells": [
                { "provider": "alpha", "providerModel": "alpha/m-small", "contextWindow": 32768, "maxOutputTokens": 4096, "admission": { "taskKinds": ["quick"] }, "cooldown": { "failures": 3, "seconds": 60 } },
                { "provider": "beta", "providerModel": "beta/m-small", "contextWindow": 32768, "maxOutputTokens": 4096, "admission": { "roles": ["answer", "judge"] }, "cooldown": { "failures": 3, "seconds": 60 } },
                { "provider": "local", "providerModel": "m-small-q4", "contextWindow": 32768, "maxOutputTokens": 4096, "admission": { "taskKinds": ["quick", "draft"] }, "cooldown": { "failures": 3, "seconds": 60 } }
              ] },
              "m-large": { "cells": [
                { "provider": "beta", "providerModel": "beta/m-large", "contextWindow": 65536, "maxOutputTokens": 8192, "cooldown": { "failures": 3, "seconds": 60 } },
                { "provider": "local", "providerModel": "m-large-q4", "contextWindow": 65536, "maxOutputTokens": 8192, "enabled": false, "cooldown": { "failures": 3, "seconds": 60 } }
              ] },
              "m-judge": { "cells": [
                { "provider": "beta", "providerModel": "beta/m-judge", "contextWindow": 16384, "maxOutputTokens": 1024, "admission": { "roles": ["judge"] }, "cooldown": { "failures": 3, "seconds": 60 } },
                { "provider": "local", "providerModel": "m-judge", "modes": ["contour"], "contextWindow": 16384, "maxOutputTokens": 1024, "cooldown": { "failures": 3, "seconds": 60 } }
              ] }
            },
            "chains": {
              "answer": { "personal": ["m-small", "m-large"], "work": ["m-large", "m-small"], "contour": ["m-small"] },
              "judge": { "personal": ["m-judge", "m-small"], "work": ["m-judge"], "contour": ["m-judge"] },
              "draft": { "personal": [], "work": ["m-small"], "contour": ["m-small"] }
            }
          }
        }
        """;

    private static readonly string Golden = Path.Combine(Repository.Root, "Tests/unit/AI.Agents.Interop.Tests/Models/Routing/chain-choice.golden.txt");

    [Fact]
    public async Task CellChoice_BookWithoutNewFields_MatchesGolden()
    {
        string actual = await Choice();

        if (Environment.GetEnvironmentVariable("AI_CHAIN_GOLDEN_UPDATE") == "1")
            await File.WriteAllTextAsync(Golden, actual);

        Assert.True(File.Exists(Golden), "Эталона нет: снимите его на коде до правки (AI_CHAIN_GOLDEN_UPDATE=1).");
        Assert.Equal(File.ReadAllText(Golden).ReplaceLineEndings("\n"), actual);
    }

    /// <summary>Порядок вызванных ячеек для всех ролей × режимов × {без вида, каждый вид из admission, незнакомый вид}.</summary>
    internal static async Task<string> Choice()
    {
        var lines = new List<string>();
        foreach (string role in new[] { "answer", "judge", "draft" })
            foreach (string mode in new[] { "personal", "work", "contour" })
                foreach (string? kind in new[] { null, "quick", "draft", "other" })
                    lines.Add($"{role} {mode} {kind ?? "-"} → {await Called(role, mode, kind)}");
        return string.Join("\n", lines) + "\n";
    }

    private static async Task<string> Called(string role, string mode, string? kind)
    {
        var cells = new CellPorts();
        ModelMatrix matrix = ModelMatrix.Load(Book);
        foreach (ModelCell cell in matrix.Cells)
            cells.Answer(cell.Name, MatrixKit.Failed(LlmFailure.Network));
        IModelPort port = ModelPort.Routed(matrix, cells.Recording);
        var ask = new ModelAsk
        {
            Role = new ModelRole(role),
            Mode = mode,
            TaskKind = kind,
            Messages = [ModelKit.Text(MessageRole.User, "вопрос")],
            ToolMode = ToolMode.None,
        };

        try
        {
            LlmAnswer answer = await port.AskAsync(ask);
            return cells.Calls.Count == 0 ? $"отказ {answer.Failure}" : string.Join(", ", cells.Calls);
        }
        catch (InvalidOperationException)
        {
            return "нет допустимой ячейки";
        }
    }
}
