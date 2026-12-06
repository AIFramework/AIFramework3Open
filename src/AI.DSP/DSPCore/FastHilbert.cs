using AI.DataStructs.WithComplexElements;
using AI.DSP.IIR;
using AI.HighLevelFunctions;
using System;
using System.Numerics;
using Vector = AI.DataStructs.Algebraic.Vector;
using AI.SignalProcessing;

namespace AI.DSP.DSPCore;

/// <summary>
/// Преобразование Гильберта и квадратурная обработка сигналов
/// </summary>
public static class FastHilbert
{
    /// <summary>
    /// Сигнал, сопряжённый по Гильберту (честная длина n, как scipy.signal.hilbert)
    /// </summary>
    /// <param name="st">Исходный сигнал</param>
    [Obsolete("Используйте AI.SignalProcessing.Spectral.Hilbert.")]
    public static Vector ConjugateToTheHilbert(Vector st) => Spectral.Hilbert(st.ToArray());

    /// <summary>
    /// Аналитический сигнал (как scipy.signal.hilbert)
    /// </summary>
    /// <param name="st">Входной сигнал</param>
    [Obsolete("Используйте AI.SignalProcessing.Spectral.Analytic.")]
    public static ComplexVector GetAnalSig(Vector st) => new(Spectral.Analytic(st.ToArray()));

    /// <summary>
    /// Огибающая
    /// </summary>
    /// <param name="st">Входной сигнал</param>
    public static Vector Envelope(Vector st)
    {
        return new ComplexVector(Spectral.Analytic(st.ToArray())).MagnitudeVector;
    }

    /// <summary>
    /// Мгновенная фаза
    /// </summary>
    /// <param name="st">Входной сигнал</param>
    public static Vector Phase(Vector st)
    {
        return new ComplexVector(Spectral.Analytic(st.ToArray())).PhaseVector;
    }

    /// <summary>
    /// Мгновенная частота
    /// </summary>
    /// <param name="st">Входной сигнал</param>
    public static Vector Frequency(Vector st)
    {
        return Functions.Diff(new ComplexVector(Spectral.Analytic(st.ToArray())).PhaseVector);
    }

    /// <summary>
    /// I/Q компоненты квадратурной демодуляцией: перенос на нуль частоты f0 и ФНЧ Баттерворта — канон
    /// <see cref="IirDesign"/>; нулевая фаза — <see cref="SecondOrderSections.FilterZeroPhase"/> (scipy sosfiltfilt),
    /// причинный — <see cref="SecondOrderSections.Filter"/> (scipy sosfilt).
    /// </summary>
    /// <exception cref="ArgumentException">Срез не ниже частоты Найквиста.</exception>
    private static Tuple<Vector, Vector> ComputeIQ(Vector st, double fd, double f0, int order, double cutoff, IqFiltering filtering)
    {
        double _2pi = Math.PI * 2;
        SecondOrderSections lowPass = IirDesign.Design(IirFamily.Butterworth, IirBandType.LowPass, order, fd, new Vector(cutoff)).Sections;

        Vector cos = new Vector(st.Count);
        Vector sin = new Vector(st.Count);

        for (int i = 0; i < st.Count; i++)
        {
            double arg = _2pi * f0 * (i / fd);
            cos[i] = st[i] * Math.Cos(arg);
            sin[i] = st[i] * Math.Sin(arg);
        }

        return filtering switch
        {
            IqFiltering.ZeroPhase => new Tuple<Vector, Vector>(lowPass.FilterZeroPhase(cos), lowPass.FilterZeroPhase(sin)),
            IqFiltering.Causal => new Tuple<Vector, Vector>(lowPass.Filter(cos), lowPass.Filter(sin)),
            _ => throw new ArgumentOutOfRangeException(nameof(filtering), filtering, "Неизвестный режим фильтра."),
        };
    }

    /// <summary>I/Q с ФНЧ Баттерворта 5-го порядка со срезом f0, нулевая фаза.</summary>
    private static Tuple<Vector, Vector> ComputeIQ(Vector st, double fd, double f0) => ComputeIQ(st, fd, f0, 5, f0, IqFiltering.ZeroPhase);

    /// <summary>
    /// Выделение огибающей на базе квадратурных составляющих: sqrt(I² + Q²)
    /// </summary>
    /// <param name="st">Входной сигнал</param>
    /// <param name="fd">Частота дискретизации</param>
    /// <param name="f0">Несущая частота</param>
    public static Vector EnvelopeIQ(Vector st, double fd, double f0)
    {
        var iq = ComputeIQ(st, fd, f0);
        Vector cosF = iq.Item1;
        Vector sinF = iq.Item2;
        return ((cosF * cosF) + (sinF * sinF)).Transform(Math.Sqrt);
    }

    /// <summary>
    /// Выделение фазы на базе квадратурных составляющих: atan2(Q, I)
    /// </summary>
    /// <param name="st">Входной сигнал</param>
    /// <param name="fd">Частота дискретизации</param>
    /// <param name="f0">Несущая частота</param>
    public static Vector PhaseIQ(Vector st, double fd, double f0)
    {
        var iq = ComputeIQ(st, fd, f0);
        Vector cosF = iq.Item1;
        Vector sinF = iq.Item2;

        Vector ph = new Vector(st.Count);
        for (int i = 0; i < st.Count; i++)
            ph[i] = Math.Atan2(sinF[i], cosF[i]);

        ph = FunctionsForEachElements.Unwrap(ph);
        return ph;
    }

    /// <summary>
    /// Квадратурные I/Q компоненты сигнала
    /// </summary>
    /// <param name="st">Входной сигнал</param>
    /// <param name="fd">Частота дискретизации</param>
    /// <param name="f0">Несущая частота</param>
    public static Tuple<Vector, Vector> IQ(Vector st, double fd, double f0)
    {
        return ComputeIQ(st, fd, f0);
    }

    /// <summary>
    /// Квадратурные I/Q компоненты с заданным ФНЧ Баттерворта и режимом фильтра.
    /// </summary>
    /// <param name="st">Входной сигнал</param>
    /// <param name="fd">Частота дискретизации</param>
    /// <param name="f0">Несущая частота</param>
    /// <param name="order">Порядок ФНЧ Баттерворта</param>
    /// <param name="cutoff">Частота среза ФНЧ, Гц</param>
    /// <param name="filtering">Нулевая фаза (блок целиком) или причинный фильтр (как потоковый приёмник)</param>
    /// <exception cref="ArgumentException">Срез не ниже частоты Найквиста.</exception>
    public static Tuple<Vector, Vector> IQ(Vector st, double fd, double f0, int order, double cutoff, IqFiltering filtering)
    {
        return ComputeIQ(st, fd, f0, order, cutoff, filtering);
    }
}
