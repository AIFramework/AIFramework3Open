using System.Text.RegularExpressions;
using AIFramework.UnitTests.Dsp;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Храповик моста ядро ↔ нейросети (Н2): Vector/Matrix переводятся в V2.Tensor только через
/// <c>Tensor.FromVector/FromMatrix</c> и неявные преобразования, объявленные в самом тензоре. Признак самодельного
/// моста — поэлементное приведение <c>(float)x[i]</c> в файле, который работает с V2.
/// </summary>
/// <remarks>
/// В src таких мостов нет, кроме дома (было: AI.Script.Nn Features и Response, Tests/MLTest, RLTest). Остаток в Demo и Tests — окна временных рядов и сетки для графиков:
/// это подготовка данных, а не перевод типа; число только уменьшается.
/// </remarks>
public sealed partial class TensorBridgeRatchetTests
{
    private static readonly Dictionary<string, int> Allowed = new(StringComparer.Ordinal)
    {
        // Дом моста: перевод double → float32 в FromVector/FromMatrix
        ["src/AI.NeuralNetworks/V2/Tensor.Bridges.cs"] = 1,
        ["Demo/WebUI/AiFrameworkDemo/AiFrameworkDemo/Modules/NeuralNetworks/NeuralNetworksDemoRunner.Classification.cs"] = 4,
        ["Demo/WebUI/AiFrameworkDemo/AiFrameworkDemo/Modules/NeuralNetworks/NeuralNetworksDemoRunner.Compare.cs"] = 5,
        ["Demo/WebUI/AiFrameworkDemo/AiFrameworkDemo/Modules/NeuralNetworks/NeuralNetworksDemoRunner.Features.cs"] = 2,
        ["Demo/WebUI/AiFrameworkDemo/AiFrameworkDemo/Modules/NeuralNetworks/NeuralNetworksDemoRunner.Filter.cs"] = 3,
        ["Demo/WebUI/AiFrameworkDemo/AiFrameworkDemo/Modules/NeuralNetworks/NeuralNetworksDemoRunner.Lstm.cs"] = 3,
        ["Demo/WebUI/AiFrameworkDemo/AiFrameworkDemo/Modules/NeuralNetworks/NeuralNetworksDemoRunner.Regression.cs"] = 13,
        ["Demo/WebUI/AiFrameworkDemo/AiFrameworkDemo/Modules/NeuralNetworks/NeuralNetworksDemoRunner.Sequence.cs"] = 3,
        ["Demo/WebUI/AiFrameworkDemo/AiFrameworkDemo/Modules/NeuralNetworks/NeuralNetworksDemoRunner.Transformer.cs"] = 3,
        ["Tests/DataPrepaire/PPLS/RLTest/Form1.cs"] = 1,
        ["Tests/RNNTest/Form1.cs"] = 2,
    };

    [Fact]
    public void CoreToTensor_GoesThroughOneBridge()
    {
        string root = DspGolden.RepositoryRoot;
        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string dir in new[] { "src", "Demo", "Tests", "Tools" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, dir), "*.cs", SearchOption.AllDirectories))
            {
                string path = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (path.Split('/').Any(part => part is "bin" or "obj" or "bin-light" or "obj-light") || path.EndsWith("/TensorBridgeRatchetTests.cs", StringComparison.Ordinal))
                    continue;

                string code = File.ReadAllText(file);
                if (!code.Contains("NeuralNetworks.V2", StringComparison.Ordinal))
                    continue;

                int count = FloatCast().Matches(code).Count;
                if (count > 0)
                    found[path] = count;
            }
        }

        string[] grown = [.. found.Where(p => p.Value > Allowed.GetValueOrDefault(p.Key)).Select(p => $"{p.Key}: {p.Value} (разрешено {Allowed.GetValueOrDefault(p.Key)})")];
        Assert.True(grown.Length == 0, "Самодельный мост Vector/Matrix → V2.Tensor — используйте Tensor.FromVector/FromMatrix: " + string.Join("; ", grown));

        string[] shrunk = [.. Allowed.Where(p => found.GetValueOrDefault(p.Key) < p.Value).Select(p => $"{p.Key}: {found.GetValueOrDefault(p.Key)}")];
        Assert.True(shrunk.Length == 0, "Мостов стало меньше — уменьшите Allowed: " + string.Join("; ", shrunk));
    }

    [GeneratedRegex(@"\(float\)\s*[A-Za-z_][A-Za-z_0-9.]*\[[^\]]+\]")]
    private static partial Regex FloatCast();
}
