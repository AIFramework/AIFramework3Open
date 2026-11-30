using AI.DataStructs.Algebraic;
using AI.DataStructs.WithComplexElements;
using AI.SignalProcessing;
using SkiaSharp;
using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Complex = System.Numerics.Complex;

namespace AI.ComputerVision.FrequencyDomain;

/// <summary>
/// Быстрое двумерное преобразование Фурье для изображений.
/// CPU-ядро — AI.SignalProcessing.Fourier (честная длина, без дополнения до 2^k); GPU — cuFFT.
/// Все тяжёлые циклы параллелизованы через Parallel.For/Invoke.
/// </summary>
[Serializable]
public static partial class FFT2D
{
    #region Прямое / обратное 2D FFT

    /// <summary>
    /// Прямое 2D FFT с выбором бэкенда.
    /// </summary>
    public static (double[,] re, double[,] im, int fftH, int fftW) Forward(Matrix image, FftBackend backend)
    {
        if (backend == FftBackend.Cuda)
        {
            try
            {
                var result = ForwardGpu(image);
                if (result.HasValue) return result.Value;
            }
            catch { /* CUDA unavailable — fallback to CPU */ }
        }
        return Forward(image);
    }

    /// <summary>
    /// Обратное 2D FFT с выбором бэкенда.
    /// </summary>
    public static Matrix Inverse(double[,] re, double[,] im, int origH, int origW, FftBackend backend)
    {
        if (backend == FftBackend.Cuda)
        {
            try
            {
                var result = InverseGpu(re, im, origH, origW);
                if (result != null) return result;
            }
            catch { /* CUDA unavailable — fallback to CPU */ }
        }
        return Inverse(re, im, origH, origW);
    }

    /// <summary>
    /// Прямое 2D FFT серого изображения (CPU-бэкенд, AI.SignalProcessing.Fourier).
    /// Результат: (re, im) — пара матриц размера изображения, как numpy.fft.fft2 (без дополнения нулями).
    /// </summary>
    public static (double[,] re, double[,] im, int fftH, int fftW) Forward(Matrix image)
    {
        int h = image.Height, w = image.Width;
        var re = new double[h * w];
        var im = new double[h * w];

        for (int r = 0; r < h; r++)
            for (int c = 0; c < w; c++)
                re[(r * w) + c] = image[r, c];

        Fourier.Transform2D(re, im, h, w);
        return (To2D(re, h, w), To2D(im, h, w), h, w);
    }

    /// <summary>
    /// Обратное 2D FFT -> вещественная матрица исходного размера
    /// </summary>
    public static Matrix Inverse(double[,] re, double[,] im, int origH, int origW)
    {
        int fftH = re.GetLength(0), fftW = re.GetLength(1);
        var rr = new double[fftH * fftW];
        var ii = new double[fftH * fftW];
        Buffer.BlockCopy(re, 0, rr, 0, rr.Length * sizeof(double));
        Buffer.BlockCopy(im, 0, ii, 0, ii.Length * sizeof(double));

        Fourier.Transform2D(rr, ii, fftH, fftW, inverse: true);

        var result = new Matrix(origH, origW);

        for (int r = 0; r < origH; r++)
            for (int c = 0; c < origW; c++)
                result[r, c] = rr[(r * fftW) + c];

        return result;
    }

    private static double[,] To2D(double[] flat, int h, int w)
    {
        var m = new double[h, w];
        Buffer.BlockCopy(flat, 0, m, 0, flat.Length * sizeof(double));
        return m;
    }

    #endregion

    #region cuFFT GPU-реализация

    private static (double[,] re, double[,] im, int fftH, int fftW)? ForwardGpu(Matrix image)
    {
        int h = image.Height, w = image.Width;
        int fftH = h, fftW = w;

        using var handle = CuFftHandle.TryCreate(fftH, fftW, forward: true);
        if (handle == null) return null;

        var interleaved = new double[fftH * fftW * 2];
        for (int r = 0; r < h; r++)
            for (int c = 0; c < w; c++)
                interleaved[(r * fftW + c) * 2] = image[r, c];

        if (!handle.Exec2D(interleaved, fftH, fftW, forward: true))
            return null;

        var re = new double[fftH, fftW];
        var im = new double[fftH, fftW];
        for (int r = 0; r < fftH; r++)
            for (int c = 0; c < fftW; c++)
            {
                int idx = (r * fftW + c) * 2;
                re[r, c] = interleaved[idx];
                im[r, c] = interleaved[idx + 1];
            }

        return (re, im, fftH, fftW);
    }

    private static Matrix InverseGpu(double[,] re, double[,] im, int origH, int origW)
    {
        int fftH = re.GetLength(0), fftW = re.GetLength(1);

        using var handle = CuFftHandle.TryCreate(fftH, fftW, forward: false);
        if (handle == null) return null;

        var interleaved = new double[fftH * fftW * 2];
        for (int r = 0; r < fftH; r++)
            for (int c = 0; c < fftW; c++)
            {
                int idx = (r * fftW + c) * 2;
                interleaved[idx] = re[r, c];
                interleaved[idx + 1] = im[r, c];
            }

        if (!handle.Exec2D(interleaved, fftH, fftW, forward: false))
            return null;

        var result = new Matrix(origH, origW);
        for (int r = 0; r < origH; r++)
            for (int c = 0; c < origW; c++)
                result[r, c] = interleaved[(r * fftW + c) * 2];

        return result;
    }

    #endregion

    #region Утилиты

    /// <summary>
    /// Нормализация матрицы в диапазон [0, 255]
    /// </summary>
    public static Matrix NormalizeTo255(Matrix m)
    {
        int h = m.Height, w = m.Width;
        double min = double.MaxValue, max = double.MinValue;

        for (int r = 0; r < h; r++)
            for (int c = 0; c < w; c++)
            {
                double v = m[r, c];
                if (v < min) min = v;
                if (v > max) max = v;
            }

        double range = max - min;
        if (range < 1e-12) range = 1;
        double scale = 255.0 / range;

        var result = new Matrix(h, w);

        Parallel.For(0, h, r =>
        {
            for (int c = 0; c < w; c++)
                result[r, c] = (m[r, c] - min) * scale;
        });

        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte Clamp(double v) =>
        (byte)Math.Clamp(Math.Round(v), 0, 255);

    #endregion
}
