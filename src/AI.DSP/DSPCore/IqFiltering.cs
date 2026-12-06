namespace AI.DSP.DSPCore;

/// <summary>
/// Режим ФНЧ квадратурной демодуляции <see cref="FastHilbert.IQ(AI.DataStructs.Algebraic.Vector, double, double, int, double, IqFiltering)"/>.
/// </summary>
public enum IqFiltering
{
    /// <summary>Нулевая фаза: фильтр вперед и назад по всему блоку, без задержки (scipy sosfiltfilt).</summary>
    ZeroPhase = 0,

    /// <summary>Причинный фильтр: отсчет зависит только от прошлых, как в потоковом приемнике; есть групповая задержка (scipy sosfilt).</summary>
    Causal = 1,
}
