using AI.DSP;
using Xunit;

namespace AIFramework.UnitTests.Dsp;

/// <summary>ExDSP.Decimation после удаления NWaves — полифазный ресемплер Multirate: задержка скомпенсирована, наложение подавлено.</summary>
public sealed class DecimationTests
{
    [Fact]
    public void Decimation_KeepsSlowSineInPlace_AndRemovesAliasingTone()
    {
        const int n = 4000, k = 4;
        var slow = new AI.DataStructs.Algebraic.Vector(n);
        var fast = new AI.DataStructs.Algebraic.Vector(n);
        for (int i = 0; i < n; i++)
        {
            slow[i] = Math.Sin(2 * Math.PI * 0.01 * i);   // 0,04 новой частоты — в полосе
            fast[i] = Math.Sin(2 * Math.PI * 0.2 * i);    // выше новой частоты Найквиста 0,125
        }

#pragma warning disable CS0618 // проверяется прежнее имя
        double[] a = AI.DSP.ExDSP.Decimation(slow, k).ToArray();
        double[] b = AI.DSP.ExDSP.Decimation(fast, k).ToArray();
#pragma warning restore CS0618

        Assert.Equal(n / k, a.Length);

        // Вдали от краёв отсчёт m — исходный отсчёт m·k (без задержки фильтра)
        for (int m = 100; m < 900; m++) Assert.Equal(slow[m * k], a[m], 3);

        Assert.True(b.Skip(100).Take(800).Max(Math.Abs) < 1e-3, "тон выше новой частоты Найквиста подавлен");
    }
}
