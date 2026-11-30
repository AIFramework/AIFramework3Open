using System;
using System.Threading.Tasks;
using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using AI.SignalProcessing;

namespace AI.DSP.Multirate;

/// <summary>
/// Изменение длины ряда и размера матрицы (изображения) полифазным ресемплером <see cref="PolyphaseResampler"/>:
/// по каждой оси коэффициент P/Q = новая / старая длина, ФНЧ Кайзера как у <c>scipy.signal.resample_poly</c>
/// (срез 1/max(P, Q), полуширина 10·max(P, Q), β = 5) — при уменьшении это сглаживание перед прореживанием.
/// </summary>
/// <remarks>
/// <para>
/// Центры отсчётов выравниваются как у PIL и OpenCV (INTER_AREA): выходной отсчёт m стоит в точке
/// (m + ½)·n/m_out − ½ входной оси. Для этого ресемплер работает на сетке 2P (полуцелый сдвиг становится целым).
/// За краем ряд продолжается отражением (как scipy.ndimage reflect), поэтому края не темнеют.
/// </para>
/// <para>
/// Матрица обрабатывается по строкам, затем по столбцам (разделимо), строки параллельно. Значения не округляются
/// и не обрезаются: прохода через байт нет.
/// </para>
/// </remarks>
public static class PolyphaseResize
{
    /// <summary>Полуширина фильтра в периодах большей из частот (scipy resample_poly — 10).</summary>
    private const int HalfWidth = 4;

    /// <summary>Ряд новой длины.</summary>
    /// <param name="x">Ряд</param>
    /// <param name="length">Новая длина</param>
    public static double[] Resize(ReadOnlySpan<double> x, int length) => Plan.For(x.Length, length).Apply(x);

    /// <summary>Матрица нового размера (строки × столбцы).</summary>
    /// <param name="source">Матрица</param>
    /// <param name="height">Новое число строк</param>
    /// <param name="width">Новое число столбцов</param>
    public static double[,] Resize(double[,] source, int height, int width)
    {
        ArgumentNullException.ThrowIfNull(source);
        int h = source.GetLength(0), w = source.GetLength(1);
        Plan rows = Plan.For(w, width), cols = Plan.For(h, height);

        var stage = new double[h, width];

        Parallel.For(0, h, i =>
        {
            var line = new double[w];
            for (int j = 0; j < w; j++) line[j] = source[i, j];

            double[] r = rows.Apply(line);
            for (int j = 0; j < width; j++) stage[i, j] = r[j];
        });

        var result = new double[height, width];

        Parallel.For(0, width, j =>
        {
            var line = new double[h];
            for (int i = 0; i < h; i++) line[i] = stage[i, j];

            double[] r = cols.Apply(line);
            for (int i = 0; i < height; i++) result[i, j] = r[i];
        });

        return result;
    }

    /// <summary>Матрица нового размера (строки × столбцы).</summary>
    /// <param name="source">Матрица</param>
    /// <param name="height">Новое число строк</param>
    /// <param name="width">Новое число столбцов</param>
    public static Matrix Resize(Matrix source, int height, int width)
    {
        ArgumentNullException.ThrowIfNull(source);
        var a = new double[source.Height, source.Width];
        Buffer.BlockCopy(source.Data, 0, a, 0, source.Data.Length * sizeof(double));
        double[,] r = Resize(a, height, width);
        var m = new Matrix(height, width);
        Buffer.BlockCopy(r, 0, m.Data, 0, m.Data.Length * sizeof(double));
        return m;
    }

    /// <summary>Фильтр и сдвиг для пары длин; ресемплер создаётся на каждый ряд (у него состояние).</summary>
    private sealed class Plan
    {
        private readonly int _n, _m, _p, _q, _extend, _offset;
        private readonly Vector _h;

        private Plan(int n, int m)
        {
            _n = n;
            _m = m;
            int g = IntegerMath.Gcd(n, m);
            _p = 2 * (m / g);
            _q = 2 * (n / g);
            int max = Math.Max(_p, _q), half = HalfWidth * max;
            double[] h = KaiserFir.LowPass((2 * half) + 1, 1.0 / max, 5.0, _p);

            // Каждая ветвь (фаза r: отводы r, r + P, …) — с единичной суммой: постоянная остаётся постоянной точно,
            // без пульсации постоянной составляющей между фазами, как у resample_poly
            for (int r = 0; r < _p; r++)
            {
                double sum = 0;
                for (int k = r; k < h.Length; k += _p) sum += h[k];
                for (int k = r; k < h.Length; k += _p) h[k] /= sum;
            }

            _h = new Vector(h);

            // Продолжение за край: сколько входных отсчётов захватывает половина фильтра
            _extend = (half / _p) + 2;

            // Выход m в точке (m + ½)·n/m_out − ½ входа: на сетке P — m·Q + (Q − P)/2; плюс задержка фильтра и продолжение
            _offset = half + ((_q - _p) / 2) + (_extend * _p);
        }

        public static Plan For(int n, int m)
        {
            if (n < 1 || m < 1) throw new ArgumentOutOfRangeException(nameof(m), $"Длины должны быть положительными: {n} → {m}.");

            return new Plan(n, m);
        }

        public double[] Apply(ReadOnlySpan<double> x)
        {
            if (x.Length != _n) throw new ArgumentException($"Ожидалась длина {_n}, получена {x.Length}.", nameof(x));

            if (_n == _m) return x.ToArray();

            var extended = new double[_n + (2 * _extend)];

            for (int i = 0; i < extended.Length; i++)
                extended[i] = x[Convolver.BoundaryIndex(i - _extend, _n, BoundaryMode.Reflect)];

            var resampler = new PolyphaseResampler(_p, _q, _h, _offset);
            double[] y = resampler.ProcessBlock(new Vector(extended));
            return y[.._m];
        }
    }
}
