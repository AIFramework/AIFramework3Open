using System;
using AI.DataStructs.Algebraic;
using AI.DSP.Multirate;
using SkiaSharp;

namespace AI.ComputerVision;

/// <summary>
/// Изменение размера изображений — один путь для всего CV: полифазный ресемплер AI.DSP.Multirate
/// (<see cref="PolyphaseResize"/>) по строкам и столбцам. При уменьшении — сглаживание перед прореживанием (нет муара),
/// центры пикселей как у PIL, край — отражение.
/// </summary>
public static class ImageResize
{
    /// <summary>Матрица яркостей нового размера, без округления до байта.</summary>
    /// <param name="image">Матрица (строки — высота)</param>
    /// <param name="width">Новая ширина</param>
    /// <param name="height">Новая высота</param>
    public static Matrix Resize(Matrix image, int width, int height) => PolyphaseResize.Resize(image, height, width);

    /// <summary>Тензор H × W × каналы нового размера (каждый канал отдельно), без округления.</summary>
    /// <param name="image">Тензор изображения</param>
    /// <param name="width">Новая ширина</param>
    /// <param name="height">Новая высота</param>
    public static Tensor Resize(Tensor image, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(image);
        var result = new Tensor(height, width, image.Depth);

        for (int c = 0; c < image.Depth; c++)
        {
            var channel = new double[image.Height, image.Width];
            for (int i = 0; i < image.Height; i++)
                for (int j = 0; j < image.Width; j++) channel[i, j] = image[i, j, c];

            double[,] r = PolyphaseResize.Resize(channel, height, width);
            for (int i = 0; i < height; i++)
                for (int j = 0; j < width; j++) result[i, j, c] = r[i, j];
        }

        return result;
    }

    /// <summary>Изображение нового размера: каналы R, G, B, A без премультипликации, результат округляется до байта.</summary>
    /// <param name="bitmap">Изображение</param>
    /// <param name="width">Новая ширина</param>
    /// <param name="height">Новая высота</param>
    public static SKBitmap Resize(SKBitmap bitmap, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(bitmap);

        if (width < 1 || height < 1)
            throw new ArgumentOutOfRangeException(nameof(width), $"Размеры должны быть положительными: {width}×{height}.");

        int w = bitmap.Width, h = bitmap.Height;
        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var source = new SKBitmap(info);

        if (!bitmap.ScalePixels(source, SKSamplingOptions.Default))
            throw new InvalidOperationException("Не удалось привести изображение к RGBA.");

        ReadOnlySpan<byte> pixels = source.GetPixelSpan();
        var result = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        Span<byte> target = result.GetPixelSpan();

        for (int c = 0; c < 4; c++)
        {
            var channel = new double[h, w];
            for (int i = 0; i < h; i++)
                for (int j = 0; j < w; j++) channel[i, j] = pixels[(((i * w) + j) * 4) + c];

            double[,] r = PolyphaseResize.Resize(channel, height, width);
            for (int i = 0; i < height; i++)
                for (int j = 0; j < width; j++) target[(((i * width) + j) * 4) + c] = (byte)Math.Clamp(Math.Round(r[i, j]), 0, 255);
        }

        return result;
    }
}
