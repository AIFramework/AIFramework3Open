using AI.SignalProcessing;
using System;

namespace AI.ComputerVision.UInt8;

/// <summary>
/// Свертка изображений UInt16 — адаптер над <see cref="Convolver"/>
/// </summary>
[Serializable]
public static class ConvolutionUInt16
{
    /// <summary>
    /// Свёртка ч/б изображения с ядром, центр ядра на пикселе, нули за краем; сумма округляется до short
    /// </summary>
    /// <param name="img">Изображение</param>
    /// <param name="filter">Ядро</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Convolve2D (или ImgFilters.Convolve).")]
    public static ImgUInt16Gray Conv16Gray(ImgUInt16Gray img, ImgUInt16Gray filter)
    {
        double[,] result = Convolver.Convolve2D(ToDouble(img), ToDouble(filter), BoundaryMode.Constant);
        var ret = new ImgUInt16Gray(img.Height, img.Width);

        for (int y = 0; y < img.Height; y++)
            for (int x = 0; x < img.Width; x++) ret[y, x] = (short)Math.Round(result[y, x]);

        return ret;
    }

    private static double[,] ToDouble(ImgUInt16Gray img)
    {
        var a = new double[img.Height, img.Width];

        for (int y = 0; y < img.Height; y++)
            for (int x = 0; x < img.Width; x++) a[y, x] = img[y, x];

        return a;
    }
}
