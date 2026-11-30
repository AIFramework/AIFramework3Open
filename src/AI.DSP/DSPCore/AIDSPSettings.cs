using AI.DataStructs.WithComplexElements;
using AI.SignalProcessing;
using System;

namespace AI.DSP.DSPCore;

/// <summary>
/// Глобальные настройки DSP-модуля
/// </summary>
[Serializable]
public static class AIDSPSettings
{
    /// <summary>
    /// Базовая функция БПФ: прямое (true) или обратное без деления на n (false) — <see cref="Fourier"/>.
    /// </summary>
    /// <remarks>
    /// Подмена ядра больше не поддерживается: ДПФ во фреймворке одно, и подменённое ядро молча обходилось бы
    /// всеми потребителями, перешедшими на <see cref="Fourier"/>. Присваивание бросает <see cref="NotSupportedException"/>.
    /// </remarks>
    [Obsolete("БПФ — AI.SignalProcessing.Fourier; подмена ядра не поддерживается.")]
    public static Func<ComplexVector, bool, ComplexVector> FFTCore
    {
        get => (input, canonic) => canonic ? Fourier.Forward(input) : Fourier.Inverse(input) * input.Count;
        set => throw new NotSupportedException(
            "Подмена ядра БПФ не поддерживается: все потребители считают ДПФ через AI.SignalProcessing.Fourier.");
    }
}
