using System.Text.Json.Nodes;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;

namespace AI.Agents.Interop.Tests.Models.Routing;

/// <summary>Синтетическая матрица тестов: провайдеры alpha, beta, gamma; модели m-small и m-large; цены условные.</summary>
internal static class MatrixKit
{
    public const string Json = """
        {
          "aif": {
            "schemaVersion": 1,
            "models": {
              "m-small": {
                "cells": [
                  {
                    "provider": "alpha", "providerModel": "vendor/m-small-v2",
                    "price": { "input": 0.10, "cachedInput": 0.025, "output": 0.40, "currency": "USD" },
                    "contextWindow": 131072, "maxOutputTokens": 8192, "supportsTools": true,
                    "admission": { "maxCostPerCall": 0.05 },
                    "cooldown": { "failures": 2, "seconds": 60 }
                  },
                  {
                    "provider": "beta", "providerModel": "m-small",
                    "price": { "input": 0.12, "cachedInput": 0.12, "output": 0.45, "currency": "USD" },
                    "contextWindow": 65536, "maxOutputTokens": 4096,
                    "cooldown": { "failures": 1, "seconds": 300 }
                  }
                ]
              },
              "m-large": {
                "cells": [
                  {
                    "provider": "gamma", "providerModel": "vendor/m-large",
                    "price": { "input": 2.00, "cachedInput": 0.50, "output": 8.00, "currency": "USD" },
                    "contextWindow": 200000, "maxOutputTokens": 16384, "supportsTools": true,
                    "admission": { "maxCostPerCall": 1.00 },
                    "cooldown": { "failures": 3, "seconds": 60 }
                  }
                ]
              }
            },
            "chains": { "decide": ["m-small", "m-large"], "write": ["m-small"], "judge": ["m-small"] }
          },
          "fairouter": { "schemaVersion": 1, "models": { "m-small": { "canonicalName": "…", "quality": [0.7, 0.6] } } }
        }
        """;

    /// <summary>Матрица с правкой: <paramref name="change"/> получает корень JSON.</summary>
    public static string With(Action<JsonNode> change)
    {
        JsonNode root = JsonNode.Parse(Json)!;
        change(root);
        return root.ToJsonString();
    }

    /// <summary>Ячейка раздела по модели и номеру.</summary>
    public static JsonNode Cell(JsonNode root, string model, int index) => root["aif"]!["models"]![model]!["cells"]![index]!;

    public static ModelAsk Ask(ModelRole? role = null, bool tools = false, int? maxTokens = null, string text = "вопрос") => new()
    {
        Role = role ?? ModelRole.Decide,
        Messages = [ModelKit.Text(MessageRole.User, text)],
        ToolMode = ToolMode.Auto,
        Tools = tools ? [new AI.Agents.Contracts.Tools.ToolSpec { Name = "find", Description = "поиск", Parameters = System.Text.Json.JsonDocument.Parse("{}").RootElement, Action = AI.Agents.Contracts.Tools.ToolAction.Read }] : null,
        MaxTokens = maxTokens,
    };

    public static LlmAnswer Ok(string model, long input = 1000, long output = 100, long? cached = null, decimal? reportedCost = null) => new()
    {
        Status = LlmStatus.Ok,
        Text = "ответ " + model,
        Model = model,
        Usage = new ModelUsage { InputTokens = input, OutputTokens = output, CachedInputTokens = cached, Cost = reportedCost },
    };

    public static LlmAnswer Failed(LlmFailure failure) => new()
    {
        Status = LlmStatus.Failed,
        Failure = failure,
        FailureText = "сбой " + failure,
        Usage = new ModelUsage { InputTokens = 10, OutputTokens = 0 },
    };
}

/// <summary>Порты ячеек по имени: заглушки с заданными итогами.</summary>
internal sealed class CellPorts
{
    public Dictionary<string, FakePort> Ports { get; } = [];

    public FakePort this[string cell] => Ports.TryGetValue(cell, out FakePort? port) ? port : Ports[cell] = new FakePort();

    public IModelPort PortOf(ModelCell cell) => this[cell.Name];

    /// <summary>Имена ячеек по порядку вызовов.</summary>
    public List<string> Calls { get; } = [];

    public CellPorts Answer(string cell, LlmAnswer answer)
    {
        this[cell].Answer = answer;
        return this;
    }

    /// <summary>Порт ячейки, который записывает вызов в общий порядок.</summary>
    public IModelPort Recording(ModelCell cell) => new RecordingPort(this, cell.Name);

    private sealed class RecordingPort(CellPorts owner, string name) : IModelPort
    {
        public Task<LlmAnswer> AskAsync(ModelAsk ask, CancellationToken cancellationToken = default)
        {
            owner.Calls.Add(name);
            return owner[name].AskAsync(ask, cancellationToken);
        }

        public IAsyncEnumerable<LlmChunk> StreamAsync(ModelAsk ask, CancellationToken cancellationToken = default)
        {
            owner.Calls.Add(name);
            return owner[name].StreamAsync(ask, cancellationToken);
        }

        public ModelCapabilities Describe(ModelRole role) => ModelKit.Capabilities();
    }
}

/// <summary>Часы, которые двигает тест.</summary>
internal sealed class ManualClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Журнал решений в памяти.</summary>
internal sealed class ListJournal : IRoutingJournal
{
    public List<RoutingDecision> Decisions { get; } = [];

    public List<CallRecord> Records { get; } = [];

    public ValueTask WriteAsync(RoutingDecision decision, CancellationToken cancellationToken)
    {
        Decisions.Add(decision);
        return ValueTask.CompletedTask;
    }

    public ValueTask WriteAsync(CallRecord record, CancellationToken cancellationToken)
    {
        Records.Add(record);
        return ValueTask.CompletedTask;
    }
}

/// <summary>Политика из делегата.</summary>
internal sealed class DelegatePolicy(Func<OrderRequest, CancellationToken, ValueTask<IReadOnlyList<ModelCell>>> order) : IModelOrderPolicy
{
    public int Calls { get; private set; }

    public ValueTask<IReadOnlyList<ModelCell>> OrderAsync(OrderRequest request, CancellationToken cancellationToken)
    {
        Calls++;
        return order(request, cancellationToken);
    }
}
