using System;
using AI.HighLevelFunctions;

namespace AI.SignalProcessing;

/// <summary>
/// Оконные функции — единственная реализация во фреймворке (определения scipy.signal.windows).
/// </summary>
/// <remarks>
/// <para>
/// У каждого окна есть параметр <c>periodic</c>. Симметричное окно (по умолчанию, как <c>sym=True</c>
/// в scipy) нужно для синтеза фильтров: КИХ методом окна, окно Кайзера. Периодическое (<c>sym=False</c>,
/// как <c>scipy.signal.get_window</c>) — для спектрального анализа: Уэлч, STFT, спектрограмма. Периодическое
/// окно длины n — это симметричное окно длины n + 1 без последнего отсчёта: у него точный период n,
/// и сумма сдвинутых на половину окон Ханна постоянна.
/// </para>
/// <para>
/// Хэмминг — с «оптимальными» коэффициентами 0,53836 / 0,46164 (минимум первого бокового лепестка,
/// scipy <c>general_hamming(α = 0.53836)</c>); классическое 0,54 / 0,46 даёт <see cref="GeneralHamming"/>.
/// Длина 0 — пустое окно, длина 1 — единица.
/// </para>
/// </remarks>
public static class WindowFunctions
{
    /// <summary>Коэффициент α «оптимального» окна Хэмминга.</summary>
    public const double HammingAlpha = 0.53836;

    private static readonly double[] s_blackman = [0.42, 0.50, 0.08];

    private static readonly double[] s_flatTop = [0.21557895, 0.41663158, 0.277263158, 0.083578947, 0.006947368];

    /// <summary>Прямоугольное окно (боковой лепесток −13 дБ).</summary>
    /// <param name="length">Длина окна</param>
    public static double[] Rectangular(int length)
    {
        CheckLength(length);
        double[] w = new double[length];
        Array.Fill(w, 1.0);
        return w;
    }

    /// <summary>Окно Ханна (−31 дБ), scipy <c>hann</c>.</summary>
    /// <param name="length">Длина окна</param>
    /// <param name="periodic">Периодическое (для спектрального анализа) вместо симметричного</param>
    public static double[] Hann(int length, bool periodic = false) => GeneralCosine(length, [0.5, 0.5], periodic);

    /// <summary>Окно Хэмминга с «оптимальными» коэффициентами 0,53836 / 0,46164 (−43 дБ).</summary>
    /// <param name="length">Длина окна</param>
    /// <param name="periodic">Периодическое (для спектрального анализа) вместо симметричного</param>
    public static double[] Hamming(int length, bool periodic = false) => GeneralHamming(length, HammingAlpha, periodic);

    /// <summary>Обобщённое окно Хэмминга <c>α − (1 − α)·cos(2πk/(n − 1))</c>, scipy <c>general_hamming</c>.</summary>
    /// <param name="length">Длина окна</param>
    /// <param name="alpha">Коэффициент α (0,5 — Ханн, 0,54 — классический Хэмминг)</param>
    /// <param name="periodic">Периодическое (для спектрального анализа) вместо симметричного</param>
    public static double[] GeneralHamming(int length, double alpha, bool periodic = false) =>
        GeneralCosine(length, [alpha, 1 - alpha], periodic);

    /// <summary>Окно Блэкмана 0,42 / 0,5 / 0,08 (−58 дБ), scipy <c>blackman</c>.</summary>
    /// <param name="length">Длина окна</param>
    /// <param name="periodic">Периодическое (для спектрального анализа) вместо симметричного</param>
    public static double[] Blackman(int length, bool periodic = false) => GeneralCosine(length, s_blackman, periodic);

    /// <summary>Окно с плоской вершиной (для измерения амплитуды), коэффициенты scipy <c>flattop</c>.</summary>
    /// <param name="length">Длина окна</param>
    /// <param name="periodic">Периодическое (для спектрального анализа) вместо симметричного</param>
    public static double[] FlatTop(int length, bool periodic = false) => GeneralCosine(length, s_flatTop, periodic);

    /// <summary>
    /// Сумма косинусов <c>Σ (−1)^j·a_j·cos(2πjk/(n − 1))</c>, scipy <c>general_cosine</c>: общая форма окон
    /// Ханна, Хэмминга, Блэкмана и плоской вершины.
    /// </summary>
    /// <param name="length">Длина окна</param>
    /// <param name="coefficients">Коэффициенты a₀, a₁, …</param>
    /// <param name="periodic">Периодическое (для спектрального анализа) вместо симметричного</param>
    public static double[] GeneralCosine(int length, ReadOnlySpan<double> coefficients, bool periodic = false)
    {
        CheckLength(length);
        double[] a = coefficients.ToArray();

        return Build(length, periodic, (k, m) =>
        {
            double theta = 2 * Math.PI * k / (m - 1);
            double sum = 0;

            for (int j = 0; j < a.Length; j++)
                sum += ((j & 1) == 0 ? a[j] : -a[j]) * Math.Cos(j * theta);

            return sum;
        });
    }

    /// <summary>Треугольное окно без нулей на краях, scipy <c>triang</c>.</summary>
    /// <param name="length">Длина окна</param>
    /// <param name="periodic">Периодическое (для спектрального анализа) вместо симметричного</param>
    public static double[] Triangular(int length, bool periodic = false)
    {
        CheckLength(length);

        return Build(length, periodic, (k, m) =>
        {
            double half = m % 2 == 0 ? m / 2.0 : (m + 1) / 2.0;
            return 1 - (Math.Abs(k - ((m - 1) / 2.0)) / half);
        });
    }

    /// <summary>Окно Гаусса <c>exp(−(k − (n − 1)/2)² / 2σ²)</c>, scipy <c>gaussian</c>.</summary>
    /// <param name="length">Длина окна</param>
    /// <param name="std">Стандартное отклонение σ в отсчётах</param>
    /// <param name="periodic">Периодическое (для спектрального анализа) вместо симметричного</param>
    public static double[] Gaussian(int length, double std, bool periodic = false)
    {
        CheckLength(length);
        Require.Positive(std, nameof(std));

        return Build(length, periodic, (k, m) =>
        {
            double t = (k - ((m - 1) / 2.0)) / std;
            return Math.Exp(-0.5 * t * t);
        });
    }

    /// <summary>Окно Кайзера <c>I₀(β·√(1 − r²)) / I₀(β)</c>, scipy <c>kaiser</c>.</summary>
    /// <param name="length">Длина окна</param>
    /// <param name="beta">Параметр β (затухание боковых лепестков)</param>
    /// <param name="periodic">Периодическое (для спектрального анализа) вместо симметричного</param>
    public static double[] Kaiser(int length, double beta, bool periodic = false)
    {
        CheckLength(length);
        Require.NonNegative(beta, nameof(beta));
        double i0Beta = SpecialFunctions.BesselI0(beta);

        return Build(length, periodic, (k, m) =>
        {
            double r = (2.0 * k / (m - 1)) - 1;
            return SpecialFunctions.BesselI0(beta * Math.Sqrt(Math.Max(0, 1 - (r * r)))) / i0Beta;
        });
    }

    /// <summary>
    /// Окно Кайзера — Бесселя производное (для MDCT), scipy <c>kaiser_bessel_derived</c>: только чётная длина,
    /// только симметричное.
    /// </summary>
    /// <param name="length">Длина окна (чётная)</param>
    /// <param name="beta">Параметр β окна Кайзера</param>
    public static double[] KaiserBesselDerived(int length, double beta)
    {
        CheckLength(length);

        if (length % 2 != 0)
            throw new ArgumentException("Окно Кайзера — Бесселя производное определено только для чётной длины.", nameof(length));

        double[] w = new double[length];
        if (length == 0) return w;

        double[] kaiser = Kaiser((length / 2) + 1, beta);
        double total = 0;

        foreach (double v in kaiser) total += v;

        double sum = 0;

        for (int k = 0; k < length / 2; k++)
        {
            sum += kaiser[k];
            w[k] = Math.Sqrt(sum / total);
            w[length - 1 - k] = w[k];
        }

        return w;
    }

    /// <summary>
    /// Окно Тьюки (косинусные края, плоская середина), scipy <c>tukey</c>: α — доля окна под косинусными краями
    /// (0 — прямоугольное, 1 — Ханн). По умолчанию scipy <c>spectrogram</c> берёт α = 0,25.
    /// </summary>
    /// <param name="length">Длина окна</param>
    /// <param name="alpha">Доля косинусных краёв, 0…1</param>
    /// <param name="periodic">Периодическое (для спектрального анализа) вместо симметричного</param>
    public static double[] Tukey(int length, double alpha = 0.5, bool periodic = false)
    {
        CheckLength(length);
        Require.InRange(alpha, 0, 1, nameof(alpha));

        if (alpha == 0) return Rectangular(length);

        if (alpha == 1) return Hann(length, periodic);

        return Build(length, periodic, (k, m) =>
        {
            int width = (int)Math.Floor(alpha * (m - 1) / 2.0);

            if (k <= width) return 0.5 * (1 + Math.Cos(Math.PI * (-1 + (2.0 * k / alpha / (m - 1)))));

            if (k >= m - width - 1) return 0.5 * (1 + Math.Cos(Math.PI * ((-2.0 / alpha) + 1 + (2.0 * k / alpha / (m - 1)))));

            return 1;
        });
    }

    /// <summary>Окно Бартлетта — Ханна, scipy <c>barthann</c>.</summary>
    /// <param name="length">Длина окна</param>
    /// <param name="periodic">Периодическое (для спектрального анализа) вместо симметричного</param>
    public static double[] BartlettHann(int length, bool periodic = false)
    {
        CheckLength(length);

        return Build(length, periodic, (k, m) =>
        {
            double fac = ((double)k / (m - 1)) - 0.5;
            return 0.62 - (0.48 * Math.Abs(fac)) + (0.38 * Math.Cos(2 * Math.PI * fac));
        });
    }

    /// <summary>Окно Ланцоша <c>sinc(2k/(n − 1) − 1)</c>, scipy <c>lanczos</c>.</summary>
    /// <param name="length">Длина окна</param>
    /// <param name="periodic">Периодическое (для спектрального анализа) вместо симметричного</param>
    public static double[] Lanczos(int length, bool periodic = false)
    {
        CheckLength(length);

        return Build(length, periodic, (k, m) =>
        {
            double x = Math.PI * ((2.0 * k / (m - 1)) - 1);
            return x == 0 ? 1 : Math.Sin(x) / x;
        });
    }

    /// <summary>Степень синуса <c>sin(πk/(n − 1))^α</c> (α = 1 — синусное окно, α = 2 — Ханн).</summary>
    /// <param name="length">Длина окна</param>
    /// <param name="alpha">Показатель степени</param>
    /// <param name="periodic">Периодическое (для спектрального анализа) вместо симметричного</param>
    public static double[] PowerOfSine(int length, double alpha, bool periodic = false)
    {
        CheckLength(length);
        Require.Positive(alpha, nameof(alpha));

        return Build(length, periodic, (k, m) => Math.Pow(Math.Abs(Math.Sin(Math.PI * k / (m - 1))), alpha));
    }

    /// <summary>
    /// Окно по имени: rect (rectangular, boxcar), hann, hamming, blackman, flattop, triangular (triang),
    /// bartlett_hann (barthann), lanczos.
    /// </summary>
    /// <param name="name">Имя окна (регистр не важен)</param>
    /// <param name="length">Длина окна</param>
    /// <param name="periodic">Периодическое (для спектрального анализа) вместо симметричного</param>
    public static double[] ByName(string name, int length, bool periodic = false) =>
        (name ?? throw new ArgumentNullException(nameof(name))).Trim().ToLowerInvariant() switch
        {
            "rect" or "rectangular" or "boxcar" => Rectangular(length),
            "hann" or "hanning" => Hann(length, periodic),
            "hamming" => Hamming(length, periodic),
            "blackman" => Blackman(length, periodic),
            "flattop" or "flat_top" => FlatTop(length, periodic),
            "triangular" or "triang" => Triangular(length, periodic),
            "bartlett_hann" or "barthann" => BartlettHann(length, periodic),
            "lanczos" => Lanczos(length, periodic),
            _ => throw new ArgumentException(
                $"Неизвестное окно «{name}». Доступны: rect, hann, hamming, blackman, flattop, triangular, bartlett_hann, lanczos.",
                nameof(name)),
        };

    /// <summary>
    /// Симметричное окно длины m (m = n или n + 1 для периодического) по формуле f(k, m), обрезанное до n.
    /// </summary>
    private static double[] Build(int length, bool periodic, Func<int, int, double> value)
    {
        double[] w = new double[length];
        if (length == 0) return w;

        if (length == 1)
        {
            w[0] = 1;
            return w;
        }

        int m = periodic ? length + 1 : length;

        for (int k = 0; k < length; k++) w[k] = value(k, m);

        return w;
    }

    private static void CheckLength(int length)
    {
        if (length < 0)
            throw new ArgumentOutOfRangeException(nameof(length), "Длина окна не может быть отрицательной.");
    }
}
