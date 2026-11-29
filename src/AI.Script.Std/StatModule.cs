using AI.ClassicMath.AlgorithmAnalysis;
using AI.DataStructs.Algebraic;
using AI.Script.Binding;
using AI.Script.Runtime;
using AI.Script.Semantics;
using AI.Statistics;
using AI.Units;

namespace AI.Script.Std;

/// <summary>
/// Пространство <c>stat</c>: описательные статистики и метрики качества.
/// </summary>
[ScriptModule("stat", "Описательные статистики, корреляции и метрики качества", Version = "0.1", Group = "анализ")]
public static partial class StatModule
{
    [ScriptFn("mean", "Среднее арифметическое выборки; пропуск (NaN) даёт NaN, если не задано skip_nan: true",
        Example = "stat.mean(v, skip_nan: true)")]
    public static double Mean(
        [ScriptParam("выборка")] Vector v,
        [ScriptParam("выбросить пропуски (NaN) из расчёта", Name = "skip_nan")] bool skipNaN = false)
    {
        using IDisposable? scope = skipNaN ? NaNPolicy.Skip() : null;
        return Require(v, "mean").Mean();
    }

    [ScriptFn("sum", "Сумма значений выборки; пропуск (NaN) даёт NaN, если не задано skip_nan: true; пустая — 0",
        Example = "stat.sum(v, skip_nan: true)")]
    public static double Sum(
        [ScriptParam("выборка")] Vector v,
        [ScriptParam("выбросить пропуски (NaN) из расчёта", Name = "skip_nan")] bool skipNaN = false)
        => Statistic.Sum(((IAlgebraicStructure<double>)v).Data.AsSpan(0, v.Count), skipNaN);

    [ScriptFn("min", "Наименьшее значение выборки; пропуск (NaN) даёт NaN, если не задано skip_nan: true",
        Example = "stat.min(v, skip_nan: true)")]
    public static double Min(
        [ScriptParam("выборка")] Vector v,
        [ScriptParam("выбросить пропуски (NaN) из расчёта", Name = "skip_nan")] bool skipNaN = false)
        => Require(v, "min").Min(skipNaN);

    [ScriptFn("max", "Наибольшее значение выборки; пропуск (NaN) даёт NaN, если не задано skip_nan: true",
        Example = "stat.max(v, skip_nan: true)")]
    public static double Max(
        [ScriptParam("выборка")] Vector v,
        [ScriptParam("выбросить пропуски (NaN) из расчёта", Name = "skip_nan")] bool skipNaN = false)
        => Require(v, "max").Max(skipNaN);

    [ScriptFn("std", "Среднеквадратичное отклонение; пропуск (NaN) даёт NaN, если не задано skip_nan: true",
        Example = "stat.std(v, skip_nan: true)")]
    public static double Std(
        [ScriptParam("выборка")] Vector v,
        [ScriptParam("выбросить пропуски (NaN) из расчёта", Name = "skip_nan")] bool skipNaN = false)
    {
        using IDisposable? scope = skipNaN ? NaNPolicy.Skip() : null;
        return Require(v, "std").Std();
    }

    [ScriptFn("var", "Дисперсия; пропуск (NaN) даёт NaN, если не задано skip_nan: true", Example = "stat.var(v, skip_nan: true)")]
    public static double Variance(
        [ScriptParam("выборка")] Vector v,
        [ScriptParam("выбросить пропуски (NaN) из расчёта", Name = "skip_nan")] bool skipNaN = false)
    {
        using IDisposable? scope = skipNaN ? NaNPolicy.Skip() : null;
        return Require(v, "var").Dispersion();
    }

    [ScriptFn("median", "Медиана: значение посередине упорядоченного ряда", Example = "stat.median(v)")]
    public static double Median([ScriptParam("выборка")] Vector v) => Quantile(v, 0.5);

    [ScriptFn("quantile", "Квантиль уровня q (линейная интерполяция)", Example = "stat.quantile(v, q: 0.9)")]
    public static double Quantile(
        [ScriptParam("выборка")] Vector v,
        [ScriptParam("уровень от 0 до 1")] double q = 0.5)
    {
        _ = Require(v, "quantile");

        if (q is < 0 or > 1)
            throw new ScriptError(DiagnosticCodes.BadOperand, "stat.quantile: уровень должен лежать в [0, 1]");

        return AI.Statistics.Quantile.Of(v.ToArray(), q);
    }

    [ScriptFn("zscore", "Z-нормировка выборки", Example = "v |> stat.zscore()")]
    public static Vector ZScore([ScriptParam("выборка")] Vector v)
    {
        _ = Require(v, "zscore");

        return new Vector(Statistic.ZScores(v.ToArray()));
    }

    [ScriptFn("minmax", "Нормировка выборки на отрезок [0, 1]", Example = "v |> stat.minmax()")]
    public static Vector MinMax([ScriptParam("выборка")] Vector v)
    {
        _ = Require(v, "minmax");

        return new Vector(Statistic.MinMaxScale(v.ToArray()));
    }

    [ScriptFn("corr", "Коэффициент корреляции Пирсона", Example = "stat.corr(x, y)")]
    public static double Correlation(
        [ScriptParam("первая выборка")] Vector x,
        [ScriptParam("вторая выборка")] Vector y)
    {
        RequirePair(x, y, "corr");

        return Statistic.CorrelationCoefficient(x, y);
    }

    [ScriptFn("rmse", "Среднеквадратичная ошибка", Example = "stat.rmse(y, pred)")]
    public static double Rmse(
        [ScriptParam("истинные значения")] Vector y,
        [ScriptParam("предсказания")] Vector pred)
    {
        RequirePair(y, pred, "rmse");

        return MetricsForRegression.RMSE(y, pred);
    }

    [ScriptFn("mae", "Средняя абсолютная ошибка", Example = "stat.mae(y, pred)")]
    public static double Mae(
        [ScriptParam("истинные значения")] Vector y,
        [ScriptParam("предсказания")] Vector pred)
    {
        RequirePair(y, pred, "mae");

        return MetricsForRegression.MAE(y, pred);
    }

    [ScriptFn("r2", "Коэффициент детерминации", Example = "stat.r2(y, pred)")]
    public static double R2(
        [ScriptParam("истинные значения")] Vector y,
        [ScriptParam("предсказания")] Vector pred)
    {
        RequirePair(y, pred, "r2");

        return MetricsForRegression.RSquared(y, pred);
    }

    [ScriptFn("hist", "Гистограмма: границы и счётчики (либо плотность)", Example = "stat.hist(v, bins: 20)")]
    public static ScriptRecord Histogram(
        [ScriptParam("выборка")] Vector v,
        [ScriptParam("число интервалов")] int bins = 10,
        [ScriptParam("плотность вместо счётчиков: площадь под гистограммой равна 1")] bool density = false)
    {
        _ = Require(v, "hist");

        if (bins < 1) throw new ScriptError(DiagnosticCodes.BadOperand, "stat.hist: интервалов должно быть не меньше одного");

        (double[] edges, double[] counts) = Statistic.HistogramCounts(v.ToArray(), bins);

        if (density)
        {
            double total = counts.Sum();

            for (int i = 0; i < bins; i++) counts[i] = total > 0 ? counts[i] / (total * (edges[i + 1] - edges[i])) : 0;
        }

        return ScriptRecord.From(
        [
            new KeyValuePair<string, ScriptValue>("edges", ScriptValue.Vec(new Vector(edges))),
            new KeyValuePair<string, ScriptValue>("counts", ScriptValue.Vec(new Vector(counts))),
        ]);
    }

    // --- метрики классификации ---

    [ScriptFn("accuracy", "Доля верных предсказаний", Example = "stat.accuracy(y, pred)")]
    public static double Accuracy(
        [ScriptParam("истинные метки")] Vector y,
        [ScriptParam("предсказанные метки")] Vector pred)
    {
        RequirePair(y, pred, "accuracy");

        return MetricsForClassification.Accuracy(
            Datasets.Labels(y, "stat.accuracy"),
            Datasets.Labels(pred, "stat.accuracy"));
    }

    [ScriptFn("precision", "Средняя точность по классам", Example = "stat.precision(y, pred)")]
    public static double Precision(
        [ScriptParam("истинные метки")] Vector y,
        [ScriptParam("предсказанные метки")] Vector pred)
    {
        RequirePair(y, pred, "precision");

        return MetricsForClassification.AveragePrecision(
            Datasets.Labels(y, "stat.precision"),
            Datasets.Labels(pred, "stat.precision"));
    }

    [ScriptFn("recall", "Средняя полнота по классам", Example = "stat.recall(y, pred)")]
    public static double Recall(
        [ScriptParam("истинные метки")] Vector y,
        [ScriptParam("предсказанные метки")] Vector pred)
    {
        RequirePair(y, pred, "recall");

        return MetricsForClassification.AverageRecall(
            Datasets.Labels(y, "stat.recall"),
            Datasets.Labels(pred, "stat.recall"));
    }

    [ScriptFn("f1", "F-мера: среднее гармоническое точности и полноты", Example = "stat.f1(y, pred, beta: 1)")]
    public static double F1(
        [ScriptParam("истинные метки")] Vector y,
        [ScriptParam("предсказанные метки")] Vector pred,
        [ScriptParam("вес полноты относительно точности")] double beta = 1)
    {
        RequirePair(y, pred, "f1");

        return MetricsForClassification.FMeasure(
            Datasets.Labels(y, "stat.f1"),
            Datasets.Labels(pred, "stat.f1"),
            beta);
    }

    [ScriptFn("confusion", "Матрица ошибок", Example = "show stat.confusion(y, pred)")]
    public static Matrix Confusion(
        [ScriptParam("истинные метки")] Vector y,
        [ScriptParam("предсказанные метки")] Vector pred)
    {
        RequirePair(y, pred, "confusion");

        return MetricsForClassification.ConfusionMatrix(
            Datasets.Labels(y, "stat.confusion"),
            Datasets.Labels(pred, "stat.confusion"));
    }

    [ScriptFn("report", "Текстовый отчёт по классам", Example = "print(stat.report(y, pred))")]
    public static string Report(
        [ScriptParam("истинные метки")] Vector y,
        [ScriptParam("предсказанные метки")] Vector pred,
        [ScriptParam("подробно по каждому классу")] bool byClass = true)
    {
        RequirePair(y, pred, "report");

        return MetricsForClassification.FullReport(
            Datasets.Labels(y, "stat.report"),
            Datasets.Labels(pred, "stat.report"),
            1,
            byClass);
    }

    /// <summary>
    /// Сколько раз встречается каждое значение.
    /// </summary>
    /// <remarks>
    /// Возвращает таблицу, а не запись: размеры классов почти всегда хочется отсортировать
    /// либо показать, а таблица умеет и то, и другое.
    /// </remarks>
    [ScriptFn("counts", "Частоты значений таблицей «значение → сколько»", Example = "show stat.counts(labels)")]
    public static ScriptTable Counts([ScriptParam("выборка")] ScriptList values)
    {
        var order = new List<ScriptValue>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var firsts = new Dictionary<string, ScriptValue>(StringComparer.Ordinal);

        foreach (ScriptValue value in values)
        {
            string key = ScriptFormatter.Format(value, quoteStrings: false);

            if (counts.TryGetValue(key, out int seen))
            {
                counts[key] = seen + 1;
                continue;
            }

            counts[key] = 1;
            firsts[key] = value;
            order.Add(value);
        }

        var labels = new ScriptValue[order.Count];
        var totals = new Vector(order.Count);

        for (int i = 0; i < order.Count; i++)
        {
            string key = ScriptFormatter.Format(order[i], quoteStrings: false);
            labels[i] = firsts[key];
            totals[i] = counts[key];
        }

        return ScriptTable.Create(
        [
            ScriptColumn.Own("value", labels),
            ScriptColumn.FromVector("count", totals),
        ]);
    }

    /// <summary>
    /// Силуэт кластеризации: насколько объекты ближе к своему кластеру, чем к чужому.
    /// </summary>
    /// <remarks>
    /// Считается напрямую, а не через библиотеку: во фреймворке этой метрики нет, а без неё
    /// оценить кластеризацию нечем — число кластеров подбирают именно по ней.
    /// </remarks>
    [ScriptFn("silhouette", "Средний силуэт кластеризации: от -1 до 1", Example = "stat.silhouette(x, labels)")]
    public static double Silhouette(
        [ScriptParam("матрица объект × признак")] Matrix data,
        [ScriptParam("метки кластеров")] Vector labels)
    {
        if (data.Height != labels.Count)
        {
            throw new ScriptError(
                DiagnosticCodes.SizeMismatch,
                $"stat.silhouette: {data.Height} объектов и {labels.Count} меток");
        }

        Vector[] rows = Datasets.Rows(data);
        int[] clusters = Datasets.Labels(labels, "stat.silhouette");

        if (new HashSet<int>(clusters).Count < 2) return 0;

        double total = 0;

        for (int i = 0; i < rows.Length; i++)
        {
            double own = MeanDistance(rows, clusters, i, clusters[i], skipSelf: true);
            double nearest = double.PositiveInfinity;

            foreach (int other in new HashSet<int>(clusters))
            {
                if (other == clusters[i]) continue;

                double distance = MeanDistance(rows, clusters, i, other, skipSelf: false);
                if (distance < nearest) nearest = distance;
            }

            double denominator = Math.Max(own, nearest);
            total += denominator == 0 ? 0 : (nearest - own) / denominator;
        }

        return total / rows.Length;
    }

    private static double MeanDistance(Vector[] rows, int[] clusters, int index, int cluster, bool skipSelf)
    {
        double sum = 0;
        int count = 0;

        for (int j = 0; j < rows.Length; j++)
        {
            if (clusters[j] != cluster) continue;
            if (skipSelf && j == index) continue;

            sum += AI.Distances.BaseDist.EuclideanDistance(rows[index], rows[j]);
            count++;
        }

        return count == 0 ? 0 : sum / count;
    }

    // --- метрики сигналов ---

    [ScriptFn("mse", "Среднеквадратичная ошибка без корня", Example = "stat.mse(y, pred)")]
    public static double Mse(
        [ScriptParam("истинные значения")] Vector y,
        [ScriptParam("предсказания")] Vector pred)
    {
        RequirePair(y, pred, "mse");
        return MetricsForRegression.MSE(y, pred);
    }

    [ScriptFn("mape", "Средняя абсолютная ошибка в процентах", Example = "stat.mape(y, pred)")]
    public static double Mape(
        [ScriptParam("истинные значения")] Vector y,
        [ScriptParam("предсказания")] Vector pred)
    {
        RequirePair(y, pred, "mape");
        return MetricsForRegression.MAPE(y, pred);
    }

    [ScriptFn("snr_db", "Отношение сигнал/шум в децибелах", Example = "stat.snr_db(noisy, clean)")]
    public static double SignalToNoise(
        [ScriptParam("наблюдаемый сигнал")] Vector signal,
        [ScriptParam("эталонный сигнал")] Vector clean)
    {
        RequirePair(signal, clean, "snr_db");

        double power = 0, noise = 0;

        for (int i = 0; i < clean.Count; i++)
        {
            power += clean[i] * clean[i];
            noise += (signal[i] - clean[i]) * (signal[i] - clean[i]);
        }

        if (noise == 0) return double.PositiveInfinity;

        return Decibels.FromPowerRatio(power / noise);
    }

    private static Vector Require(Vector v, string name) =>
        v.Count > 0 ? v : throw new ScriptError(
            DiagnosticCodes.IndexOutOfRange,
            $"stat.{name}: выборка пуста",
            "проверьте длину заранее: len(v) > 0");

    private static void RequirePair(Vector a, Vector b, string name)
    {
        _ = Require(a, name);

        if (a.Count == b.Count) return;

        throw new ScriptError(
            DiagnosticCodes.SizeMismatch,
            $"stat.{name}: несовместимые размеры {a.Count} и {b.Count}",
            "выборки должны быть одной длины");
    }
}
