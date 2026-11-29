using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AI.Statistics;

/// <summary>
/// Описательная статистика + обёртки над потокобезопасным
/// генератором случайных чисел (<see cref="RandomEngine"/>).
/// 
/// Публичный контракт сохранён по именам и сигнатурам; под капотом
/// вся случайность идёт через <see cref="RandomEngine"/>, все
/// моменты считаются одно-проходно (Welford), генераторы Uniform/Normal
/// дедуплицированы через универсальный <c>Fill</c>-хелпер.
/// </summary>
[Serializable]
public partial class Statistic
{
    #region Поля и свойства

    private readonly Vector _vector;
    private readonly int _n;

    /// <summary>Оценка средне-квадратичного отклонения (СКО).</summary>
    public double STD { get; private set; }
    /// <summary>Минимальное значение выборки (NaN игнорируются).</summary>
    public double MinValue { get; private set; }
    /// <summary>Максимальное значение выборки (NaN игнорируются).</summary>
    public double MaxValue { get; private set; }
    /// <summary>Оценка несмещённой дисперсии.</summary>
    public double Variance { get; private set; }
    /// <summary>Оценка математического ожидания.</summary>
    public double Expected { get; private set; }

    #endregion

    #region Ctor

    /// <summary>
    /// Собирает статистики по вектору за один проход (Welford).
    /// </summary>
    public Statistic(IAlgebraicStructure<double> data)
    {
        _vector = data.Data;
        _n = _vector.Count;

        // Списочный бэкинг Vector -> Span без копирования.
        ReadOnlySpan<double> span = CollectionsMarshal.AsSpan(_vector);

        var (mean, variance, _) = StatUtils.MeanAndVariance(span, unbiased: true);
        Expected = mean;
        Variance = variance;
        STD = Math.Sqrt(variance);

        // Границы гистограммы: NaN в разбиение не входит по смыслу, пропуск задан явно; без значений — 0
        MinValue = _n == 0 ? 0 : Minimum(span, skipNaN: true);
        MaxValue = _n == 0 ? 0 : Maximum(span, skipNaN: true);
        if (double.IsNaN(MinValue)) (MinValue, MaxValue) = (0, 0);
    }

    #endregion

    #region Генераторы: единый движок

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector FillVector(int n, Random rng, bool gaussian)
    {
        Vector v = new Vector(n);
        if (gaussian)
            for (int i = 0; i < n; i++) v[i] = RandomEngine.NextGaussian(rng);
        else
            for (int i = 0; i < n; i++) v[i] = rng.NextDouble();
        return v;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Matrix FillMatrix(int h, int w, Random rng, bool gaussian)
    {
        Matrix m = new Matrix(h, w);
        double[] data = m.Data;
        if (gaussian) RandomEngine.FillGaussian(data, rng);
        else RandomEngine.FillUniform(data, rng);
        return m;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Tensor FillTensor(int h, int w, int d, Random rng, bool gaussian)
    {
        Tensor t = new Tensor(h, w, d);
        for (int k = 0; k < d; k++)
            for (int i = 0; i < h; i++)
                for (int j = 0; j < w; j++)
                    t[i, j, k] = gaussian ? RandomEngine.NextGaussian(rng) : rng.NextDouble();
        return t;
    }

    #endregion

    #region Min / Max

    /// <summary>Наименьшее значение выборки.</summary>
    /// <remarks>
    /// <para>
    /// Единственная реализация минимума и максимума. Правило как в numpy: <c>NaN</c> в данных — результат <c>NaN</c>
    /// (<c>numpy.min</c>); пропуск — явно: <paramref name="skipNaN"/> = <c>true</c> или область <see cref="NaNPolicy.Skip"/>
    /// (<c>numpy.nanmin</c>); если после пропуска значений не осталось — <c>NaN</c>.
    /// </para>
    /// <para>
    /// У пустой выборки минимума нет — <see cref="InvalidOperationException"/>. Прежде <c>NaN</c> выбрасывались молча,
    /// а пустая выборка давала 0 (<see cref="MinimalValue"/>) или <c>double.MaxValue</c> (<c>Vector.Min</c>).
    /// </para>
    /// </remarks>
    /// <param name="data">Выборка.</param>
    /// <param name="skipNaN">Не включать <c>NaN</c>; <c>null</c> — по <see cref="NaNPolicy"/>.</param>
    /// <exception cref="InvalidOperationException">Выборка пуста.</exception>
    public static double Minimum(ReadOnlySpan<double> data, bool? skipNaN = null) => Extreme(data, skipNaN, maximum: false);

    /// <summary>Наибольшее значение выборки; правила — как у <see cref="Minimum"/>.</summary>
    /// <param name="data">Выборка.</param>
    /// <param name="skipNaN">Не включать <c>NaN</c>; <c>null</c> — по <see cref="NaNPolicy"/>.</param>
    /// <exception cref="InvalidOperationException">Выборка пуста.</exception>
    public static double Maximum(ReadOnlySpan<double> data, bool? skipNaN = null) => Extreme(data, skipNaN, maximum: true);

    /// <summary>Сумма значений.</summary>
    /// <remarks>
    /// Как <c>numpy.sum</c>: <c>NaN</c> делает сумму <c>NaN</c>, пропуск — явно (<paramref name="skipNaN"/> или
    /// <see cref="NaNPolicy.Skip"/>, как <c>numpy.nansum</c>); сумма пустой выборки — 0.
    /// </remarks>
    /// <param name="data">Выборка.</param>
    /// <param name="skipNaN">Не включать <c>NaN</c>; <c>null</c> — по <see cref="NaNPolicy"/>.</param>
    public static double Sum(ReadOnlySpan<double> data, bool? skipNaN = null)
    {
        bool skip = NaNPolicy.Resolve(skipNaN);
        double sum = 0;

        foreach (double x in data)
        {
            if (skip && double.IsNaN(x)) continue;
            sum += x;
        }

        return sum;
    }

    private static double Extreme(ReadOnlySpan<double> data, bool? skipNaN, bool maximum)
    {
        if (data.IsEmpty)
            throw new InvalidOperationException(maximum
                ? "Максимум пустой выборки не определён."
                : "Минимум пустой выборки не определён.");

        bool skip = NaNPolicy.Resolve(skipNaN);
        double best = maximum ? double.NegativeInfinity : double.PositiveInfinity;
        bool any = false;

        foreach (double x in data)
        {
            if (double.IsNaN(x))
            {
                if (skip) continue;
                return double.NaN;
            }

            any = true;
            if (maximum ? x > best : x < best) best = x;
        }

        return any ? best : double.NaN;
    }

    /// <summary>Максимум по алгебраической структуре; правила — <see cref="Maximum"/>.</summary>
    public static double MaximalValue(IAlgebraicStructure<double> array)
        => Maximum(array.Data.AsSpan(0, array.Shape.Count));

    /// <summary>Минимум по алгебраической структуре; правила — <see cref="Minimum"/>.</summary>
    public static double MinimalValue(IAlgebraicStructure<double> array)
        => Minimum(array.Data.AsSpan(0, array.Shape.Count));

    #endregion
}
