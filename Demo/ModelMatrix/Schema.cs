using System.Text.Json;
using AI.Agents.Contracts.Models;

namespace ModelMatrixDemo;

/// <summary>Ответ по схеме: неверный → повтор с замечанием → верный; дважды неверный → SchemaViolation с перечнем.</summary>
public static class Schema
{
    public static async Task Run()
    {
        JsonElement schema = JsonDocument.Parse("""
            {"type":"object","required":["topic","style"],"additionalProperties":false,"properties":{"topic":{"type":"string","minLength":1},
             "style":{"anyOf":[{"type":"string","minLength":1},{"type":"null"}]}}}
            """).RootElement;
        ModelAsk ask = Rules.Ask("тема и стиль") with { Schema = schema, SchemaName = "topic" };
        string[][] scripts = [["""{"topic":""}""", """Вот: ```json {"topic":"космос","style":null}```"""], ["не знаю", """{"topic":"x","style":""}"""]];
        foreach (string[] replies in scripts)
        {
            LlmAnswer a = await SchemaCall.AskAsync(new Replies(replies), ask, SchemaDelivery.Text);
            Console.WriteLine($"  {a.Status} {a.Failure} повтор={a.Structured!.Retried}: {a.Text ?? string.Join("; ", a.Structured.Issues!)}");
        }
    }

    /// <summary>Модель-заглушка: отвечает заданными текстами по очереди.</summary>
    private sealed class Replies(string[] texts) : IModelPort
    {
        private int _next;

        public Task<LlmAnswer> AskAsync(ModelAsk ask, CancellationToken cancellationToken = default) =>
            Task.FromResult(new LlmAnswer { Status = LlmStatus.Ok, Text = texts[_next++] });

        public ModelCapabilities Describe(ModelRole role) => throw new NotSupportedException();
    }
}
