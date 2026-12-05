using System;

namespace AI.BackEnds.DSP.NWaves.Filters.Fda
{
    /// <summary>
    /// Равноволновый КИХ-фильтр по алгоритму Ремеза — адаптер на канон <see cref="AI.DSP.FIR.Remez"/>.
    /// </summary>
    [Obsolete("Используйте AI.DSP.FIR.Remez (реестр № 63).")]
    [Serializable]
    public class Remez(int order, double[] freqs, double[] desired, double[] weights, int gridDensity = 16)
        : AI.DSP.FIR.Remez(order, freqs, desired, weights, gridDensity);
}
