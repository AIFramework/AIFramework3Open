using System.Text.Json.Nodes;

namespace AI.Agents.Interop.Tests.Models.Routing;

/// <summary>
/// Синтетическая матрица схемы 2: режимы personal, work, contour (без выхода наружу); провайдеры alpha (наружу,
/// только personal), beta (наружу, personal и work), local (свой сервер, все режимы); роли из открытого набора.
/// </summary>
internal static class ModeKit
{
    public const string Json = """
        {
          "aif": {
            "schemaVersion": 2,
            "modes": {
              "personal": { "outboundAllowed": true },
              "work": { "outboundAllowed": true },
              "contour": { "outboundAllowed": false }
            },
            "providers": {
              "alpha": { "outbound": true, "modes": ["personal"] },
              "beta": { "outbound": true, "modes": ["personal", "work"] },
              "local": { "outbound": false, "modes": ["personal", "work", "contour"] }
            },
            "models": {
              "m-chat": {
                "cells": [
                  { "provider": "alpha", "providerModel": "alpha/m-chat", "contextWindow": 32768, "maxOutputTokens": 4096, "cooldown": { "failures": 3, "seconds": 60 } },
                  { "provider": "beta", "providerModel": "beta/m-chat", "contextWindow": 32768, "maxOutputTokens": 4096, "cooldown": { "failures": 3, "seconds": 60 } },
                  { "provider": "local", "providerModel": "m-chat-q4", "contextWindow": 32768, "maxOutputTokens": 4096, "cooldown": { "failures": 3, "seconds": 60 } }
                ]
              },
              "m-judge": {
                "cells": [
                  { "provider": "beta", "providerModel": "beta/m-judge", "contextWindow": 16384, "maxOutputTokens": 1024, "cooldown": { "failures": 3, "seconds": 60 } },
                  { "provider": "local", "providerModel": "m-judge", "modes": ["contour"], "contextWindow": 16384, "maxOutputTokens": 1024, "cooldown": { "failures": 3, "seconds": 60 } }
                ]
              },
              "m-embed": {
                "cells": [
                  { "provider": "beta", "providerModel": "beta/m-embed", "contextWindow": 8192, "maxOutputTokens": 1, "cooldown": { "failures": 3, "seconds": 60 } }
                ]
              }
            },
            "chains": {
              "answer": { "personal": ["m-chat"], "work": ["m-chat"], "contour": ["m-chat"] },
              "judge": { "personal": ["m-judge"], "work": ["m-judge"], "contour": ["m-judge"] },
              "embed": { "personal": ["m-embed"], "work": ["m-embed"], "contour": [] }
            }
          }
        }
        """;

    /// <summary>Матрица с правкой: <paramref name="change"/> получает раздел <c>aif</c>.</summary>
    public static string With(Action<JsonNode> change)
    {
        JsonNode root = JsonNode.Parse(Json)!;
        change(root["aif"]!);
        return root.ToJsonString();
    }
}
