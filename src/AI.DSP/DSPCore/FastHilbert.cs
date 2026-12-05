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
    /// I/Q компоненты квадратурной демодуляцией: перенос на нуль частоты f0 и ФНЧ Баттерворта 5-го порядка со срезом f0
    /// с нулевой фазой — канон <see cref="IirDesign"/> и <see cref="SecondOrderSections.FilterZeroPhase"/>
    /// (как scipy.signal.butter + sosfiltfilt).
    /// </summary>
    /// <exception cref="ArgumentException">Несущая не ниже частоты Найквиста.</exception>
    private static Tuple<Vector, Vector> ComputeIQ(Vector st, double fd, double f0)
    {
        double _2pi = Math.PI * 2;
        SecondOrderSections lowPass = IirDesign.Design(IirFamily.Butterworth, IirBandType.LowPass, 5, fd, new Vector(f0)).Sections;

        Vector cos = new Vector(st.Count);
        Vector sin = new Vector(st.Count);

        for (int i = 0; i < st.Count; i++)
        {
            double arg = _2pi * f0 * (i / fd);
            cos[i] = st[i] * Math.Cos(arg);
            sin[i] = st[i] * Math.Sin(arg);
        }

        cos = lowPass.FilterZeroPhase(cos);
        sin = lowPass.FilterZeroPhase(sin);

        return new Tuple<Vector, Vector>(cos, sin);
    }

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
}
