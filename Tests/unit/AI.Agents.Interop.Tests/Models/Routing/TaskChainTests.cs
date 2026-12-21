using System.Text.Json.Nodes;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.Agents.Interop.Models;
using AI.Agents.Interop.Models.Routing;
using Xunit;

namespace AI.Agents.Interop.Tests.Models.Routing;

/// <summary>
/// Точная цепочка по виду задачи (записка MAS 21.12, работа 1): одна функция выбора строки — точная (роль, режим,
/// вид), иначе общая (роль, режим); порт берет строку один раз и из точной в общую не переходит.
/// </summary>
public sealed class TaskChainTests
{
    /// <summary>Синтетика: alpha — наружу (personal, work), local — свой (все режимы).</summary>
    private const string Book = """
        {
          "aif": {
            "schemaVersion": 2,
            "modes": { "personal": { "outboundAllowed": true }, "work": { "outboundAllowed": true }, "contour": { "outboundAllowed": false } },
            "providers": {
              "alpha": { "outbound": true, "modes": ["personal", "work"] },
              "local": { "outbound": false, "modes": ["personal", "work", "contour"] }
            },
            "models": {
              "m-small": { "cells": [
                { "provider": "alpha", "providerModel": "alpha/m-small", "contextWindow": 32768, "maxOutputTokens": 4096, "cooldown": { "failures": 3, "seconds": 60 } },
                { "provider": "local", "providerModel": "m-small-q4", "contextWindow": 32768, "maxOutputTokens": 4096, "cooldown": { "failures": 3, "seconds": 60 } }
              ] },
              "m-large": { "cells": [
                { "provider": "alpha", "providerModel": "alpha/m-large", "contextWindow": 65536, "maxOutputTokens": 8192, "cooldown": { "failures": 3, "seconds": 60 } },
                { "provider": "local", "providerModel": "m-large-q4", "contextWindow": 65536, "maxOutputTokens": 8192, "cooldown": { "failures": 3, "seconds": 60 } }
              ] }
            },
            "chains": {
              "write": { "personal": ["m-small"], "work": ["m-large", "m-small"], "contour": ["m-small", "m-large"] }
            },
            "taskKinds": ["doc-text", "doc-layout", "summary"],
            "taskChains": {
              "write": {
                "work": { "doc-text": ["m-small"], "doc-layout": ["m-large"] },
                "contour": { "doc-text": ["m-small"] }
              }
            }
          }
        }
        """;

    private static readonly ModelRole Write = new("write");

    [Fact]
    public void ChainFor_DeclaredKindWithExactRow_TakesExactRow()
    {
        ChainRow row = ModelMatrix.Load(Book).ChainFor(Write, "work", "doc-layout");

        Assert.Null(row.Refusal);
        Assert.Equal("doc-layout", row.TaskKind);
        Assert.Equal(["m-large"], row.Models);
        Assert.Equal(["m-large@alpha", "m-large@local"], row.Cells.Select(c => c.Name));
    }

    /// <summary>В6, случай 2: вид объявлен, точной строки нет — общая строка.</summary>
    [Fact]
    public void ChainFor_DeclaredKindWithoutExactRow_TakesGeneralRow()
    {
        ChainRow row = ModelMatrix.Load(Book).ChainFor(Write, "work", "summary");

        Assert.Null(row.Refusal);
        Assert.Null(row.TaskKind);
        Assert.Equal(["m-large", "m-small"], row.Models);
    }

    [Fact]
    public void ChainFor_NoKind_TakesGeneralRow()
    {
        ChainRow row = ModelMatrix.Load(Book).ChainFor(Write, null, null);

        Assert.Equal(ModelMatrix.DefaultMode, row.Mode);
        Assert.Null(row.TaskKind);
        Assert.Equal(["m-large", "m-small"], row.Models);
    }

    /// <summary>В6, случай 1: вид не объявлен в книге с разделом taskKinds — отказ кодом, модель не вызвана.</summary>
    [Fact]
    public async Task UndeclaredKind_RefusedByCode_NoModelCall()
    {
        var cells = new CellPorts();
        ModelMatrix matrix = ModelMatrix.Load(Book);

        LlmAnswer answer = await ModelPort.Routed(matrix, cells.Recording).AskAsync(Ask("work", "doc-txt"));

        Assert.Equal(LlmFailure.UndeclaredTaskKind, answer.Failure);
        Assert.Contains("doc-txt", answer.FailureDetail);
        Assert.Empty(cells.Calls);
        Assert.False(ModelFallback.Cures(LlmFailure.UndeclaredTaskKind));
        Assert.Equal(LlmFailure.UndeclaredTaskKind, matrix.ChainFor(Write, "work", "doc-txt").Refusal);
    }

    /// <summary>В6, случай 3: книга без раздела taskKinds — любой вид идет в общую строку, как до записки.</summary>
    [Fact]
    public void BookWithoutTaskKinds_AnyKind_TakesGeneralRow()
    {
        string json = With(aif =>
        {
            aif.Remove("taskKinds");
            aif.Remove("taskChains");
        });

        ChainRow row = ModelMatrix.Load(json).ChainFor(Write, "work", "anything");

        Assert.Null(row.Refusal);
        Assert.Null(row.TaskKind);
        Assert.Equal(["m-large", "m-small"], row.Models);
    }

    [Fact]
    public async Task ExactRowExhausted_IsTheOutcome_GeneralRowNotCalled()
    {
        var cells = new CellPorts();
        foreach (string cell in new[] { "m-small@alpha", "m-small@local", "m-large@alpha", "m-large@local" })
            cells.Answer(cell, MatrixKit.Failed(LlmFailure.Network));

        LlmAnswer answer = await ModelPort.Routed(ModelMatrix.Load(Book), cells.Recording).AskAsync(Ask("work", "doc-text"));

        Assert.Equal(LlmFailure.Network, answer.Failure);
        Assert.Equal(["m-small@alpha", "m-small@local"], cells.Calls);
    }

    /// <summary>Контур: внешний провайдер есть в данных ячеек, но ChainFor его не отдает — ни в точной, ни в общей строке.</summary>
    [Theory]
    [InlineData("doc-text")]
    [InlineData(null)]
    public void Contour_ExternalProviderInData_NotReturned(string? kind)
    {
        ChainRow row = ModelMatrix.Load(Book).ChainFor(Write, "contour", kind);

        Assert.NotEmpty(row.Cells);
        Assert.All(row.Cells, c => Assert.Equal("local", c.Provider));
    }

    [Fact]
    public async Task ChosenRow_InJournalAndOutcome()
    {
        var cells = new CellPorts();
        var journal = new ListJournal();
        cells.Answer("m-large@alpha", MatrixKit.Ok("alpha/m-large"));
        IModelPort port = ModelPort.Routed(ModelMatrix.Load(Book), cells.Recording, new RoutingOptions
        {
            Policy = new DelegatePolicy((request, _) => ValueTask.FromResult<IReadOnlyList<ModelCell>>([.. request.Cells.Select(c => c.Cell)])),
            Journal = journal,
            CheckSubstitution = false,
        });

        LlmAnswer exact = await port.AskAsync(Ask("work", "doc-layout"));
        LlmAnswer general = await port.AskAsync(Ask("work", "summary"));

        Assert.Equal("doc-layout", exact.Routing!.ChainTaskKind);
        Assert.Null(general.Routing!.ChainTaskKind);
        Assert.Equal(["doc-layout", null], journal.Decisions.Select(d => d.ChainTaskKind));
    }

    [Theory]
    [InlineData("undeclared", MatrixIssueKind.UndeclaredTaskKind, "$.aif.taskChains.write.work.nope")]
    [InlineData("no-general", MatrixIssueKind.ExactWithoutGeneral, "$.aif.taskChains.judge")]
    [InlineData("empty", MatrixIssueKind.EmptyExactChain, "$.aif.taskChains.write.work.doc-text")]
    [InlineData("cell-kinds", MatrixIssueKind.ExactWithCellTaskKinds, "$.aif.taskChains")]
    [InlineData("kind-twice", MatrixIssueKind.DuplicateKey, "$.aif.taskKinds[3]")]
    [InlineData("unknown-mode", MatrixIssueKind.UnknownMode, "$.aif.taskChains.write.holiday")]
    [InlineData("unknown-model", MatrixIssueKind.UnknownModel, "$.aif.taskChains.write.work.doc-text[0]")]
    public void Load_BrokenTaskChains_ErrorWithReason(string change, MatrixIssueKind kind, string path)
    {
        string json = With(aif =>
        {
            JsonObject write = aif["taskChains"]!["write"]!.AsObject();
            switch (change)
            {
                case "undeclared": write["work"]!["nope"] = new JsonArray("m-small"); break;
                case "no-general": aif["taskChains"]!["judge"] = new JsonObject { ["work"] = new JsonObject { ["doc-text"] = new JsonArray("m-small") } }; break;
                case "empty": write["work"]!["doc-text"] = new JsonArray(); break;
                case "cell-kinds": aif["models"]!["m-small"]!["cells"]![0]!["admission"] = new JsonObject { ["taskKinds"] = new JsonArray("doc-text") }; break;
                case "kind-twice": aif["taskKinds"]!.AsArray().Add("doc-text"); break;
                case "unknown-mode": write["holiday"] = new JsonObject { ["doc-text"] = new JsonArray("m-small") }; break;
                case "unknown-model": write["work"]!["doc-text"] = new JsonArray("m-huge"); break;
            }
        });

        MatrixValidation validation = ModelMatrix.Validate(json);

        MatrixIssue error = Assert.Single(validation.Errors, e => e.Kind == kind);
        Assert.Equal(path, error.Path);
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
    }

    /// <summary>В8: повтор имени свойства JSON в цепочках — ошибка, а не молча последнее значение.</summary>
    [Theory]
    [InlineData("\"personal\": [\"m-small\"], \"work\"", "\"personal\": [\"m-small\"], \"personal\": [\"m-large\"], \"work\"", "$.aif.chains.write.personal")]
    [InlineData("\"doc-layout\": [\"m-large\"]", "\"doc-layout\": [\"m-large\"], \"doc-text\": [\"m-large\"]", "$.aif.taskChains.write.work.doc-text")]
    public void Load_DuplicateJsonKey_IsError(string from, string to, string path)
    {
        Assert.Equal(1, Book.Split(from).Length - 1);

        MatrixValidation validation = ModelMatrix.Validate(Book.Replace(from, to, StringComparison.Ordinal));

        MatrixIssue error = Assert.Single(validation.Errors);
        Assert.Equal(MatrixIssueKind.DuplicateKey, error.Kind);
        Assert.Equal(path, error.Path);
    }

    [Fact]
    public void Load_OldCellNarrowing_WorksWithDeprecatedWarning()
    {
        string json = With(aif =>
        {
            aif.Remove("taskChains");
            aif["models"]!["m-large"]!["cells"]![0]!["admission"] = new JsonObject { ["roles"] = new JsonArray("write") };
        });

        ModelMatrix matrix = ModelMatrix.Load(json);

        MatrixIssue warning = Assert.Single(matrix.Warnings);
        Assert.Equal(MatrixIssueKind.Deprecated, warning.Kind);
        Assert.Equal("$.aif.models.m-large.cells[0].admission.roles", warning.Path);
        Assert.Contains("5.0", warning.Message);
    }

    private static string With(Action<JsonObject> change)
    {
        JsonNode root = JsonNode.Parse(Book)!;
        change(root["aif"]!.AsObject());
        return root.ToJsonString();
    }

    private static ModelAsk Ask(string mode, string? kind) => MatrixKit.Ask(Write) with { Mode = mode, TaskKind = kind, ToolMode = ToolMode.None };
}
