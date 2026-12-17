using System.Reflection;
using System.Text.Json;
using AI.LLM.Core.Models.Common.Requests;
using AI.LLM.UnitTests.Fakes;
using Xunit;

namespace AI.LLM.UnitTests;

/// <summary>
/// Р-9 (в), волна 8: конструктор <see cref="GenerateSettings"/> сохраняет прежние значения, но помечен устаревшим —
/// эти значения обрезают ответ на 3012 токенах. Новый способ создания требует выбора: явно заданные поля
/// (<see cref="GenerateSettings.With"/>) или явное «ничего не задано» (<see cref="GenerateSettings.ProviderDefaults"/>).
/// Незаданное поле — <see langword="null"/>, на провод не уходит. Эталон тел снят с провода до правки.
/// </summary>
public sealed class GenerateSettingsDefaultsTests
{
    private const string Former =
        """{"model":"модель","messages":[{"role":"user","content":"вопрос"}],"temperature":0.1,"repetition_penalty":1.05,"top_p":0.95,"top_k":20,"min_tokens":8,"max_tokens":3012,"stream":true}""";

    private const string FormerNamed =
        """{"model":"модель","messages":[{"role":"user","content":"вопрос"}],"temperature":0,"repetition_penalty":1.05,"top_p":0.95,"top_k":20,"min_tokens":8,"max_tokens":200,"stream":true}""";

    private const string NothingSet = """{"model":"модель","messages":[{"role":"user","content":"вопрос"}],"stream":true}""";

    private static readonly string[] GenerationFields = ["temperature", "repetition_penalty", "top_p", "top_k", "min_tokens", "max_tokens"];

#pragma warning disable CS0618 // прежний конструктор проверяется намеренно
    [Fact]
    public async Task FormerConstructor_SendsFormerBody_ByteForByte()
    {
        Assert.Equal(Former, await WireCapture.BodyOf(new GenerateSettings()));
        Assert.Equal(FormerNamed, await WireCapture.BodyOf(new GenerateSettings(temperature: 0, maxTokens: 200)));
    }

    /// <summary>
    /// Места библиотеки, что раньше звали прежний конструктор (агенты, планировщик, ReAct, адаптер SK), перешли на
    /// <see cref="GenerateSettings.With"/> с прежними скрытыми значениями, названными явно: тело то же побайтно.
    /// </summary>
    [Theory]
    [InlineData(0.0, 16)]
    [InlineData(0.1, 1200)]
    [InlineData(0.3, 2048)]
    [InlineData(0.7, null)]
    public async Task LibrarySites_KeepFormerBody_WithHiddenValuesNamed(double temperature, int? maxTokens)
    {
        string former = await WireCapture.BodyOf(new GenerateSettings(temperature: temperature, maxTokens: maxTokens));

        string named = await WireCapture.BodyOf(GenerateSettings.With(
            temperature: temperature, maxTokens: maxTokens, topP: 0.95, topK: 20, minTokens: 8, repetitionPenalty: 1.05));

        Assert.Equal(former, named);
    }
#pragma warning restore CS0618

    [Fact]
    public async Task NothingSet_SendsNoGenerationFields()
    {
        Assert.Equal(NothingSet, await WireCapture.BodyOf(GenerateSettings.ProviderDefaults()));
        Assert.Equal(NothingSet, await WireCapture.BodyOf(GenerateSettings.With()));
        Assert.Equal(NothingSet, await WireCapture.BodyOf(new GenerateSettings(GenerateSettings.Unset)));
    }

    /// <summary>Явный выбор «ничего не задано» с инициализатором: уходит только заданное в инициализаторе.</summary>
    [Fact]
    public async Task Unset_WithInitializer_SendsOnlyInitialized()
    {
        string body = await WireCapture.BodyOf(new GenerateSettings(GenerateSettings.Unset) { MaxTokens = 512, IncludeUsage = true });

        using JsonDocument json = JsonDocument.Parse(body);
        Assert.Equal(512, json.RootElement.GetProperty("max_tokens").GetInt32());
        foreach (string field in GenerationFields.Where(f => f != "max_tokens"))
            Assert.False(json.RootElement.TryGetProperty(field, out _), field);
        Assert.Throws<ArgumentNullException>(() => new GenerateSettings((GenerateSettings.UnsetChoice)null!));
    }

    /// <summary>Каждое поле, заданное явно, уходит одно: прочие поля генерации на провод не попадают.</summary>
    [Theory]
    [InlineData("temperature", "0.3")]
    [InlineData("repetition_penalty", "1.1")]
    [InlineData("top_p", "0.5")]
    [InlineData("top_k", "40")]
    [InlineData("min_tokens", "4")]
    [InlineData("max_tokens", "700")]
    public async Task With_SendsOnlyWhatIsSet(string field, string value)
    {
        GenerateSettings settings = field switch
        {
            "temperature" => GenerateSettings.With(temperature: 0.3),
            "repetition_penalty" => GenerateSettings.With(repetitionPenalty: 1.1),
            "top_p" => GenerateSettings.With(topP: 0.5),
            "top_k" => GenerateSettings.With(topK: 40),
            "min_tokens" => GenerateSettings.With(minTokens: 4),
            "max_tokens" => GenerateSettings.With(maxTokens: 700),
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };

        using JsonDocument body = JsonDocument.Parse(await WireCapture.BodyOf(settings));

        foreach (string name in GenerationFields)
        {
            bool sent = body.RootElement.TryGetProperty(name, out JsonElement element);
            Assert.Equal(name == field, sent);
            if (sent)
                Assert.Equal(value, element.GetRawText());
        }
    }

    [Fact]
    public void With_ReasoningEffort_IsSet_StreamMethodAsBefore()
    {
        GenerateSettings settings = GenerateSettings.With(reasoningEffort: "low");

        Assert.Equal("low", settings.ReasoningEffort);
        Assert.Equal(GenerateSettings.ProviderDefaults().StreamMethod, settings.StreamMethod);
    }

    [Fact]
    public void FormerConstructor_IsObsolete_AndNamesTheWayOut()
    {
        ConstructorInfo constructor = typeof(GenerateSettings).GetConstructors().Single(c => c.GetParameters().Any(p => p.Name == "temperature"));
        ObsoleteAttribute? obsolete = constructor.GetCustomAttribute<ObsoleteAttribute>();

        Assert.NotNull(obsolete);
        Assert.Contains("3012", obsolete.Message, StringComparison.Ordinal);
        Assert.Contains("GenerateSettings.With(", obsolete.Message, StringComparison.Ordinal);
        Assert.Contains("GenerateSettings.ProviderDefaults()", obsolete.Message, StringComparison.Ordinal);
        Assert.Contains("new GenerateSettings(GenerateSettings.Unset)", obsolete.Message, StringComparison.Ordinal);
        Assert.Contains("ModelAsk", obsolete.Message, StringComparison.Ordinal);
        Assert.False(obsolete.IsError);
    }
}
