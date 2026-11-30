using AI.DataStructs.Algebraic;
using AI.DSP.Multirate;
using System;

namespace AI.DSP;

/// <summary>
/// Методы расширения для ЦОС
/// </summary>
public static class ExDSP
{
    /// <summary>
    /// Децимация в n раз с подавлением наложения: полифазный ресемплер Multirate (ФНЧ Кайзера, затухание 80 дБ,
    /// полоса до 0,4 новой частоты дискретизации), задержка фильтра скомпенсирована; длина ⌊N/n⌋.
    /// </summary>
    /// <param name="vector">Сигнал</param>
    /// <param name="n">Коэффициент прореживания</param>
    [Obsolete("Используйте AI.DSP.Multirate.ResamplerDesign.Standard(n, 1, band).ProcessBlock(signal).")]
    public static Vector Decimation(this Vector vector, int n) =>
        n == 1 ? vector.Clone() : ResamplerDesign.Standard(n, 1, 0.4).ProcessBlock(vector);
}
