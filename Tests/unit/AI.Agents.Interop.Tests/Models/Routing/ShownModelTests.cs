using System.Text.Json;
using System.Text.Json.Nodes;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.Agents.Interop.Models;
using AI.Agents.Interop.Models.Routing;
using AI.LLM.Clients.Base;
using AI.LLM.Core.Abstractions;
using Xunit;

namespace AI.Agents.Interop.Tests.Models.Routing;

/// <summary>
/// Публичное имя модели и одна запись итога вызова (записка MAS 21.12, работа 3): показной текст — фраза кода и
/// публичное имя, настоящие id и имена у провайдера — только в служебном; итог пишется на каждый исход.
/// </summary>
public sealed class ShownModelTests
{
    /// <summary>Синтетика: у m-small есть публичное имя и id, у m-large — нет.</summary>
    private const string Book = """
        {
          "aif": {
            "schemaVersion": 2,
            "modes": { "work": { "outboundAllowed": true } },
            "providers": { "alpha": { "outbound": true, "modes": ["work"] }, "beta": { "outbound": true, "modes": ["work"] } },
            "models": {
              "m-small": { "publicName": "Small", "publicId": "small", "cells": [
                { "provider": "alpha", "providerModel": "alpha/m-small", "contextWindow": 32768, "maxOutputTokens": 4096, "cooldown": { "failures": 3, "seconds": 60 } },
                { "provider": "beta", "providerModel": "beta/m-small", "contextWindow": 32768, "maxOutputTokens": 4096, "cooldown": { "failures": 3, "seconds": 60 } }
              ] },
              "m-large": { "cells": [
                { "provider": "alpha", "providerModel": "alpha/m-large", "contextWindow": 65536, "maxOutputTokens": 8192, "cooldown": { "failures": 3, "seconds": 60 } }
              ] }
            },
            "chains": { "write": { "work": ["m-small"] }, "decide": { "work": ["m-large"] } },
            "taskKinds": ["doc-text"]
          }
        }
        """;

    private static readonly ModelRole Write = new("write");

    /// <summary>Что не должно попасть в показной текст: id модели книги и имена у провайдера.</summary>
    private static readonly string[] Hidden = ["m-small", "m-large", "alpha/", "beta/", "@alpha", "@beta"];

    [Fact]
    public void BookWithoutPublicFields_ShownIsModelId()
    {
        ModelMatrix matrix = ModelMatrix.Load(Book);

        Assert.Equal(new ShownModel { Id = "small", Name = "Small" }, matrix.ShownOf("m-small"));
        Assert.Equal(new ShownModel { Id = "m-large", Name = "m-large" }, matrix.ShownOf("m-large"));
        Assert.All(matrix.CellsOf("m-small"), c => Assert.Equal("Small", c.Shown.Name));
        Assert.Throws<ArgumentException>(() => matrix.ShownOf("m-none"));
    }

    [Theory]
    [InlineData("publicName", "")]
    [InlineData("publicId", " ")]
    public void EmptyPublicField_IsLoadError(string field, string value)
    {
        JsonNode root = JsonNode.Parse(Book)!;
        root["aif"]!["models"]!["m-small"]![field] = value;

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => ModelMatrix.Load(root.ToJsonString()));

        Assert.Contains("models.m-small." + field, error.Message);
    }

    [Fact]
    public async Task ChainExhausted_ShownTextHasPublicNameOnly_DetailKeepsRaw()
    {
        var cells = new CellPorts()
            .Answer("m-small@alpha", Raw(LlmFailure.RateLimit, "alpha/m-small: 429 m-small@alpha"))
            .Answer("m-small@beta", Raw(LlmFailure.RateLimit, "beta/m-small: 429"));

        LlmAnswer answer = await ModelPort.Routed(ModelMatrix.Load(Book), cells.PortOf).AskAsync(Ask());

        Assert.Equal(LlmFailureTexts.For(LlmFailure.RateLimit, new ShownModel { Id = "small", Name = "Small" }), answer.FailureText);
        Assert.Equal("Модель Small: превышен предел частоты запросов", answer.FailureText);
        Assert.Equal("beta/m-small: 429", answer.FailureDetail);
        Assert.Equal("Small", answer.Shown!.Name);
        AssertShowsNothingHidden(answer.FailureText);
    }

    [Fact]
    public async Task Substitution_ProviderModelOnlyInDetail()
    {
        var cells = new CellPorts().Answer("m-large@alpha", MatrixKit.Ok("alpha/other"));

        LlmAnswer answer = await ModelPort.Routed(ModelMatrix.Load(Book), cells.PortOf).AskAsync(MatrixKit.Ask(ModelRole.Decide) with { Mode = "work" });

        Assert.Equal(LlmFailure.Other, answer.Failure);
        Assert.Contains("alpha/other", answer.FailureDetail);
        Assert.Equal("Модель m-large: сбой при вызове модели", answer.FailureText);
    }

    /// <summary>Старый вызывающий: в тексте исключения только показное, служебное — в Data.</summary>
    [Fact]
    public async Task OldClient_ExceptionMessageHasNoRealIds_DetailInData()
    {
        var cells = new CellPorts()
            .Answer("m-small@alpha", Raw(LlmFailure.Access, "alpha/m-small: 403"))
            .Answer("m-small@beta", Raw(LlmFailure.Access, "beta/m-small: 403 key beta-key-1"));
        ILLMClient client = ModelPort.Routed(ModelMatrix.Load(Book), cells.PortOf).AsLlmClient(Write, new CapturingLog().Logger);

        var error = await Assert.ThrowsAsync<LlmRequestException>(() => client.SendAsync("q"));

        AssertShowsNothingHidden(error.Message);
        Assert.Contains("Small", error.Message, StringComparison.Ordinal);
        Assert.Equal("beta/m-small: 403 key beta-key-1", error.Data[ModelTranslation.DetailKey]);
        Assert.Equal("beta/m-small: 403 key beta-key-1", ModelTranslation.ToAnswer(error).FailureDetail);
    }

    [Fact]
    public async Task Record_WrittenOnSuccess_WithServiceAndShownParts()
    {
        var journal = new ListJournal();
        var cells = new CellPorts().Answer("m-small@alpha", Raw(LlmFailure.Network, "alpha/m-small: reset")).Answer("m-small@beta", MatrixKit.Ok("beta/m-small"));

        await Routed(cells, journal).AskAsync(Ask() with { TaskKind = "doc-text" });

        CallRecord record = Assert.Single(journal.Records);
        Assert.Equal((LlmStatus.Ok, "work", "doc-text"), (record.Status, record.Mode, record.TaskKind));
        Assert.Equal("Small", record.Shown.Model!.Name);
        Assert.Null(record.Shown.Text);
        Assert.Equal(("m-small@beta", "beta/m-small"), (record.Service.Cell, record.Service.ProviderModel));
        Assert.Equal(["m-small@alpha", "m-small@beta"], record.Service.Attempts.Select(a => a.Cell));
        Assert.Equal("alpha/m-small: reset", record.Service.Attempts[0].Detail);
    }

    [Fact]
    public async Task Record_WrittenOnRefusal_NoModelNoAttempts()
    {
        var journal = new ListJournal();
        var cells = new CellPorts();

        LlmAnswer answer = await Routed(cells, journal).AskAsync(Ask() with { TaskKind = "doc-txt" });

        CallRecord record = Assert.Single(journal.Records);
        Assert.Equal(LlmFailure.UndeclaredTaskKind, record.Failure);
        Assert.Null(record.Shown.Model);
        Assert.Equal(answer.FailureText, record.Shown.Text);
        Assert.Contains("doc-txt", record.Service.Detail);
        Assert.Empty(record.Service.Attempts);
        Assert.Empty(cells.Calls);
    }

    /// <summary>В4: ответ не по схеме на каждой ячейке — запись показывает каждую ячейку со своим итогом схемы.</summary>
    [Fact]
    public async Task Record_SchemaViolation_ShowsEveryCell()
    {
        var journal = new ListJournal();
        var cells = new CellPorts()
            .Answer("m-small@alpha", MatrixKit.Ok("alpha/m-small") with { Text = "не json" })
            .Answer("m-small@beta", MatrixKit.Ok("beta/m-small") with { Text = """{"x":1}""" });
        ModelAsk ask = Ask() with { Schema = JsonDocument.Parse("""{"type":"object","required":["topic"]}""").RootElement, SchemaName = "topic" };

        LlmAnswer answer = await Routed(cells, journal).AskAsync(ask);

        Assert.Equal(LlmFailure.SchemaViolation, answer.Failure);
        CallRecord record = Assert.Single(journal.Records);
        Assert.Equal(2, record.Service.Attempts.Count);
        Assert.All(record.Service.Attempts, a => Assert.Equal(LlmFailure.SchemaViolation, a.Failure));
        Assert.All(record.Service.Attempts, a => Assert.True(a.Structured!.Retried));
        Assert.Contains(record.Service.Attempts[1].Structured!.Issues!, i => i.Path == "$.topic");
        AssertShowsNothingHidden(record.Shown.Text!);
    }

    [Fact]
    public void FailureTexts_EveryCodeHasPhrase()
    {
        foreach (LlmFailure failure in Enum.GetValues<LlmFailure>())
        {
            string bare = LlmFailureTexts.For(failure, null);
            Assert.True(char.IsUpper(bare[0]), bare);
            Assert.StartsWith("Модель Small: ", LlmFailureTexts.For(failure, new ShownModel { Id = "small", Name = "Small" }), StringComparison.Ordinal);
        }
    }

    private static IModelPort Routed(CellPorts cells, ListJournal journal) =>
        ModelPort.Routed(ModelMatrix.Load(Book), cells.Recording, new RoutingOptions { Journal = journal });

    private static ModelAsk Ask() => MatrixKit.Ask(Write) with { Mode = "work", ToolMode = ToolMode.None };

    private static LlmAnswer Raw(LlmFailure failure, string detail) => MatrixKit.Failed(failure) with { FailureText = detail };

    private static void AssertShowsNothingHidden(string? text)
    {
        Assert.NotNull(text);
        foreach (string hidden in Hidden)
            Assert.DoesNotContain(hidden, text, StringComparison.Ordinal);
    }
}
