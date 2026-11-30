using AI.DataStructs.Algebraic;
using AI.SignalProcessing;
using System;

namespace AI.DSP.DSPCore;

/// <summary>
/// Оконные функции для БПФ (симметричные). Адаптеры над <see cref="WindowFunctions"/> — единственной реализацией.
/// </summary>
[Serializable]
public static class WindowForFFT
{
    /// <summary>
    /// Окно Ханна (Хеннинга) (-31 дб), симметричное
    /// </summary>
    /// <param name="windowSize">Размер окна</param>
    [Obsolete("Используйте AI.SignalProcessing.WindowFunctions.Hann (periodic: true — для спектрального анализа).")]
    public static Vector HannWindow(int windowSize) => WindowFunctions.Hann(Math.Max(windowSize, 0));

    /// <summary>
    /// Окно Хэмминга (-42 дб), симметричное
    /// </summary>
    /// <param name="windowSize">Размер окна</param>
    [Obsolete("Используйте AI.SignalProcessing.WindowFunctions.Hamming (periodic: true — для спектрального анализа).")]
    public static Vector HammingWindow(int windowSize) => WindowFunctions.Hamming(Math.Max(windowSize, 0));

    /// <summary>
    /// Прямоугольное окно (-13 дб)
    /// </summary>
    /// <param name="windowSize">Размер окна</param>
    [Obsolete("Используйте AI.SignalProcessing.WindowFunctions.Rectangular.")]
    public static Vector RectWindow(int windowSize) => WindowFunctions.Rectangular(windowSize);

    /// <summary>
    /// Окно Блэкмана (-58 дб), симметричное
    /// </summary>
    /// <param name="windowSize">Размер окна</param>
    [Obsolete("Используйте AI.SignalProcessing.WindowFunctions.Blackman (periodic: true — для спектрального анализа).")]
    public static Vector BlackmanWindow(int windowSize) => WindowFunctions.Blackman(Math.Max(windowSize, 0));
}
