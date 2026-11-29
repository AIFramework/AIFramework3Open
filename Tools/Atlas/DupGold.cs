namespace AiFramework.Tools.Atlas;

/// <summary>
/// Эталон дублей: пары, проверенные чтением кода до того, как детектор их увидел.
/// </summary>
/// <remarks>
/// <para>
/// История git здесь почти бесполезна: 62 сжатых коммита, и прошлые дубли в них не
/// разделены на «до» и «после». Поэтому эталон собран из живого кода: сначала выбраны
/// одноимённые нетривиальные методы разных типов, потом каждая пара прочитана глазами.
/// Выбор шёл по коду, а не по выдаче детектора, чтобы эталон не подстраивался под него.
/// </para>
/// <para>
/// Положительные пары — дубли в любом смысле: дословная копия, тот же алгоритм другими
/// словами, та же функция другим алгоритмом. Отрицательные — совпадение имени без общего
/// смысла и обёртка, вызывающая другой метод.
/// </para>
/// </remarks>
public static class DupGold
{
    /// <summary>Пара, ожидание и почему.</summary>
    public sealed record Pair(string A, string B, bool Duplicate, string Note);

    /// <summary>Пары эталона (XML doc ID).</summary>
    public static IReadOnlyList<Pair> Pairs { get; } =
    [
        new("M:AI.Solvers.Pde.FiniteElement.ElasticityProblem.Transpose(System.Double[0:,0:])",
            "M:AI.DataStructs.Algebraic.Matrix.Transpose", true,
            "транспонирование: своё на double[,] и метод Matrix"),
        new("M:AI.ControlSystems.Internal.ControlLinAlg.Eye(System.Int32)",
            "M:AI.DataStructs.Algebraic.Matrix.Identity(System.Int32)", true,
            "единичная матрица дважды: в ControlSystems и в ядре"),
        new("M:AI.HighLevelFunctions.ActivationFunctions.Softmax(AI.DataStructs.Algebraic.Vector)",
            "M:AI.ML.SequenceAnalysis.SeqAnalyze.ClassifierS2V.SoftMax(AI.DataStructs.Algebraic.Vector)", true,
            "softmax; во втором нет вычитания максимума — разойдётся на больших входах"),
        new("M:AI.HighLevelFunctions.ActivationFunctions.Sigmoid(AI.DataStructs.Algebraic.Vector,System.Double)",
            "M:AI.ML.SequenceAnalysis.SeqAnalyze.ClassifierS2V.Sigmoid(AI.DataStructs.Algebraic.Vector)", true,
            "сигмоида по вектору"),

        new("M:AI.HighLevelFunctions.FunctionsForEachElements.Gamma(System.Double)",
            "M:AI.BackEnds.DSP.NWaves.Filters.Fda.Remez.Gamma(System.Int32)", false,
            "гамма-функция и вспомогательный шаг алгоритма Ремеза: совпало только имя"),
        new("M:AI.Economics.Marketing.MarketingMixModel.Median(System.Double[])",
            "M:AI.Script.Vision.CvModule.Median(AI.Script.Binding.IScriptContext,AI.Script.Runtime.ScriptValue,System.Int32)", false,
            "медиана ряда и медианный фильтр изображения"),
        new("M:AI.ML.NeuralNetworks.V2.Tensor.Transpose(System.Int32,System.Int32)",
            "M:AI.Solvers.Pde.FiniteElement.ElasticityProblem.Transpose(System.Double[0:,0:])", false,
            "перестановка осей тензора без копирования и транспонирование матрицы"),
        new("M:AI.HighLevelFunctions.FunctionsForEachElements.Erf(AI.DataStructs.Algebraic.Vector)",
            "M:AI.HighLevelFunctions.FunctionsForEachElements.Erf(System.Double)", false,
            "перегрузка по вектору вызывает скалярную: обёртка, а не дубль"),

        // Пары, которые были дублями до сведения (28–29.11.2026): теперь обе стороны — обёртки над одним каноном
        new("M:AI.BackEnds.DSP.NWaves.Utils.MathUtilsDSP.Factorial(System.Int32)",
            "M:AI.Script.Std.MathModule.Factorial(System.Int32)", false,
            "обе — обёртки над SpecialFunctions.Factorial (до сведения были дублем)"),
        new("M:AI.HighLevelFunctions.FunctionsForEachElements.LogGamma(System.Double)",
            "M:AI.Statistics.StatInference.LogGamma(System.Double)", false,
            "оба [Obsolete]-переходника к SpecialFunctions.LogGamma (до сведения — два разных Ланцоша)"),
        new("M:AI.ClassicMath.MatrixUtils.LU.Determinant(AI.DataStructs.Algebraic.Matrix)",
            "M:AI.HighLevelFunctions.LuDecomposition.Determinant(AI.DataStructs.Algebraic.Matrix)", false,
            "[Obsolete]-переходник и канон LU (до сведения LU в ClassicMath было своим разложением)"),
    ];
}
