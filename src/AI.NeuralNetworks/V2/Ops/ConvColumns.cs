using System;

namespace AI.ML.NeuralNetworks.V2.Ops;

/// <summary>
/// Развёртка свёртки в столбцы (im2col) и обратная свёртка столбцов (col2im) — управляемый код без внешних библиотек.
/// </summary>
/// <remarks>
/// Прежде жили в одном классе с обёрткой OpenBLAS: без управляемой сборки OpenBlasSharp падала инициализация класса,
/// а с ней и свёртки, хотя самим im2col BLAS не нужен.
/// </remarks>
internal static class ConvColumns
{
    /// <summary>
    /// Im2Col: unfold (C, H, W) input into (C*kH*kW, Hout*Wout) column matrix.
    /// </summary>
    internal static void Im2Col(
        ReadOnlySpan<float> input, Span<float> cols,
        int C, int H, int W,
        int kH, int kW,
        int strideH, int strideW,
        int padH, int padW,
        int dilH, int dilW)
    {
        if (strideH <= 0 || strideW <= 0)
            throw new ArgumentException($"Im2Col: stride должен быть > 0, получено ({strideH},{strideW}).");
        if (kH <= 0 || kW <= 0)
            throw new ArgumentException($"Im2Col: kernel должен быть > 0, получено ({kH},{kW}).");
        if (dilH <= 0 || dilW <= 0)
            throw new ArgumentException($"Im2Col: dilation должен быть > 0, получено ({dilH},{dilW}).");
        int Hout = (H + 2 * padH - dilH * (kH - 1) - 1) / strideH + 1;
        int Wout = (W + 2 * padW - dilW * (kW - 1) - 1) / strideW + 1;
        if (Hout <= 0 || Wout <= 0)
            throw new ArgumentException(
                $"Im2Col: результирующий выход ({Hout}x{Wout}) <= 0 — несовместимая геометрия " +
                $"(input HxW={H}x{W}, kernel={kH}x{kW}, stride=({strideH},{strideW}), " +
                $"pad=({padH},{padW}), dil=({dilH},{dilW})).");

        for (int c = 0; c < C; c++)
        {
            int inputC = c * H * W;
            for (int kh = 0; kh < kH; kh++)
            for (int kw = 0; kw < kW; kw++)
            {
                int colRow = (c * kH * kW + kh * kW + kw) * Hout * Wout;
                for (int ho = 0; ho < Hout; ho++)
                {
                    int ih = ho * strideH + kh * dilH - padH;
                    if ((uint)ih >= (uint)H)
                    {
                        for (int wo = 0; wo < Wout; wo++)
                            cols[colRow + ho * Wout + wo] = 0f;
                        continue;
                    }
                    int xRow = inputC + ih * W;
                    int cBase = colRow + ho * Wout;
                    for (int wo = 0; wo < Wout; wo++)
                    {
                        int iw = wo * strideW + kw * dilW - padW;
                        cols[cBase + wo] =
                            (uint)iw < (uint)W ? input[xRow + iw] : 0f;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Col2Im: fold (C*kH*kW, numCols) columns back into (C, H, W) with scatter-add.
    /// Output must be pre-zeroed; values are accumulated.
    /// </summary>
    internal static void Col2Im(
        ReadOnlySpan<float> cols, Span<float> output,
        int C, int H, int W,
        int kH, int kW,
        int strideH, int strideW,
        int padH, int padW,
        int dilH, int dilW)
    {
        if (strideH <= 0 || strideW <= 0)
            throw new ArgumentException($"Col2Im: stride должен быть > 0, получено ({strideH},{strideW}).");
        if (kH <= 0 || kW <= 0)
            throw new ArgumentException($"Col2Im: kernel должен быть > 0, получено ({kH},{kW}).");
        if (dilH <= 0 || dilW <= 0)
            throw new ArgumentException($"Col2Im: dilation должен быть > 0, получено ({dilH},{dilW}).");
        int Hout = (H + 2 * padH - dilH * (kH - 1) - 1) / strideH + 1;
        int Wout = (W + 2 * padW - dilW * (kW - 1) - 1) / strideW + 1;
        if (Hout <= 0 || Wout <= 0)
            throw new ArgumentException(
                $"Col2Im: ({Hout}x{Wout}) <= 0 — несовместимая геометрия.");

        for (int c = 0; c < C; c++)
        {
            int outC = c * H * W;
            for (int kh = 0; kh < kH; kh++)
            for (int kw = 0; kw < kW; kw++)
            {
                int colRow = (c * kH * kW + kh * kW + kw) * Hout * Wout;
                for (int ho = 0; ho < Hout; ho++)
                {
                    int ih = ho * strideH + kh * dilH - padH;
                    if ((uint)ih >= (uint)H) continue;
                    int oRow = outC + ih * W;
                    int cBase = colRow + ho * Wout;
                    for (int wo = 0; wo < Wout; wo++)
                    {
                        int iw = wo * strideW + kw * dilW - padW;
                        if ((uint)iw < (uint)W)
                            output[oRow + iw] += cols[cBase + wo];
                    }
                }
            }
        }
    }
}
