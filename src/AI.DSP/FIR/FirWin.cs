using System;
using System.Collections.Generic;
using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using AI.SignalProcessing;

namespace AI.DSP.FIR;

/// <summary>
/// КИХ-фильтр методом окна (оконный sinc) — как <c>scipy.signal.firwin</c>: ФНЧ, ФВЧ, полосовой, режекторный и
/// многополосный по списку частот среза. Окно берется из канона <see cref="WindowFunctions"/> (симметричное).
/// </summary>
/// <remarks>
/// Идеальная характеристика — сумма полос <c>[left, right]</c>: <c>h[m] = Σ right·sinc(right·m) − left·sinc(left·m)</c>,
/// <c>m = n − (N − 1)/2</c>, частоты в долях Найквиста. Нормировка (scale) делает коэффициент передачи равным 1 в центре
/// первой полосы пропускания: на нуле, если она начинается с нуля, на Найквисте, если кончается им, иначе посередине.
/// </remarks>
public static class FirWin
{
    /// <summary>
    /// Коэффициенты КИХ-фильтра методом окна.
    /// </summary>
    /// <param name="numtaps">Число коэффициентов. Нечетное, если полоса пропускания доходит до Найквиста.</param>
    /// <param name="cutoff">Частоты среза по возрастанию, строго между 0 и fs/2.</param>
    /// <param name="window">Окно длины <paramref name="numtaps"/> (например, <see cref="WindowFunctions.Hamming"/>).</param>
    /// <param name="passZero">Нулевая частота в полосе пропускания (ФНЧ, режекторный); иначе — в полосе задерживания.</param>
    /// <param name="scale">Нормировать коэффициент передачи в центре первой полосы пропускания на 1.</param>
    /// <param name="fs">Частота дискретизации; по умолчанию 2 — частоты в долях Найквиста, как в scipy.</param>
    /// <exception cref="ArgumentException">Частоты вне (0, fs/2) или не по возрастанию, окно другой длины, четное число
    /// коэффициентов при полосе пропускания у Найквиста.</exception>
    public static Vector Design(int numtaps, IReadOnlyList<double> cutoff, double[] window, bool passZero = true, bool scale = true, double fs = 2.0)
    {
        ArgumentNullException.ThrowIfNull(cutoff);
        ArgumentNullException.ThrowIfNull(window);
        if (numtaps < 1)
            throw new ArgumentOutOfRangeException(nameof(numtaps), numtaps, "Нужен хотя бы один коэффициент.");
        if (window.Length != numtaps)
            throw new ArgumentException($"Длина окна {window.Length} не равна числу коэффициентов {numtaps}.", nameof(window));
        if (cutoff.Count == 0)
            throw new ArgumentException("Нужна хотя бы одна частота среза.", nameof(cutoff));
        if (!(fs > 0))
            throw new ArgumentOutOfRangeException(nameof(fs), fs, "Частота дискретизации должна быть положительной.");

        double nyquist = fs / 2;
        var edges = new List<double>(cutoff.Count + 2);
        if (passZero)
            edges.Add(0);
        for (int i = 0; i < cutoff.Count; i++)
        {
            double f = cutoff[i] / nyquist;
            if (!(f > 0 && f < 1))
                throw new ArgumentException($"Частота среза {cutoff[i]} должна быть строго между 0 и {nyquist}.", nameof(cutoff));
            if (i > 0 && !(cutoff[i] > cutoff[i - 1]))
                throw new ArgumentException("Частоты среза должны строго возрастать.", nameof(cutoff));
            edges.Add(f);
        }

        bool passNyquist = (cutoff.Count % 2 == 1) ^ passZero;
        if (passNyquist)
        {
            if (numtaps % 2 == 0)
                throw new ArgumentException("Полоса пропускания доходит до Найквиста — нужно нечетное число коэффициентов.", nameof(numtaps));
            edges.Add(1);
        }

        double alpha = 0.5 * (numtaps - 1);
        var h = new double[numtaps];
        for (int n = 0; n < numtaps; n++)
        {
            double m = n - alpha;
            double sum = 0;
            for (int b = 0; b < edges.Count; b += 2)
                sum += (edges[b + 1] * SpecialFunctions.Sinc(edges[b + 1] * m)) - (edges[b] * SpecialFunctions.Sinc(edges[b] * m));
            h[n] = sum * window[n];
        }

        if (scale)
        {
            double left = edges[0], right = edges[1];
            double frequency = left == 0 ? 0 : right == 1 ? 1 : 0.5 * (left + right);
            double gain = 0;
            for (int n = 0; n < numtaps; n++)
                gain += h[n] * Math.Cos(Math.PI * (n - alpha) * frequency);
            for (int n = 0; n < numtaps; n++)
                h[n] /= gain;
        }

        return new Vector(h);
    }

    /// <summary>
    /// Коэффициенты КИХ-фильтра методом окна с окном по имени (<see cref="WindowFunctions.ByName"/>, симметричное).
    /// </summary>
    /// <param name="numtaps">Число коэффициентов.</param>
    /// <param name="cutoff">Частоты среза по возрастанию, строго между 0 и fs/2.</param>
    /// <param name="window">Имя окна; по умолчанию hamming. Хэмминг канона — «оптимальный» (α = 0,53836), в scipy — 0,54:
    /// для совпадения со scipy передайте окно <see cref="WindowFunctions.GeneralHamming"/> с α = 0,54.</param>
    /// <param name="passZero">Нулевая частота в полосе пропускания.</param>
    /// <param name="scale">Нормировать коэффициент передачи в центре первой полосы пропускания на 1.</param>
    /// <param name="fs">Частота дискретизации; по умолчанию 2 — частоты в долях Найквиста.</param>
    public static Vector Design(int numtaps, IReadOnlyList<double> cutoff, string window = "hamming", bool passZero = true, bool scale = true, double fs = 2.0) =>
        Design(numtaps, cutoff, WindowFunctions.ByName(window, numtaps), passZero, scale, fs);
}
