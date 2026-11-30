using System.Text.Json;
using AI.DataStructs.Algebraic;
using AI.ML.Classification;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// SVM против sklearn <c>svm.SVC(C=1, gamma="scale", degree=3, coef0=0,5, tol=1e-8)</c> (волна 6, Н6): решающая
/// функция двух классов (до 1e-4 отн.: обе останавливаются по ККТ с допуском 1e-8, а у линейного ядра ранга 2 α не единственны и b известен с той же точностью; фактически 2e-5), предсказания трёх классов («один против одного»), число опорных векторов.
/// Эталон — <c>Tools/MathGolden/export_svm_golden.py</c>.
/// </summary>
public sealed class SupportVectorGoldenTests
{
    private static JsonElement Case(string name) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "svm.json"))).RootElement.GetProperty(name);

    private static Vector[] Rows(JsonElement g, string name) =>
        [.. g.GetProperty(name).EnumerateArray().Select(r => new Vector([.. r.EnumerateArray().Select(v => v.GetDouble())]))];

    private static int[] Ints(JsonElement g, string name) => [.. g.GetProperty(name).EnumerateArray().Select(v => v.GetInt32())];

    [Theory]
    [InlineData("linear", SvmKernel.Linear)]
    [InlineData("rbf", SvmKernel.Rbf)]
    [InlineData("poly", SvmKernel.Polynomial)]
    public void Svc_MatchesSklearn(string name, SvmKernel kernel)
    {
        foreach (string classes in new[] { "bin", "tri" })
        {
            JsonElement g = Case($"{name}_{classes}");
            var model = new SupportVectorClassifier { Kernel = kernel, C = 1, Degree = 3, Coef0 = 0.5, Tolerance = 1e-8 };
            model.Train(Rows(g, "x"), Ints(g, "y"));

            Assert.Equal(g.GetProperty("gamma").GetDouble(), model.FittedGamma, 1e-12);
            Assert.Equal(g.GetProperty("n_support").GetInt32(), model.SupportVectors.Length);

            Vector[] probe = Rows(g, "probe");
            int[] predict = Ints(g, "predict");
            for (int i = 0; i < probe.Length; i++)
                Assert.Equal(predict[i], model.Classify(probe[i]));

            Assert.Equal(Ints(g, "train_predict"), Rows(g, "x").Select(model.Classify).ToArray());

            if (classes == "bin")
            {
                // sklearn: f > 0 — класс 1; здесь машина «0 против 1»: f > 0 — класс 0
                double[] decision = [.. g.GetProperty("decision").EnumerateArray().Select(v => v.GetDouble())];
                for (int i = 0; i < probe.Length; i++)
                    Assert.Equal(decision[i], -model.Decision(probe[i])[0], 1e-4 * Math.Max(1, Math.Abs(decision[i])));
            }
        }
    }
}
