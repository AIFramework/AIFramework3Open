using System.Text.Json;
using AI.DataStructs.Algebraic;
using AI.ML.Classification;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// LDA Фишера против sklearn <c>LinearDiscriminantAnalysis(solver="lsqr")</c> (волна 6, Н6): коэффициенты, свободные
/// члены, вероятности и метки на 12 новых точках. Эталон — <c>Tools/MathGolden/export_lda_golden.py</c>.
/// </summary>
public sealed class LinearDiscriminantGoldenTests
{
    [Fact]
    public void Lda_MatchesSklearn()
    {
        JsonElement g = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "lda.json"))).RootElement;
        Vector[] Rows(string name) => [.. g.GetProperty(name).EnumerateArray().Select(r => new Vector([.. r.EnumerateArray().Select(v => v.GetDouble())]))];

        var model = new LinearDiscriminant();
        model.Train(Rows("x"), [.. g.GetProperty("y").EnumerateArray().Select(v => v.GetInt32())]);

        Vector[] coef = Rows("coef");
        double[] intercept = [.. g.GetProperty("intercept").EnumerateArray().Select(v => v.GetDouble())];
        for (int c = 0; c < coef.Length; c++)
        {
            for (int j = 0; j < coef[c].Count; j++)
                Assert.Equal(coef[c][j], model.Coefficients[c][j], 1e-10);
            Assert.Equal(intercept[c], model.Intercepts[c], 1e-10);
        }

        Vector[] probe = Rows("probe"), proba = Rows("proba");
        int[] predict = [.. g.GetProperty("predict").EnumerateArray().Select(v => v.GetInt32())];
        for (int i = 0; i < probe.Length; i++)
        {
            Assert.Equal(predict[i], model.Classify(probe[i]));
            Vector p = model.ClassifyProbVector(probe[i]);
            for (int c = 0; c < p.Count; c++)
                Assert.Equal(proba[i][c], p[c], 1e-12);
        }
    }
}
