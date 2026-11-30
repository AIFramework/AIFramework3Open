using System.Xml.Linq;
using AIFramework.UnitTests.Dsp;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Храповик слоёв: сборки, которым владелец оставил опору только на ядро, не получают новых ссылок.
/// AI.DSP — решение М12 (поиск формант с KNN перенесён в AI.SignalLabs, ступенька — в ядро, эллиптические функции —
/// в ядро); AI.Fuzzy — после переноса FuzzyClassifier в AI.ML и LingVarGaussian в AI.KNN.
/// </summary>
public class LayerReferenceTests
{
    [Theory]
    [InlineData("AI.DSP")]
    [InlineData("AI.Fuzzy")]
    public void Assembly_ReferencesOnlyCore(string assembly)
    {
        string project = Path.Combine(DspGolden.RepositoryRoot, "src", assembly, assembly + ".csproj");
        string[] references = [.. XDocument.Load(project)
            .Descendants("ProjectReference")
            .Select(r => Path.GetFileNameWithoutExtension((string)r.Attribute("Include")!.Value.Replace('\\', '/')))];

        Assert.Equal(["AI"], references);
    }
}
