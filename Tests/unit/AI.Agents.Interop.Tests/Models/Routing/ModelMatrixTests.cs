using System.Reflection;
using System.Text.Json.Nodes;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using Xunit;

namespace AI.Agents.Interop.Tests.Models.Routing;

/// <summary>
/// Матрица «модель × провайдер»: загрузка, каждая ошибка валидатора с путем, предупреждение о валютах, редактор.
/// Данные синтетические (<see cref="MatrixKit"/>).
/// </summary>
public sealed class ModelMatrixTests
{
    [Fact]
    public void Load_SyntheticMatrix_CellsChainsAndNoWarnings()
    {
        ModelMatrix matrix = ModelMatrix.Load(MatrixKit.Json);

        Assert.Equal(["m-small@alpha", "m-small@beta", "m-large@gamma"], matrix.Cells.Select(c => c.Name));
        Assert.Equal(["m-small", "m-large"], matrix.ChainOf(ModelRole.Decide));
        Assert.True(matrix.Cell("m-small@alpha").SupportsTools);
        Assert.False(matrix.Cell("m-small@beta").SupportsTools);
        Assert.Null(matrix.Cell("m-small@beta").Admission.MaxCostPerCall);
        Assert.Empty(matrix.Warnings);
    }

    [Fact]
    public void Cell_HasNoPublicConstructor_PolicyCannotInventOne()
    {
        Assert.Empty(typeof(ModelCell).GetConstructors(BindingFlags.Public | BindingFlags.Instance));
    }

    [Fact]
    public void CostOf_TokensTimesCellPrice_CachedPartAtCachedPrice()
    {
        ModelCell cell = ModelMatrix.Load(MatrixKit.Json).Cell("m-small@alpha");

        decimal? cost = cell.CostOf(new ModelUsage { InputTokens = 1_000_000, CachedInputTokens = 400_000, OutputTokens = 100_000, Cost = 99m });

        // 600К × 0.10 + 400К × 0.025 + 100К × 0.40 = 0.06 + 0.01 + 0.04; сообщенная провайдером стоимость не берется.
        Assert.Equal(0.11m, cost);
    }

    public static TheoryData<string, MatrixIssueKind, string> Errors() => new()
    {
        { """{"aif":{"schemaVersion":3,"models":{},"chains":{}}}""", MatrixIssueKind.SchemaVersion, "$.aif.schemaVersion" },
        { """{"other":{}}""", MatrixIssueKind.Missing, "$.aif" },
        { "не json", MatrixIssueKind.Missing, "$" },
    };

    [Theory]
    [MemberData(nameof(Errors))]
    public void Validate_BrokenFile_ErrorWithPath(string json, MatrixIssueKind kind, string path)
    {
        MatrixValidation validation = ModelMatrix.Validate(json);

        Assert.False(validation.IsValid);
        Assert.Contains(validation.Errors, e => e.Kind == kind && e.Path == path);
    }

    public static TheoryData<string, MatrixIssueKind, string> CellErrors() => new()
    {
        { "providerModel=", MatrixIssueKind.Missing, "$.aif.models.m-small.cells[0].providerModel" },
        { "requiresTools=true", MatrixIssueKind.UnknownField, "$.aif.models.m-small.cells[0].requiresTools" },
        { "price.input=-1", MatrixIssueKind.Contradiction, "$.aif.models.m-small.cells[0].price.input" },
        { "contextWindow=0", MatrixIssueKind.Contradiction, "$.aif.models.m-small.cells[0].contextWindow" },
        { "maxOutputTokens=200000", MatrixIssueKind.Contradiction, "$.aif.models.m-small.cells[0].maxOutputTokens" },
        { "cooldown.failures=0", MatrixIssueKind.Contradiction, "$.aif.models.m-small.cells[0].cooldown.failures" },
        { "cooldown.seconds=0", MatrixIssueKind.Contradiction, "$.aif.models.m-small.cells[0].cooldown.seconds" },
        { "price=", MatrixIssueKind.Contradiction, "$.aif.models.m-small.cells[0].admission.maxCostPerCall" },
        { "provider=beta", MatrixIssueKind.Contradiction, "$.aif.models.m-small.cells[1].provider" },
    };

    [Theory]
    [MemberData(nameof(CellErrors))]
    public void Validate_BrokenCell_ErrorWithPath(string change, MatrixIssueKind kind, string path)
    {
        string json = MatrixKit.With(root =>
        {
            // Ячейка 1 получает провайдера ячейки 0, чтобы проверить «ячейка задана дважды».
            JsonNode cell = change == "provider=beta" ? MatrixKit.Cell(root, "m-small", 1) : MatrixKit.Cell(root, "m-small", 0);
            string[] parts = change.Split('=');
            string[] path = parts[0].Split('.');
            JsonObject target = path.Length == 1 ? cell.AsObject() : cell[path[0]]!.AsObject();
            string field = path[^1];
            if (change == "provider=beta")
                target[field] = "alpha";
            else if (parts[1] == "")
                target.Remove(field);
            else
                target[field] = JsonNode.Parse(parts[1]);
        });

        MatrixValidation validation = ModelMatrix.Validate(json);

        Assert.Contains(validation.Errors, e => e.Kind == kind && e.Path == path);
    }

    [Fact]
    public void Validate_Chains_EmptyUnknownDuplicateAndNoAdmissibleCells()
    {
        string json = MatrixKit.With(root =>
        {
            JsonObject chains = root["aif"]!["chains"]!.AsObject();
            chains["write"] = new JsonArray();
            chains["judge"] = new JsonArray("m-huge");
            chains["see"] = new JsonArray("m-small", "m-small");

            // m-large сужена устаревшим admission.roles (работает до 5.0) до decide и write: в цепочке plan у нее нет
            // допустимой ячейки.
            MatrixKit.Cell(root, "m-large", 0)["admission"]!["roles"] = new JsonArray("decide", "write");
            chains["plan"] = new JsonArray("m-large");
        });

        MatrixValidation validation = ModelMatrix.Validate(json);

        Assert.Contains(validation.Errors, e => e.Kind == MatrixIssueKind.EmptyChain && e.Path == "$.aif.chains.write");
        Assert.Contains(validation.Errors, e => e.Kind == MatrixIssueKind.UnknownModel && e.Path == "$.aif.chains.judge[0]");
        Assert.Contains(validation.Errors, e => e.Kind == MatrixIssueKind.Contradiction && e.Path == "$.aif.chains.see[1]");
        Assert.Contains(validation.Errors, e => e.Kind == MatrixIssueKind.NoAdmissibleCells && e.Path == "$.aif.chains.plan[0]");
        Assert.Equal(4, validation.Errors.Count);
    }

    [Fact]
    public void Validate_DisabledLastCell_NoAdmissibleCells()
    {
        string json = MatrixKit.With(root => MatrixKit.Cell(root, "m-large", 0)["enabled"] = false);

        MatrixValidation validation = ModelMatrix.Validate(json);

        Assert.Contains(validation.Errors, e => e.Kind == MatrixIssueKind.NoAdmissibleCells && e.Path == "$.aif.chains.decide[1]");
    }

    [Fact]
    public void Load_AllErrorsAtOnce_InException()
    {
        string json = MatrixKit.With(root =>
        {
            MatrixKit.Cell(root, "m-small", 0)["contextWindow"] = 0;
            MatrixKit.Cell(root, "m-small", 1)["cooldown"]!["failures"] = 0;
        });

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => ModelMatrix.Load(json));

        Assert.Equal(2, ModelMatrix.Validate(json).Errors.Count);
        Assert.Contains("cells[0].contextWindow", error.Message);
        Assert.Contains("cells[1].cooldown.failures", error.Message);
    }

    [Fact]
    public void Validate_OneModelTwoCurrencies_WarningNotError()
    {
        string json = MatrixKit.With(root => MatrixKit.Cell(root, "m-small", 1)["price"]!["currency"] = "EUR");

        MatrixValidation validation = ModelMatrix.Validate(json);
        ModelMatrix matrix = ModelMatrix.Load(json);

        Assert.True(validation.IsValid);
        MatrixIssue warning = Assert.Single(validation.Warnings);
        Assert.Equal(MatrixIssueKind.MixedCurrency, warning.Kind);
        Assert.Equal("$.aif.models.m-small", warning.Path);
        Assert.Single(matrix.Warnings);
    }

    [Fact]
    public void Editor_Disable_CellOffOtherSectionsKept()
    {
        string json = MatrixEditor.SetEnabled(MatrixKit.Json, "m-small@beta", enabled: false);

        ModelMatrix matrix = ModelMatrix.Load(json);
        Assert.False(matrix.Cell("m-small@beta").Enabled);
        Assert.Contains("canonicalName", json);
        Assert.Contains("- m-small@beta", MatrixEditor.Table(matrix));

        Assert.True(ModelMatrix.Load(MatrixEditor.SetEnabled(json, "m-small@beta", enabled: true)).Cell("m-small@beta").Enabled);
    }

    [Fact]
    public void Editor_DisableLastAdmissibleCell_Refused()
    {
        Assert.Throws<InvalidDataException>(() => MatrixEditor.SetEnabled(MatrixKit.Json, "m-large@gamma", enabled: false));
        Assert.Throws<ArgumentException>(() => MatrixEditor.SetEnabled(MatrixKit.Json, "m-none@alpha", enabled: false));
    }

    [Fact]
    public void Editor_Report_ErrorsThenWarnings()
    {
        string report = MatrixEditor.Report(ModelMatrix.Validate(MatrixKit.With(root => MatrixKit.Cell(root, "m-small", 0)["contextWindow"] = -5)));

        Assert.StartsWith("Ошибок: 1.", report);
        Assert.Contains("$.aif.models.m-small.cells[0].contextWindow", report);
    }
}
