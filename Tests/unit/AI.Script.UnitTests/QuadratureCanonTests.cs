using System;
using System.Numerics;
using AI.DataStructs.Algebraic;
using AI.DataStructs.WithComplexElements;
using AI.DSP.DSPCore;
using AI.SignalLab.Modulation.Demodulation;
using Vector = AI.DataStructs.Algebraic.Vector;
using Xunit;

namespace AI.Script.UnitTests;

/// <summary>
/// Квадратурный приемник SignalLabs с ФНЧ Баттерворта (и <c>siglab.quadrature</c> поверх него) — причинный режим канона
/// <see cref="FastHilbert.IQ(Vector, double, double, int, double, IqFiltering)"/>, а не своя копия смесителя и фильтра.
/// Совпадение с scipy проверяет <c>IqDemodGoldenTests.CausalIq_MatchesScipySosfilt</c>.
/// </summary>
public sealed class QuadratureCanonTests
{
    [Fact]
    public void ButterworthReceiver_IsCausalModeOfTheCanon()
    {
        const double fs = 48000, carrier = 2000, cutoff = 400;
        var signal = new Vector(960);
        for (int k = 0; k < signal.Count; k++)
            signal[k] = (1 + 0.3 * Math.Cos(2 * Math.PI * 50 * k / fs)) * Math.Cos(2 * Math.PI * carrier * k / fs + 0.4);

        ComplexVector receiver = new QudratureDemodulation(carrier, fs, cutoff).GetIQComponents(signal);
        Tuple<Vector, Vector> canon = FastHilbert.IQ(signal, fs, carrier, 7, cutoff, IqFiltering.Causal);

        for (int k = 0; k < signal.Count; k++)
            Assert.Equal(new Complex(canon.Item1[k], canon.Item2[k]), receiver[k]);
    }

    /// <summary>Блок обрабатывается с нулевого состояния: второй вызов дает то же, что первый.</summary>
    [Fact]
    public void ButterworthReceiver_EachCallStartsFromRest()
    {
        var signal = new Vector(200);
        for (int k = 0; k < signal.Count; k++)
            signal[k] = Math.Cos(2 * Math.PI * 1000 * k / 16000.0);
        var receiver = new QudratureDemodulation(1000, 16000);

        ComplexVector first = receiver.GetIQComponents(signal);
        ComplexVector second = receiver.GetIQComponents(signal);

        for (int k = 0; k < signal.Count; k++)
            Assert.Equal(first[k], second[k]);
    }
}
