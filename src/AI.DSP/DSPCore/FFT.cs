using AI.DataStructs.Algebraic;
using AI.DataStructs.WithComplexElements;
using AI.SignalProcessing;
using System;
using Complex = System.Numerics.Complex;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.DSP.DSPCore;

/// <summary>
/// Быстрое преобразование Фурье. Адаптер над <see cref="Fourier"/> — единственной реализацией ДПФ.
/// </summary>
/// <remarks>
/// Длина преобразования честная: ДПФ длины n, без дополнения нулями до степени двойки (до волны 5 длина
/// округлялась вверх до 2^k, и спектр сигнала длины 1000 был спектром сигнала длины 1024).
/// </remarks>
[Serializable]
public class FFT
{
    /// <summary>
    /// Число отсчетов БПФ
    /// </summary>
    public readonly int SamplesCount;

    /// <summary>
    /// БПФ длины <paramref name="len"/>
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Fourier (план длины кэшируется сам).")]
    public FFT(int len)
    {
        if (len < 0) throw new ArgumentOutOfRangeException(nameof(len), "Длина ДПФ не может быть отрицательной.");

        SamplesCount = len;
    }

    /// <summary>
    /// Базовый статичный метод, для БПФ
    /// </summary>
    /// <param name="input">Данные входа</param>
    /// <param name="canonic">Если true — прямое ДПФ, если false — обратное без деления на n</param>
    [Obsolete("Используйте AI.SignalProcessing.Fourier.Forward / Inverse.")]
    public static ComplexVector BaseStaticFFT(ComplexVector input, bool canonic) =>
        canonic ? Fourier.Forward(input) : Fourier.Inverse(input) * input.Count;

    /// <summary>
    /// Расчет БПФ (вход дополняется нулями или усекается до <see cref="SamplesCount"/>)
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Fourier.Forward(x, n).")]
    public ComplexVector CalcFFT(Vector inp, bool canonic = true) =>
        canonic ? Fourier.Forward(inp, SamplesCount) : Fourier.Inverse(new ComplexVector(inp), SamplesCount) * SamplesCount;

    /// <summary>
    /// Расчет БПФ (перегрузка для Vector)
    /// </summary>
    /// <param name="inp">Входной вектор</param>
    /// <param name="minCount">Длина преобразования, -1 = длина входа</param>
    /// <param name="canonic">Каноническое представление</param>
    [Obsolete("Используйте AI.SignalProcessing.Fourier.ForwardReal(x, n).")]
    public static Complex[] CalcFFT(Vector inp, int minCount = -1, bool canonic = true)
        => CalcFFT(inp.ToArray(), minCount, canonic);

    /// <summary>
    /// Расчет обратного БПФ (перегрузка для Vector)
    /// </summary>
    /// <param name="inp">Входной массив комплексных чисел</param>
    /// <param name="size">Размер выходного вектора (-1 = авто)</param>
    [Obsolete("Используйте AI.SignalProcessing.Fourier.Inverse.")]
    public static Vector CalcIFFTRealVector(Complex[] inp, int size = -1)
        => new Vector(CalcIFFTReal(inp, size));

    /// <summary>
    /// Расчет БПФ
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Fourier.ForwardReal(x, n).")]
    public static Complex[] CalcFFT(double[] inp, int minCount = -1, bool canonic = true)
    {
        int n = minCount < 0 ? inp.Length : minCount;
        return canonic ? Fourier.ForwardReal(inp, n) : Fourier.Inverse(new ComplexVector(inp), n) * n;
    }

    /// <summary>
    /// Действительная часть обратного БПФ, первые <paramref name="size"/> отсчётов
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Fourier.Inverse.")]
    public static double[] CalcIFFTReal(Complex[] inp, int size = -1)
    {
        Complex[] x = Fourier.Inverse(inp);
        double[] result = new double[size < 0 ? x.Length : size];

        for (int i = 0; i < result.Length; i++) result[i] = x[i].Real;

        return result;
    }

    /// <summary>
    /// Действительная часть обратного БПФ
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Fourier.Inverse(x, n).")]
    public Vector RealIFFT(ComplexVector cInp) => Fourier.Inverse(cInp, SamplesCount).RealVector;

    /// <summary>
    /// Действительная часть обратного БПФ (без деления на n)
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Fourier.Inverse(x, n).")]
    public Vector RealIFFT2(ComplexVector inp) => Fourier.Inverse(inp, SamplesCount).RealVector * SamplesCount;

    /// <summary>
    /// Получение спектра в диапазоне (0, fd/2)
    /// </summary>
    /// <param name="input">Вектор входных данных</param>
    /// <param name="window">Оконная функция</param>
    [Obsolete("Используйте AI.DSP.Analyse.AmplitudeSpectrum или AI.SignalProcessing.Fourier.ForwardRealHalf.")]
    public Vector GetSpectrum(Vector input, Func<int, Vector> window)
    {
        Vector vect = input * window(input.Count);
        vect = Fourier.Forward(vect, SamplesCount).MagnitudeVector / (SamplesCount / 2.0);
        return vect.CutAndZero(SamplesCount / 2);
    }

    /// <summary>
    /// Обратное преобразование Фурье (ОБПФ)
    /// </summary>
    /// <param name="inp">Вход</param>
    [Obsolete("Используйте AI.SignalProcessing.Fourier.Inverse(x, n).")]
    public ComplexVector IFFT(ComplexVector inp) => Fourier.Inverse(inp, SamplesCount);

    /// <summary>
    /// Обратное БПФ комплексного массива
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Fourier.Inverse.")]
    public static Complex[] CalcIFFT(Complex[] inp) => Fourier.Inverse(inp);

    /// <summary>
    /// Прямое БПФ комплексного вектора
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Fourier.Forward.")]
    public static ComplexVector CalcFFT(ComplexVector inp) => Fourier.Forward(inp);

    /// <summary>
    /// Прямое БПФ вещественного вектора
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Fourier.Forward.")]
    public static ComplexVector CalcFFT(Vector inp) => Fourier.Forward(inp);

    /// <summary>
    /// ОБПФ
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Fourier.Inverse.")]
    public static ComplexVector CalcIFFT(ComplexVector inp) => Fourier.Inverse(inp);

    /// <summary>
    /// ОБПФ вещественного вектора
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Fourier.Inverse.")]
    public static ComplexVector CalcIFFT(Vector inp) => Fourier.Inverse(new ComplexVector(inp));

    /// <summary>
    /// Частотно-временное преобразование: столбцы — кадры по <paramref name="lenFr"/> отсчётов, строки — модуль ДПФ / n
    /// </summary>
    /// <param name="vect">Вектор</param>
    /// <param name="lenFr">Frame size</param>
    [Obsolete("Используйте AI.SignalProcessing.Spectral.Spectrogram или Stft (определения scipy.signal).")]
    public static Matrix TimeFrTransform(Vector vect, int lenFr = 1000)
    {
        int lenTime = vect.Count / lenFr;
        double[,] matr = new double[lenFr, lenTime];

        for (int i = 0; i < lenTime; i++)
        {
            Vector frame = Fourier.Forward(vect.GetInterval(i * lenFr, (i + 1) * lenFr)).MagnitudeVector / lenFr;

            for (int j = 0; j < lenFr; j++)
                matr[j, i] = frame[j];
        }

        return new Matrix(matr);
    }

    /// <summary>
    /// Частотно-временное преобразование: столбцы — кадры с периодическим окном Блэкмана, строки — половина спектра
    /// </summary>
    /// <param name="vect">Вектор</param>
    /// <param name="lenFr">Frame size</param>
    [Obsolete("Используйте AI.SignalProcessing.Spectral.Spectrogram или Stft (определения scipy.signal).")]
    public static Matrix TimeFrTransformHalf(Vector vect, int lenFr = 1024)
    {
        int lenTime = vect.Count / lenFr;
        int half = lenFr / 2;
        double[,] matr = new double[half, lenTime];
        Vector window = WindowFunctions.Blackman(lenFr, periodic: true);

        for (int i = 0; i < lenTime; i++)
        {
            Vector frame = Fourier.Forward(vect.GetInterval(i * lenFr, (i + 1) * lenFr) * window).MagnitudeVector / half;

            for (int j = 0; j < half; j++)
                matr[j, i] = frame[j];
        }

        return new Matrix(matr);
    }
}
