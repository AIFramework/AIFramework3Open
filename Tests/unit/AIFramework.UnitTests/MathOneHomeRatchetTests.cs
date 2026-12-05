using System.Text.RegularExpressions;
using AIFramework.UnitTests.Dsp;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Храповик математического ядра: у каждого понятия один дом, копии не появляются заново.
/// </summary>
/// <remarks>
/// <para>
/// Каждая проверка считает по тексту <c>src</c> места, где понятие определено, и сравнивает с
/// разрешённым списком: дом понятия и поимённо перечисленные остатки — адаптеры без своей логики
/// под старыми публичными именами и случаи с записанной причиной. Новый файл или лишнее
/// определение в старом роняет тест. Число только уменьшается: когда адаптер удаляют, его строка
/// уходит из списка — тест напомнит об этом сам.
/// </para>
/// <para>
/// Проверяется текст, а не поведение: вторая реализация логарифма гамма-функции собирается и
/// проходит свои тесты, просто однажды начинает отвечать иначе, чем первая.
/// </para>
/// </remarks>
public sealed partial class MathOneHomeRatchetTests
{
    private static readonly Lazy<IReadOnlyList<(string Path, string Code)>> s_sources = new(LoadSources);

    // --- спецфункции ---

    /// <summary>
    /// Определения гамма-функции, её логарифма, неполных гамма- и бета-функций, функции ошибок и факториала.
    /// </summary>
    private static readonly Dictionary<string, int> s_specialFunctions = new(StringComparer.Ordinal)
    {
        // Дом: Gamma, LogGamma, LogBeta, RegularizedGammaP/Q, RegularizedBeta, Erf, Erfc, Factorial, LogFactorial
        // и их закрытые части (GammaPrefactor, GammaSeries, GammaFraction, BetaDirect, BetaFraction, LogGammaNearOne)
        ["src/AI/HighLevelFunctions/SpecialFunctions.cs"] = 16,
        // [Obsolete]-адаптеры Gamma, LogGamma, Erf, Erfc, Factorial и поэлементные Erf(Vector), Factorial(Vector)
        ["src/AI/HighLevelFunctions/FunctionsForEachElements.cs"] = 7,
        // [Obsolete]-адаптеры Erf, Erfc, LogGamma
        ["src/AI/Statistics/StatInference.cs"] = 3,
        // [Obsolete]-адаптер Factorial во вставленном NWaves
        // Привязка math.factorial к канону: имя функции скрипта, а не реализация
        ["src/AI.Script.Std/MathModule.cs"] = 1,
        // Узлы символьного выражения erf и erfc: конструкторы типов, значение считает канон
        ["src/AI.Solvers.Math/Core/Functions/Erf.cs"] = 1,
        ["src/AI.Solvers.Math/Core/Functions/Erfc.cs"] = 1,
        // Γ(k) в алгоритме Ремеза — множитель полинома Лагранжа, с гамма-функцией совпадает только именем
        ["src/AI.DSP/FIR/Remez.cs"] = 1,
    };

    [Fact]
    public void SpecialFunctions_AreDefinedInOneHome() =>
        AssertRatchet("спецфункции — в AI.HighLevelFunctions.SpecialFunctions", SpecialFunctionDefinition(), s_specialFunctions);

    /// <summary>
    /// Приметы самостоятельной реализации: коэффициенты Ланцоша и формулы Абрамовица — Стиган для erf.
    /// </summary>
    [Fact]
    public void SpecialFunctions_HaveNoHandRolledApproximations() =>
        AssertRatchet("приближения гамма-функции и erf вне SpecialFunctions", HandRolledApproximation(), new Dictionary<string, int>(StringComparer.Ordinal));

    // --- физические и геоконстанты ---

    /// <summary>
    /// Числа фундаментальных констант и параметров Земли вне таблиц AI.Units.
    /// </summary>
    private static readonly Dictionary<string, int> s_constantLiterals = new(StringComparer.Ordinal)
    {
        // Таблицы: PhysicalConstants (Values и неопределённости), EarthConstants. Si берёт числа из таблиц
        // (атмосфера, электронвольт, дальтон, 0 °C — прежде записаны второй раз)
        ["src/AI/Units/PhysicalConstants.cs"] = 15,
        ["src/AI/Units/EarthConstants.cs"] = 5,
        // Стандартная атмосфера 1976 года: R* = 8.31432 — число стандарта, а не CODATA;
        // с другим значением давления расходятся с таблицами стандарта
        ["src/AI.Physics/Fluids/StandardAtmosphere.cs"] = 1,
        // Рекомендация МСЭ-R P.1812: радиус Земли 6371 км входит в её формулы
        ["src/AI.Microwave/Propagation/ItuP1812.cs"] = 1,
        // Примеры вызова в справке AI-скрипта: числа пишет человек в своём скрипте
        ["src/AI.Script.Science/PhysModule.cs"] = 1,
        ["src/AI.Script.Science/PhysModule.Matter.cs"] = 2,
        // Подписи формул в текстовых ответах калькуляторов («t½ = 0.693/k»): само вычисление — Math.Log(2)
        ["src/AI.Solvers.Chem/Core/HelpSystem.cs"] = 1,
        ["src/AI.Solvers.Chem/Processors/Medical/PharmacokineticCalculator.cs"] = 2,
        ["src/AI.Solvers.Chem/Processors/Physical/KineticsCalculator.cs"] = 1,
    };

    [Fact]
    public void PhysicalConstants_AreWrittenOnce() =>
        AssertRatchet("числа физических и геоконстант — в AI.Units.PhysicalConstants и EarthConstants", ConstantLiteral(), s_constantLiterals);

    // --- описательная статистика, ГСЧ, расстояния ---

    private const string Definition = @"\b(?:public|private|internal|protected)\s+(?:static\s+)?(?:override\s+)?[\w<>\[\],.? ]*?\b(?:";

    /// <summary>Дисперсия и среднеквадратичное отклонение.</summary>
    private static readonly Dictionary<string, int> s_variance = new(StringComparer.Ordinal)
    {
        // Дом: Statistic.CalcVariance / CalcStd поверх StatUtils.MeanAndVariance (два прохода с поправкой;
        // он возвращает кортеж, и шаблон определения его не считает)
        ["src/AI/Statistics/Statistic.Descriptive.cs"] = 6,
        // Обёртки над каноном под привычными именами типов и расширений массивов
        ["src/AI/DataStructs/Algebraic/Vector.Statistics.cs"] = 2,
        ["src/AI/DataStructs/Algebraic/Vector.Factory.cs"] = 1,
        ["src/AI/DataStructs/Algebraic/Matrix.Methods.cs"] = 4,
        ["src/AI/Extensions/StatisticsExtensions.cs"] = 14,
        // Tensor: две обёртки и две функции «вокруг заданного среднего» — центр подаёт вызывающий
        ["src/AI/DataStructs/Algebraic/Tensor.Methods.cs"] = 4,
        // Взвешенная дисперсия — другая формула (веса), а не копия
        ["src/AI/Statistics/WeightedStatistics.cs"] = 1,
        // Привязки функций скрипта stat.std, stat.var, mat.std и расчёт в exp.compare — вызывают канон
        ["src/AI.Script.Std/StatModule.cs"] = 2,
        ["src/AI.Script.Std/MatModule.cs"] = 1,
        ["src/AI.Script.Std/ExpModule.Compare.cs"] = 1,
        // Канон плюс правило края своей задачи (нижняя граница масштаба), одной строкой
        ["src/AI.Econometrics/StateSpace.cs"] = 1,
        ["src/AI.Economics/Corporate/Comparables.cs"] = 1,
        // Совпадение имени: ts.var — векторная авторегрессия, Var — имя переменной в символьной
        // библиотеке, Variance(time) — дисперсия процесса Орнштейна — Уленбека по формуле,
        // Spread — разброс задержек лучей и разброс частот волновода
        ["src/AI.Script.Std/TsModule.cs"] = 1,
        ["src/AI.Solvers.Math/Libs/SymbolicLib.cs"] = 1,
        ["src/AI.Simulation/Stochastic/OrnsteinUhlenbeckProcess.cs"] = 1,
        ["src/AI.Microwave/Propagation/MultipathChannel.cs"] = 1,
        ["src/AI.Microwave/Models/RectangularWaveguide.cs"] = 1,
    };

    [Fact]
    public void Variance_IsDefinedInOneHome() => AssertRatchet(
        "дисперсия и СКО — Statistic.CalcVariance / StatUtils.MeanAndVariance",
        new Regex(Definition + "Variance|Var|Std|StdDev|StandardDeviation|Dispersion|Disp|SampleStd|SampleVariance|CalcVariance|CalcStd|MeanAndVariance|Welford|Spread)\\s*\\("),
        s_variance);

    /// <summary>Выборочный квантиль и медиана.</summary>
    private static readonly Dictionary<string, int> s_quantile = new(StringComparer.Ordinal)
    {
        // Дом: Quantile.Of, OfSorted, Median; GetQuantile экземпляра и [Obsolete] FastQuantile — обёртки
        ["src/AI/Statistics/Quantile.cs"] = 5,
        // Взвешенный квантиль — другая формула (обращение взвешенной функции распределения)
        ["src/AI/Statistics/WeightedStatistics.cs"] = 1,
        ["src/AI.Microwave/Coverage/CoverageResults.cs"] = 1,
        // Квантиль модели (смеси гауссиан), а не выборки
        ["src/AI/Statistics/MixtureModeling/GaussianMixture.cs"] = 1,
        // Привязки stat.quantile, stat.median, расчёт exp.compare, медиана с правилом пустого входа — вызывают канон
        ["src/AI.Script.Std/StatModule.cs"] = 2,
        ["src/AI.Script.Std/ExpModule.Compare.cs"] = 1,
        ["src/AI.Economics/Marketing/MarketingMixModel.cs"] = 1,
        // Совпадение имени: квантильная регрессия и медианный фильтр изображения (окно 3×3 и скользящее)
        ["src/AI.Script.Std/RegressModule.cs"] = 1,
        ["src/AI.Script.Vision/CvModule.cs"] = 1,
        ["src/AI.ComputerVision/ComputerVision/Filters.cs"] = 1,
        ["src/AI.ImageEditor/Filters/Convolution.cs"] = 1,
    };

    [Fact]
    public void Quantile_IsDefinedInOneHome() => AssertRatchet(
        "квантиль и медиана — AI.Statistics.Quantile",
        new Regex(Definition + "Quantile|Median|Percentile|FastQuantile|GetQuantile|OfSorted|MedianInPlace|Median9)\\s*\\("),
        s_quantile);

    /// <summary>Ковариация, корреляция Пирсона, асимметрия, эксцесс, ранги, сумма квадратов остатков.</summary>
    private static readonly Dictionary<string, int> s_moments = new(StringComparer.Ordinal)
    {
        // Дом: Cov ×3, Pearson, CorrelationCoefficient ×2, Skewness, ExcessKurtosis, [Obsolete] Asymmetry и Excess, AverageRanks
        ["src/AI/Statistics/Statistic.Descriptive.cs"] = 11,
        // Сжатие ковариации к диагонали поверх Matrix.GetCovMatrixFromColumns
        ["src/AI.Economics/Portfolio/MeanVariance.cs"] = 1,
        // Привязка stat.corr
        ["src/AI.Script.Std/StatModule.cs"] = 1,
        // Совпадение имени: корреляционная функция случайного поля и корреляция фаз лучей — формулы моделей
        ["src/AI/Statistics/SpatialRandomField.cs"] = 1,
        ["src/AI.Microwave/Propagation/MultipathChannel.cs"] = 1,
        // Сумма квадратов остатков — одна на эконометрику
        ["src/AI.Econometrics/Diagnostics.cs"] = 1,
    };

    [Fact]
    public void CovarianceCorrelationMomentsRanks_AreDefinedInOneHome() => AssertRatchet(
        "ковариация, Пирсон, асимметрия, эксцесс, ранги, RSS — AI.Statistics.Statistic",
        new Regex(Definition + "Cov|Covariance|Pearson|CorrelationCoefficient|Correlation|Skewness|Kurtosis|ExcessKurtosis|Asymmetry|Excess|Ranks|AverageRanks|RankData|Rss)\\s*\\("),
        s_moments);

    /// <summary>Z-нормировка и min-max.</summary>
    private static readonly Dictionary<string, int> s_scaling = new(StringComparer.Ordinal)
    {
        // Дом: Statistic.ZScores и MinMaxScale
        ["src/AI/Statistics/Statistic.Descriptive.cs"] = 2,
        // Обёртки над каноном: Vector.ZNormalise, Vector.Minimax, Vector.ScaleData, Matrix.Minimax
        ["src/AI/DataStructs/Algebraic/Vector.Statistics.cs"] = 2,
        ["src/AI/DataStructs/Algebraic/Vector.Factory.cs"] = 1,
        ["src/AI/DataStructs/Algebraic/Matrix.Methods.cs"] = 1,
        // Привязки stat.zscore/minmax, mat.zscore/minmax; prep.zscore/minmax запоминают среднее и отклонение из канона
        ["src/AI.Script.Std/StatModule.cs"] = 2,
        ["src/AI.Script.Std/MatModule.cs"] = 2,
        ["src/AI.Script.Std/PrepModule.cs"] = 2,
        // Сохранённые масштабы моделей: отклонение из канона, применяются к новым данным
        ["src/AI.Economics/Statements/BankruptcyPredictor.cs"] = 1,
        ["src/AI.ML/DataHandling/DataSets/VectorDataset.cs"] = 1,
        // Перевод сырого балла в z по заданным норме и отклонению — формула шкалы, не нормировка выборки
        ["src/AI.Psychology/Psychometrics/StandardScores.cs"] = 1,
    };

    [Fact]
    public void Scaling_IsDefinedInOneHome() => AssertRatchet(
        "z-нормировка и min-max — Statistic.ZScores и Statistic.MinMaxScale",
        new Regex(Definition + "ZScore|ZScores|ZNormalise|ZNormalize|Standardize|MinMax|MinMaxScale|Minimax|ScaleData)\\s*\\("),
        s_scaling);

    /// <summary>Формула Бокса — Мюллера: корень из −2·ln.</summary>
    private static readonly Dictionary<string, int> s_gaussian = new(StringComparer.Ordinal)
    {
        // Дом: NextGaussian (полярный метод) и рэлеевская величина рядом
        ["src/AI/Statistics/RandomEngine.cs"] = 2,
        // Хвост приближения Акклама для нормального квантиля — та же запись, другая функция
        ["src/AI/Statistics/StatInference.cs"] = 1,
    };

    [Fact]
    public void GaussianGenerator_IsOne() => AssertRatchet(
        "нормальный генератор — RandomEngine.NextGaussian", new Regex(@"Math\.Sqrt\(-2(?:\.0)? \* Math\.Log\("), s_gaussian);

    /// <summary>Евклидово расстояние и косинусная мера.</summary>
    private static readonly Dictionary<string, int> s_distance = new(StringComparer.Ordinal)
    {
        // Дом: EuclideanDistance ×2, EuclideanDistanceC, SquaredEuclidean ×2, SquareEucl ×2, CosineSimilarity ×2, NegativeCosine, [Obsolete] CosDist
        ["src/AI/Distances/BaseDist.cs"] = 11,
        // [Obsolete]-адаптер DistanceFromAToB
        ["src/AI/HighLevelFunctions/AnalyticGeometryFunctions.cs"] = 1,
        // Канон плюс своё правило несравнимых векторов (поиск по вложениям: близость 0)
        ["src/AI.LLM/Agents/Memory/VectorMemory.cs"] = 1,
        ["src/AI.Script.Llm/Embeddings.cs"] = 1,
        // Тензорная функция потерь с автоградом — другая вычислительная цель
        ["src/AI.NeuralNetworks/V2/Losses/EmbeddingLosses.cs"] = 1,
    };

    [Fact]
    public void Distances_AreDefinedInOneHome() => AssertRatchet(
        "евклидово расстояние и косинус — AI.Distances.BaseDist",
        new Regex(Definition + "EuclideanDistance|EuclideanDistanceC|SquareEucl|SquaredEuclidean|SqDist|SquaredDistance|CosineSimilarity|Cosine|CosDist|NegativeCosine|DistanceFromAToB)\\s*\\("),
        s_distance);

    /// <summary>Гистограмма.</summary>
    private static readonly Dictionary<string, int> s_histogram = new(StringComparer.Ordinal)
    {
        // Дом: Statistic.HistogramCounts (возвращает кортеж, шаблон его не считает); здесь — Histogramm
        // экземпляра, который нормирует его счётчики
        ["src/AI/Statistics/Statistic.Descriptive.cs"] = 1,
        // Тип результата Histogramm (конструкторы)
        ["src/AI/Statistics/Hist.cs"] = 2,
        // Привязки stat.hist и plot.hist — вызывают канон; cv.histogram — гистограмма яркости изображения по 256 уровням
        ["src/AI.Script.Std/StatModule.cs"] = 1,
        ["src/AI.Script.Charts/PlotModule.cs"] = 1,
        ["src/AI.Script.Vision/CvModule.cs"] = 1,
    };

    [Fact]
    public void Histogram_IsDefinedInOneHome() => AssertRatchet(
        "гистограмма — Statistic.HistogramCounts",
        new Regex(Definition + "Histogram|Histogramm|HistogramCounts)\\s*\\("),
        s_histogram);

    // --- метрики качества ---

    /// <summary>R², MAE, MSE, RMSE, MAPE, MASE, accuracy, псевдо-R² Макфаддена.</summary>
    private static readonly Dictionary<string, int> s_metrics = new(StringComparer.Ordinal)
    {
        // Дом: MAE, MAPE, MSE, RMSE, RSquared, PearsonSquared (по две перегрузки), MASE, McFaddenRSquared,
        // усреднение по набору (MAE, MAPE, MSE, RMSE) и [Obsolete] R2 ×2
        ["src/AI.ClassicMath/AlgorithmAnalysis/MetricsForRegression.cs"] = 20,
        ["src/AI.ClassicMath/AlgorithmAnalysis/MetricsForClassification.cs"] = 1,
        // Привязки stat.rmse, stat.mae, stat.r2, stat.accuracy, stat.mse, stat.mape — вызывают канон
        ["src/AI.Script.Std/StatModule.cs"] = 6,
        // Фасад прогнозных метрик: проверка рядов и вызов канона
        ["src/AI.Economics/Forecasting/ForecastResult.cs"] = 3,
        // Строит подогнанную кривую Басса и отдаёт её в канон
        ["src/AI.Economics/Market/BassDiffusion.cs"] = 1,
        // Тензорная функция потерь с автоградом — другая вычислительная цель
        ["src/AI.NeuralNetworks/V2/Losses/RegressionLosses.cs"] = 1,
    };

    [Fact]
    public void Metrics_AreDefinedInOneHome() => AssertRatchet(
        "метрики качества — AI.ClassicMath.AlgorithmAnalysis.MetricsForRegression / MetricsForClassification",
        new Regex(Definition + "R2|RSquared|PearsonSquared|Rmse|RMSE|Mae|MAE|Mse|MSE|Mape|MAPE|Mase|MASE|Accuracy|McFaddenRSquared|McFaddenR2|ComputeRSquared|TotalSquares)\\s*\\("),
        s_metrics);

    /// <summary>
    /// Деление отрезка пополам: середина, присвоенная переменной. Поиск корня и порога — только
    /// <c>AI.HighLevelFunctions.RootFinder</c>; остальные строки списка — не поиск корня.
    /// </summary>
    private static readonly Dictionary<string, int> s_bisection = new(StringComparer.Ordinal)
    {
        ["src/AI/HighLevelFunctions/RootFinder.cs"] = 1,
        // деление отрезка интегрирования
        ["src/AI.Solvers.Math/Core/Numerics/Quadrature.cs"] = 2,
        // минимум по Бренту шаг в шаг как scipy.optimize.fminbound — другое понятие
        ["src/AI/HighLevelFunctions/ScalarMinimizer.cs"] = 2,
        // двоичный поиск по упорядоченному массиву
        ["src/AI.Economics/Cohorts/RetentionFitter.cs"] = 1,
        ["src/AI.Script/Syntax/SourceText.cs"] = 1,
        // середина между двумя проекциями классов, не итерация
        ["src/AI.ML/Classification/LinearModelTools/NonIterative.cs"] = 1,
        ["src/AI.ClassicMath/Calculator/Libs/Algebra/EquationLib.cs"] = 1,
    };

    /// <summary>
    /// Энтропия по формуле p·log p. Было 3 копии вне NWaves (Biology Shannon, Psychology Хик) и два логарифма
    /// правдоподобия модели с константой; канон — <c>Statistic.Entropy</c> (как scipy.stats.entropy).
    /// </summary>
    private static readonly Dictionary<string, int> s_entropy = new(StringComparer.Ordinal)
    {
        ["src/AI/Statistics/Statistic.Entropy.cs"] = 1,
    };

    [Fact]
    public void Entropy_IsDefinedInOneHome() => AssertRatchet(
        "энтропия Шеннона — AI.Statistics.Statistic.Entropy",
        new Regex(@"(\b\w+)\s*\*\s*Math\.Log2?\(\s*\1\s*\)"),
        s_entropy);

    /// <summary>
    /// НОД алгоритмом Евклида (шаг b = a mod b). Было 7 копий в 5 сборках; канон — <c>IntegerMath.Gcd</c>,
    /// для BigInteger — BCL <c>BigInteger.GreatestCommonDivisor</c>. Вставленный NWaves (<c>m = n % (n = m)</c>)
    /// уходит вместе с ним.
    /// </summary>
    private static readonly Dictionary<string, int> s_gcd = new(StringComparer.Ordinal)
    {
        ["src/AI/HighLevelFunctions/IntegerMath.cs"] = 1,
    };

    [Fact]
    public void Gcd_IsDefinedInOneHome() => AssertRatchet(
        "НОД — AI.HighLevelFunctions.IntegerMath.Gcd",
        new Regex(@"\(\s*a\s*,\s*b\s*\)\s*=\s*\(\s*b\s*,\s*a\s*%\s*b\s*\)|\bb\s*=\s*a\s*%\s*b\s*;|\bm\s*=\s*n\s*%\s*\(\s*n\s*=\s*m\s*\)"),
        s_gcd);

    /// <summary>
    /// Логистическая функция по формуле 1 / (1 + e^(−x)). Было около 15 копий (Econometrics, Economics, Psychology,
    /// Fuzzy, AI.ML, ClassifierS2V); канон — <c>StatUtils.Logistic</c>. AI.ImageEditor не ссылается на ядро.
    /// </summary>
    private static readonly Dictionary<string, int> s_logistic = new(StringComparer.Ordinal)
    {
        ["src/AI/Statistics/StatUtils.cs"] = 1,
        // контраст изображения; сборка без ссылки на ядро AI
        ["src/AI.ImageEditor/Filters/PointFilters.cs"] = 1,
    };

    [Fact]
    public void Logistic_IsDefinedInOneHome() => AssertRatchet(
        "логистическая функция — AI.Statistics.StatUtils.Logistic",
        new Regex(@"1(?:\.0)?\s*/\s*\(\s*1(?:\.0)?\s*\+\s*Math\.Exp\("),
        s_logistic);

    /// <summary>
    /// Softmax и log-sum-exp по формуле exp(x − max). Было около 10 копий (MultinomialLogit, ChoiceRules, ItemResponse,
    /// ActivationFunctions, ClassifierS2V без вычитания максимума, ClassifierWithLLM без вычитания, Script.Nn,
    /// смеси распределений ядра); канон — <c>StatUtils.Softmax</c> и <c>LogSumExp</c>.
    /// </summary>
    private static readonly Dictionary<string, int> s_softmax = new(StringComparer.Ordinal)
    {
        // LogSumExp и Softmax
        ["src/AI/Statistics/StatUtils.cs"] = 2,
    };

    [Fact]
    public void Softmax_IsDefinedInOneHome() => AssertRatchet(
        "softmax и log-sum-exp — AI.Statistics.StatUtils.Softmax / LogSumExp",
        new Regex(@"Math\.Exp\([^()]*-\s*max\w*\s*\)"),
        s_softmax);

    /// <summary>
    /// Приведение угла остатком от деления на 360. Было 12 копий в AI.Earth, AI.Microwave, AI.Charts с разными
    /// границами; канон — <c>CircularStatistics.WrapDegrees</c> [0; 360) и <c>WrapDegrees180</c> (−180; 180].
    /// Остаток — целые индексы таблицы диаграммы и сумма положительных углов.
    /// </summary>
    private static readonly Dictionary<string, int> s_angleWrap = new(StringComparer.Ordinal)
    {
        // азимут сектора: сумма положительных слагаемых
        ["src/AI.Microwave/Coverage/CoverageScene.cs"] = 1,
        // целые индексы таблицы диаграммы направленности с шагом 1°
        ["src/AI.Microwave/Safety/AntennaPattern.cs"] = 4,
    };

    [Fact]
    public void AngleWrap_IsDefinedInOneHome() => AssertRatchet(
        "приведение угла — AI.Statistics.CircularStatistics.WrapDegrees / WrapDegrees180",
        new Regex(@"%\s*360(?:\.0)?\b"),
        s_angleWrap);

    /// <summary>
    /// Градусы ↔ радианы по формуле π/180 и 180/π. Было около 80 записей в строке в 12 сборках и три
    /// <c>const Degree</c> в AI.Earth; осталась одна — <c>AI.Units.Angles</c>.
    /// </summary>
    private static readonly Dictionary<string, int> s_degreeFactor = new(StringComparer.Ordinal)
    {
        ["src/AI/Units/Angles.cs"] = 2,
    };

    [Fact]
    public void DegreeRadianFactor_IsWrittenOnce() => AssertRatchet(
        "перевод градусов и радиан — AI.Units.Angles",
        new Regex(@"Math\.PI\s*/\s*180|180(?:\.0)?\s*/\s*Math\.PI"),
        s_degreeFactor);

    /// <summary>
    /// Децибелы по формуле: 10·lg, 20·lg и обратные 10^(x/10), 10^(x/20). Было около 70 записей в строке
    /// (Microwave, DSP, Physics, ядро, скрипт) и два помощника в AI.Microwave; осталась одна — <c>AI.Units.Decibels</c>.
    /// Остаток — вставленный код NWaves, уходит вместе с ним.
    /// </summary>
    private static readonly Dictionary<string, int> s_decibels = new(StringComparer.Ordinal)
    {
        ["src/AI/Units/Decibels.cs"] = 4,
        ["src/AI.DSP/FIR/Remez.cs"] = 2,
    };

    [Fact]
    public void Decibels_AreWrittenOnce() => AssertRatchet(
        "децибелы — AI.Units.Decibels",
        new Regex(@"(?<![\w.])(?:10|20)(?:\.0)?\s*\*\s*Math\.Log10|Math\.Pow\(\s*10(?:\.0)?\s*,[^;]{0,40}/\s*(?:10|20)(?:\.0)?\s*\)"),
        s_decibels);

    /// <summary>
    /// Оконные функции по формуле: коэффициенты Блэкмана (0,42 / 0,5), Хэмминга (0,53836 или 0,54 / 0,46),
    /// Ханна (0,5·(1 ∓ cos)), плоской вершины, Бартлетта — Ханна (0,62 / 0,48), окно Кайзера (I₀(β·√…)).
    /// Было 9 реализаций (AI.DSP WindowForFFT, NWaves Window, встроенный Блэкман Solvers.Math, окно в
    /// KaiserFir), стала одна — <c>AI.SignalProcessing.WindowFunctions</c>. Окно Ханна внутри
    /// устаревшего ресемплера NWaves ушло вместе с ним (этап 7).
    /// </summary>
    private static readonly Dictionary<string, int> s_windows = new(StringComparer.Ordinal)
    {
        ["src/AI/SignalProcessing/WindowFunctions.cs"] = 7,
    };

    [Fact]
    public void Windows_AreDefinedInOneHome() => AssertRatchet(
        "оконные функции — AI.SignalProcessing.WindowFunctions (как scipy.signal.windows)",
        new Regex(@"0\.42\s*[-,]\s*\(?\s*0\.50?|0\.5383\d*|0\.54\s*-\s*\(?\s*0\.46|0\.5\s*\*\s*\(\s*1(?:\.0)?\s*[-+]\s*\(?[\w.]*Cos\(|0\.5\s*-\s*\(?0\.5\s*\*\s*[\w.]*Cos\(|0\.2155789|0\.216\s*-|I0\(\s*\w+\s*\*\s*(?:System\.)?Math\.Sqrt|0\.62\s*-\s*\(?0\.48"),
        s_windows);

    /// <summary>
    /// Поворотные множители ДПФ по формуле: exp(−2πi·…) через <c>ImaginaryOne·π</c>, <c>SinCos(−2π…)</c> или сумма
    /// <c>x·(cos θ, sin θ)</c>. Было: AI.DSP FFT (radix-2 с дополнением до 2^k), ДПФ O(N²) в Solvers.Math, NWaves
    /// Fft/Fft64/RealFft (уходят в этапе 7); стала одна реализация — <c>AI.SignalProcessing.FftPlan</c>.
    /// AnalogPrototype — полюсы аналогового прототипа на окружности, не ДПФ.
    /// </summary>
    private static readonly Dictionary<string, int> s_fourier = new(StringComparer.Ordinal)
    {
        ["src/AI/SignalProcessing/FftPlan.cs"] = 4,
        ["src/AI/SignalProcessing/Dct.cs"] = 1,   // поворот e^{−iπk/(2N)} ДКП через ДПФ (Махул), не второе ДПФ
        ["src/AI.DSP/IIR/AnalogPrototype.cs"] = 2,
    };

    [Fact]
    public void FourierTwiddles_AreDefinedInOneHome() => AssertRatchet(
        "ДПФ — AI.SignalProcessing.Fourier (как numpy.fft)",
        new Regex(@"ImaginaryOne\s*\*\s*(?:System\.)?Math\.PI|SinCos\(\s*-\s*(?:2\s*\*\s*)?(?:System\.)?Math\.PI|new\s+(?:System\.Numerics\.)?Complex\(\s*(?:System\.)?Math\.Cos\(\s*\w+\s*\)\s*,\s*-?\s*(?:System\.)?Math\.Sin\(\s*\w+\s*\)\s*\)"),
        s_fourier);

    /// <summary>
    /// Свёртка и корреляция по формуле: накопление произведения, где у одного множителя индекс со смещением
    /// (<c>y[i] += x[i + j]·h[j]</c>, <c>sum += k[a]·img[row + x]</c>). Считается в сборках сигналов и изображений
    /// (ядро, AI.DSP без NWaves, AI.ComputerVision, AI.ImageEditor, AI.Script.*). Было: AI Convolution/Correlation
    /// (со сдвигом на отсчёт), FastConv (5 методов, секционная с неверным перекрытием); стала одна —
    /// <c>AI.SignalProcessing.Convolver</c>. Свёртки CV (SpatialFilter, Convolve3x3, Conv16Gray) — тоже на нём. Остаток: градиент свёрточного слоя
    /// в Matrix — нейросети (вне задачи). NDTensor удалён (волна 6, Н3).
    /// </summary>
    private static readonly Dictionary<string, int> s_convolution = new(StringComparer.Ordinal)
    {
        ["src/AI/DataStructs/Algebraic/Matrix.Methods.cs"] = 1,
    };

    private const string Indexed = @"[\w.]+\[[^\]\[;]*\]";
    private const string Offset = @"[\w.]+\[[^\]\[;]*\w\s*[+-]\s*\w[^\]\[;]*\]";
    private const string Target = @"[\w.]+(?:\[[^\]\[;]*\])?";

    [Fact]
    public void Convolution_IsComputedInOneHome() => AssertRatchet(
        "свёртка и корреляция — AI.SignalProcessing.Convolver (как scipy.signal / scipy.ndimage)",
        new Regex($@"{Target}\s*\+=\s*\(?{Offset}\s*\*\s*{Indexed}|{Target}\s*\+=\s*\(?{Indexed}\s*\*\s*{Offset}"),
        s_convolution,
        path => !path.Contains("/NWaves/", StringComparison.Ordinal)
            && (path.StartsWith("src/AI/", StringComparison.Ordinal) || path.StartsWith("src/AI.DSP/", StringComparison.Ordinal)
                || path.StartsWith("src/AI.ComputerVision/", StringComparison.Ordinal) || path.StartsWith("src/AI.ImageEditor/", StringComparison.Ordinal)
                || path.StartsWith("src/AI.Script.", StringComparison.Ordinal)));

    /// <summary>
    /// Ядро ДКП по формуле: cos(π·k·(2n + 1)/(2N)) — множитель (2n + 1) в аргументе косинуса.
    /// Было 3 реализации (AI.DSP DCT — матрица, NWaves Dct2/FastDct2 через DCT2NWaveWrapper), стала одна —
    /// <c>AI.SignalProcessing.Dct</c> (через ДПФ, формулы в тексте нет). NWaves Dct2/3/4 удалены вместе с
    /// перенесённым NWaves (этап 7).
    /// </summary>
    private static readonly Dictionary<string, int> s_dct = new(StringComparer.Ordinal)
    {
    };

    [Fact]
    public void DctKernel_IsWrittenOnce() => AssertRatchet(
        "ДКП — AI.SignalProcessing.Dct (как scipy.fft.dct)",
        new Regex(@"Math\.Cos\([^;]*\(\s*\(?\s*(?:2(?:\.0)?\s*\*\s*\w+|\w+\s*<<\s*1)\s*\)?\s*\+\s*1(?:\.0)?\s*\)"),
        s_dct);

    /// <summary>
    /// Изменение размера изображения: вызов Skia <c>.Resize(new SKImageInfo…)</c> — уменьшение без сглаживания (муар) и
    /// проход через байт. Было 12 вызовов в CV и скрипте; стал один путь — <c>AI.ComputerVision.ImageResize</c> на
    /// полифазном ресемплере AI.DSP.Multirate. Остаток — значок 20×20 в AI.Charts (графики вне задачи).
    /// </summary>
    private static readonly Dictionary<string, int> s_skiaResize = new(StringComparer.Ordinal)
    {
        ["src/AI.Charts/Charts/Data/DataMethods.cs"] = 1,
    };

    [Fact]
    public void ImageResize_GoesThroughPolyphaseResampler() => AssertRatchet(
        "изменение размера изображения — AI.ComputerVision.ImageResize (полифазный ресемплер)",
        new Regex(@"\.Resize\(\s*new\s+SKImageInfo"),
        s_skiaResize);

    /// <summary>
    /// Анализ доживания и мощность по формуле: слагаемое Гринвуда d/(n·(n − d)), дисперсия лог-ранга n·n·(n − 1),
    /// дисперсия разницы долей p₁q₁ + p₂q₂. Было: Каплан — Мейер, лог-ранг и размер выборки внутри AI.Economics
    /// (Survival/KaplanMeier, Experiments/ExperimentDesign); стали <c>AI.Statistics.SurvivalAnalysis</c> и
    /// <c>PowerAnalysis</c> в ядре (Д5), Economics оставил наблюдения клиентов и толкования.
    /// </summary>
    private static readonly Dictionary<string, int> s_survival = new(StringComparer.Ordinal)
    {
        ["src/AI/Statistics/SurvivalAnalysis.cs"] = 4,
    };

    [Fact]
    public void SurvivalAndPower_AreComputedInOneHome() => AssertRatchet(
        "Каплан — Мейер, лог-ранг, размер выборки — AI.Statistics.SurvivalAnalysis / PowerAnalysis",
        new Regex(@"\w+\s*/\s*\(\s*\w+\s*\*\s*\(double\)\s*\(\s*\w+\s*-\s*\w+\s*\)\s*\)|\(double\)\s*\w+\s*\*\s*\w+\s*\*\s*\(\s*\w+\s*-\s*1\s*\)|\(\s*\w+\s*\*\s*\(\s*1(?:\.0)?\s*-\s*\w+\s*\)\s*\)\s*\+\s*\(\s*\w+\s*\*\s*\(\s*1(?:\.0)?\s*-\s*\w+\s*\)\s*\)"),
        s_survival);

    /// <summary>
    /// Регрессия Кокса и STL по формуле: член частичного правдоподобия d·ln Σ exp(η), шаг Бреслоу d/Σ exp(η), трикуб
    /// локальной регрессии (1 − u³)³. Было: внутри AI.Economics (Survival/CoxProportionalHazards,
    /// Forecasting/StlDecomposition); стали <c>AI.Econometrics.CoxRegression</c> и <c>AI.Econometrics.Stl</c> (Д5),
    /// Economics оставил записи клиентов, таблицу коэффициентов и толкования.
    /// </summary>
    private static readonly Dictionary<string, int> s_coxStl = new(StringComparer.Ordinal)
    {
        ["src/AI.Econometrics/CoxRegression.cs"] = 2,
        ["src/AI.Econometrics/Stl.cs"] = 1,
    };

    [Fact]
    public void CoxAndStl_AreComputedInOneHome() => AssertRatchet(
        "регрессия Кокса и STL — AI.Econometrics.CoxRegression / Stl",
        new Regex(@"Math\.Pow\(\s*1(?:\.0)?\s*-\s*\(?\s*\w+\s*\*\s*\w+\s*\*\s*\w+\s*\)?\s*,\s*3\s*\)|\+=\s*\w*[dD]eaths?\s*/\s*\w*[rR]isk\w*|ll\s*-=\s*d\s*\*\s*Math\.Log"),
        s_coxStl);

    /// <summary>
    /// Модели прогноза по формуле: AIC в шкале суммы квадратов n·ln(RSS/n), дисперсия прогноза ARIMA Σψ², затухающий
    /// тренд Σφʰ. Было: внутри AI.Economics (Forecasting/Arima, ExponentialSmoothing); стали
    /// <c>AI.Econometrics.ArimaModel</c> и <c>ExponentialSmoothingModel</c> (Д5), Economics собирает из их результата
    /// <c>ForecastResult</c> с толкованием.
    /// </summary>
    private static readonly Dictionary<string, int> s_forecastModels = new(StringComparer.Ordinal)
    {
        ["src/AI.Econometrics/ArimaModel.cs"] = 2,
        ["src/AI.Econometrics/ExponentialSmoothingModel.cs"] = 2,
    };

    [Fact]
    public void ArimaAndEts_AreComputedInOneHome() => AssertRatchet(
        "ARIMA и экспоненциальное сглаживание — AI.Econometrics.ArimaModel / ExponentialSmoothingModel",
        new Regex(@"\w+\s*\*\s*Math\.Log\(\s*\w*[rR]ss\w*\s*/\s*\w+\s*\)|damping\s*\+=\s*Math\.Pow\(\s*\w+\s*,\s*h\s*\)|cumulative\s*\+=\s*psi\[h\]\s*\*\s*psi\[h\]"),
        s_forecastModels);

    /// <summary>
    /// Минимум функции одной переменной: золотое сечение по формуле — (3 − √5)/2, (√5 − 1)/2 или 0,618…
    /// Было 3 копии (AI.DSP Brent internal, AI.Biology TreeLikelihood, AI.Physics DecayChain), стала одна —
    /// <c>AI.HighLevelFunctions.ScalarMinimizer</c>.
    /// </summary>
    private static readonly Dictionary<string, int> s_goldenSection = new(StringComparer.Ordinal)
    {
        ["src/AI/HighLevelFunctions/ScalarMinimizer.cs"] = 1,
    };

    [Fact]
    public void ScalarMinimum_IsDefinedInOneHome() => AssertRatchet(
        "минимум функции одной переменной — AI.HighLevelFunctions.ScalarMinimizer (Брент, как scipy fminbound)",
        new Regex(@"0\.618033988|0\.381966|3(?:\.0)?\s*-\s*Math\.Sqrt\(\s*5|Math\.Sqrt\(\s*5(?:\.0)?\s*\)\s*-\s*1"),
        s_goldenSection);

    [Fact]
    public void RootSearch_IsDefinedInOneHome() => AssertRatchet(
        "деление пополам для корня или порога — AI.HighLevelFunctions.RootFinder (Brent, Boundary)",
        new Regex(@"(?:mid|middle|center|centre|m)\s*=\s*(?:0\.5\s*\*\s*\(\s*\w+\s*\+\s*\w+\s*\)|\(\s*\w+\s*\+\s*\w+\s*\)\s*(?:/\s*2(?:\.0)?|\*\s*0\.5)|\w+\s*\+\s*\(?\s*\(\s*\w+\s*-\s*\w+\s*\)\s*(?:/\s*2(?:\.0)?|\*\s*0\.5)\s*\)?)\s*;"),
        s_bisection);

    /// <summary>Шаг Рунге — Кутты 4-го порядка: четвёртый коэффициент встречается только в формуле шага.</summary>
    private static readonly Dictionary<string, int> s_rungeKutta = new(StringComparer.Ordinal)
    {
        // скалярный и векторный шаг
        ["src/AI.ClassicMath/MathUtils/ODE/RungeKutta.cs"] = 2,
        // метод Дормана — Принса: другой метод, свои коэффициенты
        ["src/AI.ClassicMath/MathUtils/ODE/DormandPrince.cs"] = 1,
        // переменная с тем же именем в расчёте банка фильтров
    };

    [Fact]
    public void RungeKuttaStep_IsWrittenOnce() => AssertRatchet(
        "шаг РК4 — AI.MathUtils.ODE.RungeKutta.Step", new Regex(@"\bk4\s*="), s_rungeKutta);

    /// <summary>Разложение Холецкого узнаётся по внутреннему произведению строк множителя.</summary>
    private static readonly Dictionary<string, int> s_cholesky = new(StringComparer.Ordinal)
    {
        ["src/AI/HighLevelFunctions/CholeskyDecomposition.cs"] = 1,
        // проверка L·Lᵀ против исходной матрицы, не разложение
        ["src/AI.Microwave/Propagation/Tr38901Scenario.cs"] = 1,
        // сборка матрицы из собственных векторов
        ["src/AI.ClassicMath/MatrixUtils/Eigen.cs"] = 1,
    };

    [Fact]
    public void Cholesky_IsDefinedInOneHome() => AssertRatchet(
        "разложение Холецкого — AI.HighLevelFunctions.CholeskyDecomposition",
        new Regex(@"(\w+)\[i, k\]\s*\*\s*\1\[j, k\]"), s_cholesky);

    /// <summary>Центральная разность, записанная руками: деление на удвоенный шаг.</summary>
    private static readonly Dictionary<string, int> s_finiteDifference = new(StringComparer.Ordinal)
    {
        // производные поля по узлам сетки — разностная схема, а не производная функции
        ["src/AI.Solvers.Pde/FiniteDifference/LidDrivenCavity.cs"] = 6,
        // проверка автоградиента нейросетей — вне этого шага
        ["src/AI.NeuralNetworks/V2/Autograd/GradCheck.cs"] = 1,
    };

    [Fact]
    public void FiniteDifferences_AreDefinedInOneHome() => AssertRatchet(
        "численная производная — AI.HighLevelFunctions.NumericalDifferentiation",
        new Regex(@"/\s*\(\s*2(?:\.0)?\s*\*\s*(?:h|step|delta|eps|epsilon|dx|width)\s*\)"), s_finiteDifference);

    /// <summary>Численный якобиан и гессиан: определения с такими именами.</summary>
    private static readonly Dictionary<string, int> s_jacobian = new(StringComparer.Ordinal)
    {
        ["src/AI/HighLevelFunctions/NumericalDifferentiation.cs"] = 2,
        // ранг якобиана в результате, не дифференцирование
        ["src/AI.ClassicMath/MathUtils/Nonlinear/LeastSquaresResult.cs"] = 1,
        // сборка якобиана эскиза из блоков ограничений; численный блок зовёт канон
        ["src/AI.Geometry/Constraints/GeometricSketch.Solve.cs"] = 3,
        // ковариация из гессиана: гессиан считает канон
        ["src/AI.Econometrics/LimitedDependent.cs"] = 1,
        // [Obsolete]-адаптер NumericalDerivative
        ["src/AI.Solvers.Math/Core/Solvers/NumericalEquationSolver.cs"] = 1,
        // численные значения символьных выражений (EvaluateNumerical…), не производные
        ["src/AI.Solvers.Math/Core/ExpressionEvaluator.cs"] = 7,
    };

    [Fact]
    public void JacobianAndHessian_AreDefinedInOneHome() => AssertRatchet(
        "численный якобиан и гессиан — AI.HighLevelFunctions.NumericalDifferentiation",
        new Regex(Definition + @"Numerical\w*|\w*Jacobian\w*|\w*Hessian\w*)\s*\("), s_jacobian);

    /// <summary>Левенберг — Марквардт, прогонка и матричная экспонента: по одному дому.</summary>
    private static readonly Dictionary<string, int> s_solvers = new(StringComparer.Ordinal)
    {
        // класс и шаг с демпфированием
        ["src/AI.ClassicMath/MathUtils/Nonlinear/LevenbergMarquardt.cs"] = 2,
        ["src/AI.ClassicMath/MatrixUtils/Tridiagonal.cs"] = 1,
        // [Obsolete]-адаптер SolveTridiagonal
        ["src/AI.Solvers.Pde/Numerics/IterativeSolvers.cs"] = 1,
        ["src/AI.ClassicMath/MatrixUtils/MatrixExponential.cs"] = 1,
    };

    [Fact]
    public void LevenbergMarquardtTridiagonalMatrixExponential_AreDefinedInOneHome() => AssertRatchet(
        "Левенберг — Марквардт, прогонка, матричная экспонента — AI.ClassicMath",
        new Regex(Definition + @"TrySolveStep|DampedStep|LevenbergMarquardt\w*|\w*Tridiagonal\w*|\w*Thomas\w*|MatrixExp\w*|Expm\w*)\s*\("
            + @"|class (?:LevenbergMarquardt|Tridiagonal|MatrixExponential)\b"),
        s_solvers);

    /// <summary>
    /// Исключение Гаусса, записанное руками: из строки вычитается кратное другой строки
    /// (<c>a[i, j] -= f * a[k, j]</c>). Разложение общего вида одно — LuDecomposition (на срезах Span).
    /// </summary>
    private static readonly Dictionary<string, int> s_elimination = new(StringComparer.Ordinal)
    {
        // приведение к форме Хессенберга внутри QR-алгоритма собственных чисел — часть алгоритма, не СЛАУ
        ["src/AI.ClassicMath/MatrixUtils/Eigen.General.cs"] = 1,
        // шаг симплекс-метода по таблице — операция ЛП, не СЛАУ
        ["src/AI.Solvers.Optimization/Simplex.cs"] = 2,
    };

    [Fact]
    public void DenseElimination_IsWrittenOnce() => AssertRatchet(
        "исключение Гаусса и LU — AI.HighLevelFunctions.LuDecomposition",
        new Regex(@"\w+\[(\w+), (\w+)\]\s*-=\s*[\w.]+\s*\*\s*\w+\[(\w+), \2\]|\w+\[(\w+)\]\[(\w+)\]\s*-=\s*[\w.]+\s*\*\s*\w+\[(\w+)\]\[\5\]"),
        s_elimination);

    /// <summary>
    /// Линейная алгебра на двумерных массивах в эконометрике и экономике: после перевода на Matrix её нет.
    /// </summary>
    [Fact]
    public void EconometricArrayAlgebra_IsGone() => AssertRatchet(
        "линейная алгебра эконометрики — Matrix, CholeskyDecomposition, LuDecomposition",
        new Regex(@"\bLinearAlgebra\.\w+\s*\(|\bEconMath\.(?:Inverse|SolveLinear)\s*\(|class LinearAlgebra\b"),
        new Dictionary<string, int>(StringComparer.Ordinal));

    /// <summary>
    /// Нормальные уравнения МНК, собранные руками (<c>X.Gram(…)</c> с последующим решением). МНК один —
    /// AI.Statistics.OrdinaryLeastSquares (QR и SVD, без нормальных уравнений); остальные строки — не регрессии.
    /// </summary>
    private static readonly Dictionary<string, int> s_normalEquations = new(StringComparer.Ordinal)
    {
        // информационная матрица шага Ньютона логита
        ["src/AI/Statistics/BinaryLogit.cs"] = 1,
        // матрицы моментов S₀₀, S₁₁ процедуры Йохансена
        ["src/AI.Econometrics/Cointegration.cs"] = 2,
        // ZᵀZ, весовая матрица ОММ и «начинка» робастной ковариации 2МНК
        ["src/AI.Econometrics/InstrumentalVariables.cs"] = 3,
        // проекция согласования прогнозов SᵀW⁻¹S (обобщённый МНК по иерархии)
        ["src/AI.Economics/Forecasting/HierarchicalReconciliation.cs"] = 1,
        // точность взглядов PᵀΩ⁻¹P в формуле Блэка — Литтермана
        ["src/AI.Economics/Portfolio/BlackLitterman.cs"] = 1,
    };

    [Fact]
    public void LeastSquares_IsSolvedInOneHome() => AssertRatchet(
        "МНК — AI.Statistics.OrdinaryLeastSquares", new Regex(@"\.Gram\("), s_normalEquations);

    /// <summary>
    /// Квантиль 1.96 литералом: интервалы и p считает CoefficientEstimate.Table / NormalQuantile. Остатки — вне эконометрики.
    /// </summary>
    private static readonly Dictionary<string, int> s_literal196 = new(StringComparer.Ordinal)
    {
        // факторные модели экономики, Бенфорд, привязка exp.* — следующий заход (вне таблиц эконометрики)
        ["src/AI.Economics/Portfolio/FactorModels.cs"] = 2,
        ["src/AI.Economics/Statements/BenfordAnalysis.cs"] = 1,
        ["src/AI.Script.Std/ExpModule.Until.cs"] = 1,
        // число таблицы: электроотрицательность в химической базе
        ["src/AI.Solvers.Chem/Database/ChemDatabase.cs"] = 1,
    };

    [Fact]
    public void NormalQuantileLiteral_IsGoneFromCoefficientTables() => AssertRatchet(
        "1.96 — StatInference.NormalQuantile / CoefficientEstimate.Table",
        new Regex(@"(?<![\d.])1\.96(?![\d])|1\.95996"), s_literal196);

    /// <summary>
    /// Решение линейного ОММ β = (XᵀZ·S⁻¹·ZᵀX)⁻¹·XᵀZ·S⁻¹·Zᵀy: было записано в 2МНК, двухшаговом ОММ и Ареллано — Бонде.
    /// Один дом — AI.Econometrics.LinearGmm.
    /// </summary>
    private static readonly Dictionary<string, int> s_linearGmm = new(StringComparer.Ordinal)
    {
        ["src/AI.Econometrics/LinearGmm.cs"] = 1,
    };

    [Fact]
    public void LinearGmm_IsSolvedInOneHome() => AssertRatchet(
        "линейный ОММ — AI.Econometrics.LinearGmm", new Regex(@"\.Transpose\(\)\s*\*\s*\w*(weight|ztz)\w*Inverse"), s_linearGmm);

    /// <summary>Информационные критерии формулой в строке: −2ℓ + 2k. Один дом — StatInference.InformationCriteria.</summary>
    private static readonly Dictionary<string, int> s_informationCriteria = new(StringComparer.Ordinal)
    {
        ["src/AI/Statistics/StatInference.RegressionTests.cs"] = 1,
        // поля результатов канона МНК и логита (ранг и число параметров известны только им)
        ["src/AI/Statistics/OrdinaryLeastSquares.cs"] = 1,
        ["src/AI/Statistics/BinaryLogit.cs"] = 1,
    };

    [Fact]
    public void InformationCriteria_AreDefinedInOneHome() => AssertRatchet(
        "AIC/BIC — StatInference.InformationCriteria",
        new Regex(@"-2\s*\*\s*\w*[lL]og[lL]ikelihood\w*\)?\s*\+\s*\(?\s*2\s*\*"), s_informationCriteria);

    // --- встроенные подсчёты дисперсии и ковариации (№ 140) ---

    /// <summary>
    /// Места, где сумма квадратов или произведений отклонений от среднего пишется формулой внутри расчёта.
    /// </summary>
    /// <remarks>
    /// Храповик по формуле, а не по имени метода: <c>(x − m)·(x − m)</c> и <c>(x − m)·(y − my)</c>,
    /// <c>Math.Pow(x − m, 2)</c>, отклонение в переменной и её квадрат, шаг Уэлфорда <c>+= δ·(x − m)</c>,
    /// наивная формула <c>Σx² − (Σx)²/n</c>. Такие три строки внутри метода храповик по определениям не видел:
    /// так жили 31 копия дисперсии в финансах, химии и эконометрике и наивный накопитель имитационной модели.
    /// </remarks>
    private static readonly Dictionary<string, int> s_inlineVariance = new(StringComparer.Ordinal)
    {
        // Дома: два прохода с поправкой (MeanAndVariance), потоковый Уэлфорд со сдвигом, ковариация и Пирсон
        ["src/AI/Statistics/StatUtils.cs"] = 2,
        ["src/AI/Statistics/RunningMoments.cs"] = 1,
        ["src/AI/Statistics/Statistic.Descriptive.cs"] = 1,
        // Взвешенные формулы: взвешенная дисперсия, взвешенная полная сумма в каноне МНК, взвешенная прямая градуировки
        ["src/AI/Statistics/WeightedStatistics.cs"] = 1,
        ["src/AI/Statistics/OrdinaryLeastSquares.cs"] = 1,
        ["src/AI.Solvers.Chem/Metrology/LinearFit.cs"] = 1,
        // Оценки максимального правдоподобия распределений (делитель n, многомерная ковариация) — другое определение
        ["src/AI/Statistics/Distributions/SimpleDist1D.cs"] = 3,
        ["src/AI/Statistics/Distributions/TruncatedGaussianDist1D.cs"] = 1,
        // Отклонение от заданного центра: Tensor.Dispersion(mean), разброс коэффициентов вокруг μ иерархии
        // и логарифм нормальной плотности в иерархическом байесе
        ["src/AI/DataStructs/Algebraic/Tensor.Methods.cs"] = 1,
        ["src/AI.Economics/Pricing/HierarchicalBayesConjoint.cs"] = 2,
        // Автокорреляция — канон ядра (Д6): числитель с лагом в Autocorrelation и AutocorrelationAt. Было 10 мест
        // в ARIMA, ETS, Theta, StateSpace, TrajectoryAnalysis
        ["src/AI/Statistics/Statistic.TimeSeries.cs"] = 2,
        // Формулы плотности и принадлежности Гаусса: (x − m)² — показатель экспоненты, а не выборка
        ["src/AI.ML/HighLevelFunctions/DistributionFunctions.cs"] = 2,
        ["src/AI.Script.Std/FuzzyModule.cs"] = 1,
        // Нормировочные слои нейросети (прямой и обратный проход на тензорах, ядро GPU) — вне области
        ["src/AI.NeuralNetworks/V2/Nn/BatchNorm.cs"] = 1,
        ["src/AI.NeuralNetworks/V2/Nn/GroupNorm.cs"] = 1,
        ["src/AI.NeuralNetworks/V2/Nn/LayerNorm.cs"] = 1,
        ["src/AI.NeuralNetworks.Gpu/V2/V2Kernels.MatMulReduction.cs"] = 1,
        // Член формулы неопределённости градуировки (отклик пробы от среднего отклика) и межгрупповая сумма
        // дисперсионного анализа (средние серий от общего, с весом размера серии)
        ["src/AI.Solvers.Chem/Metrology/AnalyticalCalibration.cs"] = 1,
        ["src/AI.Solvers.Chem/Metrology/MethodValidation.cs"] = 1,
        // Совпадение шаблона: разность центров двух окружностей; правая часть метода Касы u² + v² — квадрат расстояния
        // точки от центра тяжести, а не сумма для дисперсии
        ["src/AI.Geometry/Intersections/CircleCircleIntersection.cs"] = 1,
        ["src/AI.Geometry/Fitting/CircleFit.cs"] = 1,
    };

    private const string Operand = @"[\w.]+(?:\[[^\]\n]*\])*";
    private const string Centre = @"[\w.]*(?:[mM]ean|[aA]vg|[aA]verage|\bmu\w*|\bm\b|\bmx\b|\bmy\b|\bxm\b|\bym\b|[xy]bar|[cC]ent(?:er|re)\w*)[\w.]*(?:\[[^\]\n]*\])*";

    [Fact]
    public void InlineVariance_IsComputedByCanon() => AssertRatchet(
        "сумма квадратов отклонений внутри расчёта — Statistic.CalcVariance / Cov / SumOfSquaredDeviations, поток — RunningMoments",
        new Regex(
            $@"\(\s*{Operand}\s*-\s*{Centre}\s*\)\s*\*\s*\(\s*{Operand}\s*-\s*{Centre}\s*\)"
            + $@"|Math\.Pow\(\s*{Operand}\s*-\s*{Centre}\s*,\s*2(?:\.0)?\s*\)"
            + $@"|\b(?<d>\w+)\s*=\s*{Operand}\s*-\s*{Centre}\s*;[^{{}}]*?(?:\b\k<d>\s*\*\s*\k<d>\b|Math\.Pow\(\s*\k<d>\s*,\s*2)"
            + $@"|\+=\s*\w+\s*\*\s*\(\s*{Operand}\s*-\s*{Centre}\s*\)"
            + @"|\w*(?:[sS]quares?|Sq|Sq2|Sum2|sum2)\w*\s*-\s*\(?\s*(?<s>\w+)\s*\*\s*\k<s>\s*/"
            + @"|\w*(?:[sS]quares?|Sq|Sq2|Sum2|sum2)\w*\s*/\s*\w+\s*-\s*(?<t>\w+)\s*\*\s*\k<t>\b"),
        s_inlineVariance);

    /// <summary>
    /// Билинейная интерполяция (реестр № 187): было 3 копии формулы весов (рельеф ×2, каверна), стало
    /// GridInterpolation.Weights / Bilinear в ядре.
    /// </summary>
    [Fact]
    public void Bilinear_HasOneHome() => AssertRatchet(
        "реестр № 187: билинейная интерполяция — AI.HighLevelFunctions.GridInterpolation (Cell, Weights, Bilinear)",
        new Regex(@"\(\s*1\s*-\s*(?<a>[a-z])\s*\)\s*\*\s*\(+\s*1\s*-\s*(?!\k<a>\b)[a-z]\s*\)"),
        new Dictionary<string, int>(StringComparer.Ordinal) { ["src/AI/HighLevelFunctions/GridInterpolation.cs"] = 1 });

    /// <summary>
    /// Разложение Холецкого комплексной матрицы (реестр № 187): своё в Tr38901Channel удалено, ln det эрмитовой
    /// матрицы — CholeskyDecomposition.LogDeterminantHermitian через вещественное вложение.
    /// </summary>
    [Fact]
    public void ComplexCholesky_HasNoCopies() => AssertRatchet(
        "реестр № 187: ln det эрмитовой матрицы — CholeskyDecomposition.LogDeterminantHermitian",
        new Regex(@"-=\s*\w+\[\s*\w+\s*,\s*\w+\s*\]\s*\*\s*Complex\.Conjugate\(\s*\w+\[\s*\w+\s*,\s*\w+\s*\]\s*\)"),
        new Dictionary<string, int>(StringComparer.Ordinal));

    // --- механика храповика ---

    /// <summary>
    /// Равноволновый КИХ (реестр № 63): алгоритм Ремеза переехал из остатка NWaves в AI.DSP.FIR.Remez; старый тип —
    /// [Obsolete]-наследник без логики.
    /// </summary>
    [Fact]
    public void Remez_HasOneHome() => AssertRatchet(
        "реестр № 63: равноволновый КИХ (Паркс — Макклеллан) — AI.DSP.FIR.Remez",
        new Regex(@"\bclass\s+\w*(Remez|Equiripple|ParksMcClellan)\w*\b"),
        new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["src/AI.DSP/FIR/Remez.cs"] = 1,
            ["src/AI.DSP/BackEnds/DSP/NWaves/Filters/Fda/Remez.cs"] = 1,
        });

    /// <summary>
    /// WAV (реестр № 63): один разборщик RIFF — AI.DSP.IO.WavFile; NWaves WaveFile — [Obsolete]-адаптер на него.
    /// </summary>
    [Fact]
    public void WavRiff_HasOneHome() => AssertRatchet(
        "реестр № 63: чтение и запись WAV — AI.DSP.IO.WavFile.Read / Write",
        new Regex(@"""RIFF""|0x46464952"),
        new Dictionary<string, int>(StringComparer.Ordinal) { ["src/AI.DSP/IO/WavFile.cs"] = 2 });

    /// <summary>
    /// Разбор даты из текста (реестр № 125, Р13): было 5 своих разборов (date.parse, table.clean, SchemaFit, DocDates,
    /// калькулятор), стало AI.Script.Std.DateText. Литерал даты в синтаксисе (Lexer) и калькулятор — свои форматы,
    /// не текст пользователя.
    /// </summary>
    [Fact]
    public void DateParse_HasOneHome() => AssertRatchet(
        "реестр № 125: разбор даты из текста — AI.Script.Std.DateText.TryParse",
        new Regex(@"\bDate(Time|Only)\.(Try)?Parse(Exact)?\s*\("),
        new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["src/AI.Script.Std/DateText.cs"] = 4,
            ["src/AI.Script/Syntax/Lexer.cs"] = 1,
            ["src/AI.ClassicMath/Calculator/Libs/BaseMathLib.Algebraic.cs"] = 1,
        });

    private static void AssertRatchet(string concept, Regex pattern, IReadOnlyDictionary<string, int> allowed, Func<string, bool>? scope = null)
    {
        var found = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach ((string path, string code) in s_sources.Value)
        {
            if (scope != null && !scope(path)) continue;

            int count = pattern.Matches(code).Count;

            if (count > 0) found[path] = count;
        }

        string[] extra = [.. found
            .Where(pair => pair.Value > allowed.GetValueOrDefault(pair.Key))
            .Select(pair => $"{pair.Key}: {pair.Value} (разрешено {allowed.GetValueOrDefault(pair.Key)})")
            .Order(StringComparer.Ordinal)];

        Assert.True(extra.Length == 0, $"Новая копия: {concept}.\n  " + string.Join("\n  ", extra));

        string[] slack = [.. allowed
            .Where(pair => found.GetValueOrDefault(pair.Key) < pair.Value)
            .Select(pair => $"{pair.Key}: стало {found.GetValueOrDefault(pair.Key)}, в списке {pair.Value}")
            .Order(StringComparer.Ordinal)];

        Assert.True(slack.Length == 0, $"Копий стало меньше — уменьшите число в храповике ({concept}).\n  " + string.Join("\n  ", slack));
    }

    /// <summary>Исходники <c>src</c> без комментариев: упоминание в описании — не определение.</summary>
    private static IReadOnlyList<(string Path, string Code)> LoadSources()
    {
        string root = DspGolden.RepositoryRoot;
        var sources = new List<(string, string)>();

        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            string path = Path.GetRelativePath(root, file).Replace('\\', '/');

            if (path.Split('/').Any(part => part is "bin" or "obj" or "bin-light" or "obj-light")) continue;

            sources.Add((path, Comments().Replace(File.ReadAllText(file), string.Empty)));
        }

        return sources;
    }

    [GeneratedRegex(@"//[^\n]*|/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"\b(?:public|private|internal|protected)\s+(?:static\s+)?[\w<>\[\],. ]*?\b(?:Gamma|LogGamma|LnGamma|GammaLn|LogBeta|LnBeta|Erf|Erfc|ErfInv|Factorial|LogFactorial|RegularizedGamma[PQ]|IncompleteGamma\w*|GammaPrefactor|GammaSeries|GammaFraction|RegularizedBeta|RegularizedIncompleteBeta|IncompleteBeta\w*|BetaCF|BetaFraction|BetaDirect|LogGammaNearOne)\s*\(")]
    private static partial Regex SpecialFunctionDefinition();

    [GeneratedRegex(@"676\.5203681218851|0\.254829592|1\.061405429|0\.3275911|LanczosCoefficients")]
    private static partial Regex HandRolledApproximation();

    // c, h, e, k, N_A, R, F, σ, g, атмосфера, G, ε₀, μ₀; радиусы и масса Земли, сжатие WGS 84; 0 °C в кельвинах,
    // округлённый ln 2 (0,693), атомная единица массы, hc в эВ·нм
    [GeneratedRegex(@"(?<![\w.])(?:299_?792_?458|6\.626\d*e-34|1\.602\d*e-19|1\.380\d*e-23|6\.022\d*e\+?23|8\.314\d*|96_?485(?:\.\d+)?|5\.670\d*e-0?8|9\.80665|101_?325(?:\.0)?|6\.67\d*e-11|8\.854\d*e-12|1\.2566\d*e-0?6|6_?371(?:_?\d{3})?(?:\.\d+)?(?:e\d)?|6\.371e6|6_?378_?137(?:\.0)?|6_?378_?245(?:\.0)?|298\.257\d*|5\.972\d*e24|0\.0821\d*|0\.08206\d*|376\.73\d*|4e-7 \* Math\.PI|273\.15|0\.693\b|1\.660539\d*e-27|1239\.84\d*)(?![\w.]*\d)")]
    private static partial Regex ConstantLiteral();
}
