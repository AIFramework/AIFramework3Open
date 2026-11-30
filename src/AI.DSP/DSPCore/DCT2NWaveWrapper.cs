using AI.DataStructs.Algebraic;
using AI.SignalProcessing;
using System;

namespace AI.DSP.DSPCore;

/// <summary>
/// Обертка для ДКП-2. Адаптер над <see cref="Dct"/> — единственной реализацией (double, любая длина за O(n log n)).
/// </summary>
[Serializable]
public class DCT2NWaveWrapper
{
    /// <summary>
    /// Число отсчетов ДКП
    /// </summary>
    public int Count { get; private set; }

    /// <summary>
    /// Быстрая реализация — всегда (ДКП через ДПФ любой длины)
    /// </summary>
    public bool IsFast => true;

    /// <summary>
    /// Обертка для ДКП-2
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Dct.")]
    public DCT2NWaveWrapper(int countElements)
    {
        Count = countElements;
    }

    /// <summary>
    /// Прямое преобразование (как scipy.fft.dct, norm=None)
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Dct.Forward.")]
    public Vector DirectDCT(Vector st) => new Vector(Dct.Forward(st.ToArray()));

    /// <summary>
    /// Прямое ортонормированное преобразование (norm="ortho")
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Dct.Forward(x, orthonormal: true).")]
    public Vector DirectDCTNorm(Vector st) => new Vector(Dct.Forward(st.ToArray(), orthonormal: true));

    /// <summary>
    /// Обратное без нормировки (ДКП-III, = 2N · idct)
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Dct.Inverse.")]
    public Vector InversDCT(Vector dct) => new Vector(Dct.ForwardType3(dct.ToArray()));
}
