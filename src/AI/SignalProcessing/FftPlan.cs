#nullable enable
using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace AI.SignalProcessing;

/// <summary>
/// План ДПФ длины n для типа T (double или float): разложение длины, поворотные множители по этапам, для длин
/// с большим простым множителем — чирп Блюстейна и его спектр. План неизменяем и общий для потоков; рабочие
/// буферы берутся из <see cref="ArrayPool{T}"/> на время вызова.
/// </summary>
/// <remarks>
/// <para>
/// Алгоритм — самосортирующийся Стокхэм с прореживанием по частоте: на этапе с основанием r и шагом s
/// отсчёты x[q + s·(p + j·m)] (j &lt; r) дают короткое ДПФ длины r, результат умножается на ω^{pk} и пишется в
/// y[q + s·(r·p + k)]. Перестановки бит нет, выход сразу в естественном порядке. Основания 4, 2, 3, 5 —
/// отдельные ядра (4 и 2 векторизованы по q через <see cref="Vector{T}"/>), остальные простые до
/// <see cref="MaxDirectRadix"/> — прямое ДПФ длины r.
/// </para>
/// <para>
/// Если в разложении есть простой множитель больше <see cref="MaxDirectRadix"/>, ДПФ считается по Блюстейну:
/// x_k·w_k свёртывается с сопряжённым чирпом w_k = exp(−iπk²/n) через БПФ длины m = 2^a ≥ 2n − 1. Чирп (k² по
/// модулю 2n — без потери точности на больших k) и его спектр считаются один раз при построении плана.
/// </para>
/// </remarks>
/// <typeparam name="T">double или float</typeparam>
internal sealed class FftPlan<T> where T : unmanaged, IFloatingPointIeee754<T>
{
    /// <summary>Наибольшее простое основание, которое считается прямым ДПФ внутри Стокхэма.</summary>
    public const int MaxDirectRadix = 31;

    private const int CacheLimit = 128;

    private static readonly ConcurrentDictionary<int, FftPlan<T>> s_cache = new();

    private readonly Stage[] _stages;

    // Блюстейн
    private readonly FftPlan<T>? _inner;
    private readonly T[]? _chirpRe, _chirpIm, _kernelRe, _kernelIm;

    // Вещественный путь (чётная длина): ω_n^k, k = 0…n/2
    private T[]? _realRe, _realIm;

    private FftPlan(int length)
    {
        Length = length;

        List<int> factors = Factor(length);

        if (factors.Count > 0 && factors[^1] > MaxDirectRadix)
        {
            int m = 1;
            while (m < (2 * length) - 1) m <<= 1;

            _inner = Get(m);
            _stages = [];
            (_chirpRe, _chirpIm, _kernelRe, _kernelIm) = BuildChirp(length, m, _inner);
            return;
        }

        // Порядок: сначала 4, затем 2, 3, 5 и остальные — большие основания в начале, где шаг s мал
        factors.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
        _stages = new Stage[factors.Count];
        int current = length;

        for (int i = 0; i < factors.Count; i++)
        {
            _stages[i] = new Stage(factors[i], current / factors[i]);
            current /= factors[i];
        }
    }

    /// <summary>Длина преобразования.</summary>
    public int Length { get; }

    /// <summary>План из кэша (строится при первом запросе длины).</summary>
    public static FftPlan<T> Get(int length)
    {
        if (length < 0) throw new ArgumentOutOfRangeException(nameof(length), "Длина ДПФ не может быть отрицательной.");

        if (s_cache.TryGetValue(length, out FftPlan<T>? plan)) return plan;

        if (s_cache.Count >= CacheLimit) s_cache.Clear();

        return s_cache.GetOrAdd(length, n => new FftPlan<T>(n));
    }

    /// <summary>Прямое ДПФ на месте: X_k = Σ x_j·exp(−2πi·jk/n). Обратное — <paramref name="inverse"/>, с делением на n.</summary>
    public void Execute(Span<T> re, Span<T> im, bool inverse)
    {
        int n = Length;

        if (re.Length != n || im.Length != n)
            throw new ArgumentException($"Ожидались массивы длины {n}, получены {re.Length} и {im.Length}.");

        if (n <= 1) return;

        // Обратное: conj(ДПФ(conj(X))) / n
        if (inverse) Negate(im);

        if (_inner != null) Bluestein(re, im);
        else Stockham(re, im);

        if (inverse)
        {
            T scale = T.One / T.CreateChecked(n);
            Scale(re, scale);
            Scale(im, -scale);
        }
    }

    /// <summary>Поворотные множители вещественного пути ω_n^k, k = 0…n/2 (n чётно).</summary>
    public (T[] Re, T[] Im) RealTwiddles()
    {
        if (_realRe == null)
        {
            int n = Length;
            var re = new T[(n / 2) + 1];
            var im = new T[(n / 2) + 1];

            for (int k = 0; k <= n / 2; k++)
            {
                (double s, double c) = Math.SinCos(-2 * Math.PI * k / n);
                re[k] = T.CreateChecked(c);
                im[k] = T.CreateChecked(s);
            }

            _realIm = im;
            _realRe = re;
        }

        return (_realRe, _realIm!);
    }

    private void Stockham(Span<T> re, Span<T> im)
    {
        int n = Length;
        T[] buffer = ArrayPool<T>.Shared.Rent(2 * n);

        try
        {
            Span<T> bre = buffer.AsSpan(0, n), bim = buffer.AsSpan(n, n);
            Span<T> xr = re, xi = im, yr = bre, yi = bim;
            int s = 1;

            foreach (Stage stage in _stages)
            {
                stage.Run(xr, xi, yr, yi, s);
                s *= stage.Radix;

                Span<T> tr = xr; xr = yr; yr = tr;
                Span<T> ti = xi; xi = yi; yi = ti;
            }

            // После нечётного числа этапов результат в буфере
            if (_stages.Length % 2 == 1)
            {
                bre.CopyTo(re);
                bim.CopyTo(im);
            }
        }
        finally
        {
            ArrayPool<T>.Shared.Return(buffer);
        }
    }

    private void Bluestein(Span<T> re, Span<T> im)
    {
        int n = Length, m = _inner!.Length;
        T[] buffer = ArrayPool<T>.Shared.Rent(2 * m);

        try
        {
            Span<T> ar = buffer.AsSpan(0, m), ai = buffer.AsSpan(m, m);
            T[] cr = _chirpRe!, ci = _chirpIm!, kr = _kernelRe!, ki = _kernelIm!;

            for (int k = 0; k < n; k++)
            {
                ar[k] = (re[k] * cr[k]) - (im[k] * ci[k]);
                ai[k] = (re[k] * ci[k]) + (im[k] * cr[k]);
            }

            ar[n..].Clear();
            ai[n..].Clear();

            _inner.Execute(ar, ai, inverse: false);

            for (int k = 0; k < m; k++)
            {
                T r = (ar[k] * kr[k]) - (ai[k] * ki[k]);
                ai[k] = (ar[k] * ki[k]) + (ai[k] * kr[k]);
                ar[k] = r;
            }

            _inner.Execute(ar, ai, inverse: true);

            for (int k = 0; k < n; k++)
            {
                re[k] = (ar[k] * cr[k]) - (ai[k] * ci[k]);
                im[k] = (ar[k] * ci[k]) + (ai[k] * cr[k]);
            }
        }
        finally
        {
            ArrayPool<T>.Shared.Return(buffer);
        }
    }

    private static (T[], T[], T[], T[]) BuildChirp(int n, int m, FftPlan<T> inner)
    {
        var cr = new T[n];
        var ci = new T[n];
        var kr = new T[m];
        var ki = new T[m];
        long twoN = 2L * n;

        for (int k = 0; k < n; k++)
        {
            long k2 = (long)k * k % twoN;
            (double s, double c) = Math.SinCos(-Math.PI * k2 / n);
            cr[k] = T.CreateChecked(c);
            ci[k] = T.CreateChecked(s);
            kr[k] = cr[k];
            ki[k] = -ci[k];

            if (k > 0)
            {
                kr[m - k] = cr[k];
                ki[m - k] = -ci[k];
            }
        }

        inner.Execute(kr, ki, inverse: false);
        return (cr, ci, kr, ki);
    }

    private static List<int> Factor(int n)
    {
        var factors = new List<int>();

        while (n % 4 == 0) { factors.Add(4); n /= 4; }

        if (n % 2 == 0) { factors.Add(2); n /= 2; }

        for (int p = 3; (long)p * p <= n; p += 2)
        {
            while (n % p == 0) { factors.Add(p); n /= p; }
        }

        if (n > 1) factors.Add(n);

        factors.Sort();
        return factors;
    }

    private static int Rank(int radix) => radix switch { 4 => 0, 2 => 1, 3 => 2, 5 => 3, _ => 4 + radix };

    private static void Negate(Span<T> x)
    {
        for (int i = 0; i < x.Length; i++) x[i] = -x[i];
    }

    private static void Scale(Span<T> x, T factor)
    {
        int i = 0;

        if (Vector.IsHardwareAccelerated && Vector<T>.IsSupported && x.Length >= Vector<T>.Count)
        {
            Span<Vector<T>> v = MemoryMarshal.Cast<T, Vector<T>>(x);
            var f = new Vector<T>(factor);

            for (int j = 0; j < v.Length; j++) v[j] *= f;

            i = v.Length * Vector<T>.Count;
        }

        for (; i < x.Length; i++) x[i] *= factor;
    }

    /// <summary>Этап Стокхэма: основание r, число групп m = n_этапа / r и множители ω^{pk}.</summary>
    private sealed class Stage
    {
        private readonly T[] _twRe, _twIm;   // [p·(r − 1) + k − 1] = exp(−2πi·pk / (r·m))
        private readonly T[]? _dftRe, _dftIm; // общий радикс: exp(−2πi·t / r), t < r
        private readonly T _c1, _c2, _s1, _s2;  // радиксы 3 и 5

        public Stage(int radix, int groups)
        {
            Radix = radix;
            Groups = groups;
            int span = radix * groups;
            _twRe = new T[groups * (radix - 1)];
            _twIm = new T[groups * (radix - 1)];

            for (int p = 0; p < groups; p++)
            {
                for (int k = 1; k < radix; k++)
                {
                    (double s, double c) = Math.SinCos(-2 * Math.PI * ((long)p * k % span) / span);
                    _twRe[(p * (radix - 1)) + k - 1] = T.CreateChecked(c);
                    _twIm[(p * (radix - 1)) + k - 1] = T.CreateChecked(s);
                }
            }

            if (radix == 3)
            {
                _c1 = T.CreateChecked(-0.5);
                _s1 = T.CreateChecked(Math.Sqrt(3) / 2);
            }
            else if (radix == 5)
            {
                _c1 = T.CreateChecked(Math.Cos(2 * Math.PI / 5));
                _c2 = T.CreateChecked(Math.Cos(4 * Math.PI / 5));
                _s1 = T.CreateChecked(Math.Sin(2 * Math.PI / 5));
                _s2 = T.CreateChecked(Math.Sin(4 * Math.PI / 5));
            }
            else if (radix != 2 && radix != 4)
            {
                _dftRe = new T[radix];
                _dftIm = new T[radix];

                for (int t = 0; t < radix; t++)
                {
                    (double s, double c) = Math.SinCos(-2 * Math.PI * t / radix);
                    _dftRe[t] = T.CreateChecked(c);
                    _dftIm[t] = T.CreateChecked(s);
                }
            }
        }

        public int Radix { get; }

        public int Groups { get; }

        public void Run(Span<T> xr, Span<T> xi, Span<T> yr, Span<T> yi, int s)
        {
            switch (Radix)
            {
                case 2: Radix2(xr, xi, yr, yi, s); break;
                case 4: Radix4(xr, xi, yr, yi, s); break;
                case 3: Radix3(xr, xi, yr, yi, s); break;
                case 5: Radix5(xr, xi, yr, yi, s); break;
                default: RadixGeneric(xr, xi, yr, yi, s); break;
            }
        }

        private static bool CanVectorize(int s) =>
            Vector.IsHardwareAccelerated && Vector<T>.IsSupported && s >= Vector<T>.Count && s % Vector<T>.Count == 0;

        private void Radix2(Span<T> xr, Span<T> xi, Span<T> yr, Span<T> yi, int s)
        {
            int m = Groups;
            bool vec = CanVectorize(s);

            for (int p = 0; p < m; p++)
            {
                T wr = _twRe[p], wi = _twIm[p];
                int i0 = s * p, i1 = s * (p + m), o0 = s * 2 * p, o1 = o0 + s;
                int q = 0;

                if (vec)
                {
                    var vwr = new Vector<T>(wr);
                    var vwi = new Vector<T>(wi);

                    for (; q < s; q += Vector<T>.Count)
                    {
                        var ar = new Vector<T>(xr[(i0 + q)..]);
                        var ai = new Vector<T>(xi[(i0 + q)..]);
                        var br = new Vector<T>(xr[(i1 + q)..]);
                        var bi = new Vector<T>(xi[(i1 + q)..]);
                        (ar + br).CopyTo(yr[(o0 + q)..]);
                        (ai + bi).CopyTo(yi[(o0 + q)..]);
                        Vector<T> dr = ar - br, di = ai - bi;
                        ((dr * vwr) - (di * vwi)).CopyTo(yr[(o1 + q)..]);
                        ((dr * vwi) + (di * vwr)).CopyTo(yi[(o1 + q)..]);
                    }
                }

                for (; q < s; q++)
                {
                    T ar = xr[i0 + q], ai = xi[i0 + q], br = xr[i1 + q], bi = xi[i1 + q];
                    yr[o0 + q] = ar + br;
                    yi[o0 + q] = ai + bi;
                    T dr = ar - br, di = ai - bi;
                    yr[o1 + q] = (dr * wr) - (di * wi);
                    yi[o1 + q] = (dr * wi) + (di * wr);
                }
            }
        }

        private void Radix4(Span<T> xr, Span<T> xi, Span<T> yr, Span<T> yi, int s)
        {
            int m = Groups;
            bool vec = CanVectorize(s);

            for (int p = 0; p < m; p++)
            {
                int t = p * 3;
                T w1r = _twRe[t], w1i = _twIm[t], w2r = _twRe[t + 1], w2i = _twIm[t + 1], w3r = _twRe[t + 2], w3i = _twIm[t + 2];
                int i0 = s * p, i1 = s * (p + m), i2 = s * (p + (2 * m)), i3 = s * (p + (3 * m));
                int o0 = s * 4 * p, o1 = o0 + s, o2 = o1 + s, o3 = o2 + s;
                int q = 0;

                if (vec)
                {
                    Vector<T> v1r = new(w1r), v1i = new(w1i), v2r = new(w2r), v2i = new(w2i), v3r = new(w3r), v3i = new(w3i);

                    for (; q < s; q += Vector<T>.Count)
                    {
                        Vector<T> a0r = new(xr[(i0 + q)..]), a0i = new(xi[(i0 + q)..]);
                        Vector<T> a1r = new(xr[(i1 + q)..]), a1i = new(xi[(i1 + q)..]);
                        Vector<T> a2r = new(xr[(i2 + q)..]), a2i = new(xi[(i2 + q)..]);
                        Vector<T> a3r = new(xr[(i3 + q)..]), a3i = new(xi[(i3 + q)..]);
                        Vector<T> t0r = a0r + a2r, t0i = a0i + a2i, t1r = a0r - a2r, t1i = a0i - a2i;
                        Vector<T> t2r = a1r + a3r, t2i = a1i + a3i, t3r = a1r - a3r, t3i = a1i - a3i;
                        (t0r + t2r).CopyTo(yr[(o0 + q)..]);
                        (t0i + t2i).CopyTo(yi[(o0 + q)..]);
                        Vector<T> b1r = t1r + t3i, b1i = t1i - t3r, b2r = t0r - t2r, b2i = t0i - t2i, b3r = t1r - t3i, b3i = t1i + t3r;
                        ((b1r * v1r) - (b1i * v1i)).CopyTo(yr[(o1 + q)..]);
                        ((b1r * v1i) + (b1i * v1r)).CopyTo(yi[(o1 + q)..]);
                        ((b2r * v2r) - (b2i * v2i)).CopyTo(yr[(o2 + q)..]);
                        ((b2r * v2i) + (b2i * v2r)).CopyTo(yi[(o2 + q)..]);
                        ((b3r * v3r) - (b3i * v3i)).CopyTo(yr[(o3 + q)..]);
                        ((b3r * v3i) + (b3i * v3r)).CopyTo(yi[(o3 + q)..]);
                    }
                }

                for (; q < s; q++)
                {
                    T a0r = xr[i0 + q], a0i = xi[i0 + q], a1r = xr[i1 + q], a1i = xi[i1 + q];
                    T a2r = xr[i2 + q], a2i = xi[i2 + q], a3r = xr[i3 + q], a3i = xi[i3 + q];
                    T t0r = a0r + a2r, t0i = a0i + a2i, t1r = a0r - a2r, t1i = a0i - a2i;
                    T t2r = a1r + a3r, t2i = a1i + a3i, t3r = a1r - a3r, t3i = a1i - a3i;
                    yr[o0 + q] = t0r + t2r;
                    yi[o0 + q] = t0i + t2i;
                    T b1r = t1r + t3i, b1i = t1i - t3r, b2r = t0r - t2r, b2i = t0i - t2i, b3r = t1r - t3i, b3i = t1i + t3r;
                    yr[o1 + q] = (b1r * w1r) - (b1i * w1i);
                    yi[o1 + q] = (b1r * w1i) + (b1i * w1r);
                    yr[o2 + q] = (b2r * w2r) - (b2i * w2i);
                    yi[o2 + q] = (b2r * w2i) + (b2i * w2r);
                    yr[o3 + q] = (b3r * w3r) - (b3i * w3i);
                    yi[o3 + q] = (b3r * w3i) + (b3i * w3r);
                }
            }
        }

        private void Radix3(Span<T> xr, Span<T> xi, Span<T> yr, Span<T> yi, int s)
        {
            int m = Groups;
            T c = _c1, sn = _s1;

            for (int p = 0; p < m; p++)
            {
                int t = p * 2;
                T w1r = _twRe[t], w1i = _twIm[t], w2r = _twRe[t + 1], w2i = _twIm[t + 1];
                int i0 = s * p, i1 = s * (p + m), i2 = s * (p + (2 * m)), o0 = s * 3 * p, o1 = o0 + s, o2 = o1 + s;

                for (int q = 0; q < s; q++)
                {
                    T a0r = xr[i0 + q], a0i = xi[i0 + q];
                    T sr = xr[i1 + q] + xr[i2 + q], si = xi[i1 + q] + xi[i2 + q];
                    T dr = xr[i1 + q] - xr[i2 + q], di = xi[i1 + q] - xi[i2 + q];
                    yr[o0 + q] = a0r + sr;
                    yi[o0 + q] = a0i + si;
                    T mr = a0r + (c * sr), mi = a0i + (c * si);
                    T nr = sn * di, ni = -(sn * dr);
                    T b1r = mr + nr, b1i = mi + ni, b2r = mr - nr, b2i = mi - ni;
                    yr[o1 + q] = (b1r * w1r) - (b1i * w1i);
                    yi[o1 + q] = (b1r * w1i) + (b1i * w1r);
                    yr[o2 + q] = (b2r * w2r) - (b2i * w2i);
                    yi[o2 + q] = (b2r * w2i) + (b2i * w2r);
                }
            }
        }

        private void Radix5(Span<T> xr, Span<T> xi, Span<T> yr, Span<T> yi, int s)
        {
            int m = Groups;
            T c1 = _c1, c2 = _c2, s1 = _s1, s2 = _s2;
            Span<T> br = stackalloc T[5];
            Span<T> bi = stackalloc T[5];

            for (int p = 0; p < m; p++)
            {
                int t = p * 4, o = s * 5 * p;

                for (int q = 0; q < s; q++)
                {
                    int i0 = q + (s * p), st = s * m;
                    T a0r = xr[i0], a0i = xi[i0];
                    T t1r = xr[i0 + st] + xr[i0 + (4 * st)], t1i = xi[i0 + st] + xi[i0 + (4 * st)];
                    T d1r = xr[i0 + st] - xr[i0 + (4 * st)], d1i = xi[i0 + st] - xi[i0 + (4 * st)];
                    T t2r = xr[i0 + (2 * st)] + xr[i0 + (3 * st)], t2i = xi[i0 + (2 * st)] + xi[i0 + (3 * st)];
                    T d2r = xr[i0 + (2 * st)] - xr[i0 + (3 * st)], d2i = xi[i0 + (2 * st)] - xi[i0 + (3 * st)];
                    br[0] = a0r + t1r + t2r;
                    bi[0] = a0i + t1i + t2i;
                    T m1r = a0r + (c1 * t1r) + (c2 * t2r), m1i = a0i + (c1 * t1i) + (c2 * t2i);
                    T m2r = a0r + (c2 * t1r) + (c1 * t2r), m2i = a0i + (c2 * t1i) + (c1 * t2i);
                    // n = −i·(…): (u + iv)·(−i) = v − iu
                    T u1r = (s1 * d1r) + (s2 * d2r), u1i = (s1 * d1i) + (s2 * d2i);
                    T u2r = (s2 * d1r) - (s1 * d2r), u2i = (s2 * d1i) - (s1 * d2i);
                    br[1] = m1r + u1i; bi[1] = m1i - u1r;
                    br[4] = m1r - u1i; bi[4] = m1i + u1r;
                    br[2] = m2r + u2i; bi[2] = m2i - u2r;
                    br[3] = m2r - u2i; bi[3] = m2i + u2r;
                    yr[o + q] = br[0];
                    yi[o + q] = bi[0];

                    for (int k = 1; k < 5; k++)
                    {
                        T wr = _twRe[t + k - 1], wi = _twIm[t + k - 1];
                        yr[o + (k * s) + q] = (br[k] * wr) - (bi[k] * wi);
                        yi[o + (k * s) + q] = (br[k] * wi) + (bi[k] * wr);
                    }
                }
            }
        }

        private void RadixGeneric(Span<T> xr, Span<T> xi, Span<T> yr, Span<T> yi, int s)
        {
            int r = Radix, m = Groups;
            T[] dr = _dftRe!, di = _dftIm!;
            T[] arPool = ArrayPool<T>.Shared.Rent(2 * r);

            try
            {
                Span<T> ar = arPool.AsSpan(0, r), ai = arPool.AsSpan(r, r);

                for (int p = 0; p < m; p++)
                {
                    int t = p * (r - 1), o = s * r * p;

                    for (int q = 0; q < s; q++)
                    {
                        for (int j = 0; j < r; j++)
                        {
                            int idx = q + (s * (p + (j * m)));
                            ar[j] = xr[idx];
                            ai[j] = xi[idx];
                        }

                        for (int k = 0; k < r; k++)
                        {
                            T sr = T.Zero, si = T.Zero;
                            int e = 0;

                            for (int j = 0; j < r; j++)
                            {
                                sr += (ar[j] * dr[e]) - (ai[j] * di[e]);
                                si += (ar[j] * di[e]) + (ai[j] * dr[e]);
                                e += k;
                                if (e >= r) e -= r;
                            }

                            if (k == 0)
                            {
                                yr[o + q] = sr;
                                yi[o + q] = si;
                            }
                            else
                            {
                                T wr = _twRe[t + k - 1], wi = _twIm[t + k - 1];
                                yr[o + (k * s) + q] = (sr * wr) - (si * wi);
                                yi[o + (k * s) + q] = (sr * wi) + (si * wr);
                            }
                        }
                    }
                }
            }
            finally
            {
                ArrayPool<T>.Shared.Return(arPool);
            }
        }
    }
}
