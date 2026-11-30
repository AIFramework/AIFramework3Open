using System;
using AI.DataStructs.Algebraic;

namespace AI.ML.NeuralNetworks.V2;

/// <summary>
/// Мост между double-миром ядра (<see cref="Vector"/>, <see cref="Matrix"/>) и тензорами нейросетей — единственный
/// (решение Н2: самодельные переводы через массивы не пишутся).
/// </summary>
/// <remarks>
/// <para>Неявные преобразования не теряют точности: <see cref="Vector"/> и <see cref="Matrix"/> становятся тензорами
/// <see cref="DType.Float64"/> формы [n] и [H, W] (по строкам, как <see cref="Matrix"/>); обратно — из тензоров
/// <see cref="DType.Float64"/> и <see cref="DType.Float32"/> (float в double без потерь) ранга 1 и 2.</para>
/// <para>Перевод в float32 для сети теряет точность, поэтому он явный: <see cref="FromVector"/>,
/// <see cref="FromMatrix"/> с <see cref="DType.Float32"/>.</para>
/// <para>Копия неизбежна: хранилище тензора — собственный байтовый буфер, а <see cref="Vector"/> — список.</para>
/// </remarks>
public sealed partial class Tensor
{
    /// <summary>Вектор ядра — тензор Float64 формы [n] без потери точности.</summary>
    /// <param name="vector">Вектор.</param>
    public static implicit operator Tensor(Vector vector) => FromVector(vector, DType.Float64);

    /// <summary>Матрица ядра — тензор Float64 формы [H, W] без потери точности.</summary>
    /// <param name="matrix">Матрица.</param>
    public static implicit operator Tensor(Matrix matrix) => FromMatrix(matrix, DType.Float64);

    /// <summary>Тензор ранга 1 (Float32 или Float64) — вектор ядра без потери точности.</summary>
    /// <param name="tensor">Тензор на CPU.</param>
    /// <exception cref="ArgumentException">Ранг не 1 или тип не вещественный.</exception>
    public static implicit operator Vector(Tensor tensor)
    {
        ArgumentNullException.ThrowIfNull(tensor);
        if (tensor.Rank != 1)
            throw new ArgumentException($"В Vector переводится тензор ранга 1, а не {tensor.Shape}", nameof(tensor));

        return new Vector(ToDoubles(tensor));
    }

    /// <summary>Тензор ранга 2 (Float32 или Float64) — матрица ядра без потери точности.</summary>
    /// <param name="tensor">Тензор на CPU.</param>
    /// <exception cref="ArgumentException">Ранг не 2 или тип не вещественный.</exception>
    public static implicit operator Matrix(Tensor tensor)
    {
        ArgumentNullException.ThrowIfNull(tensor);
        if (tensor.Rank != 2)
            throw new ArgumentException($"В Matrix переводится тензор ранга 2, а не {tensor.Shape}", nameof(tensor));

        double[] values = ToDoubles(tensor);
        int height = tensor.Shape[0], width = tensor.Shape[1];
        var matrix = new Matrix(height, width);
        for (int i = 0; i < height; i++)
        {
            for (int j = 0; j < width; j++)
                matrix[i, j] = values[(i * width) + j];
        }

        return matrix;
    }

    /// <summary>Тензор формы [n] из вектора ядра с заданным типом (Float32 — с округлением до float).</summary>
    /// <param name="vector">Вектор.</param>
    /// <param name="dtype">Float32 или Float64.</param>
    public static Tensor FromVector(Vector vector, DType dtype = DType.Float32)
    {
        ArgumentNullException.ThrowIfNull(vector);
        return FromDoubles(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vector), new Shape(vector.Count), dtype);
    }

    /// <summary>Тензор формы [H, W] из матрицы ядра с заданным типом (Float32 — с округлением до float).</summary>
    /// <param name="matrix">Матрица.</param>
    /// <param name="dtype">Float32 или Float64.</param>
    public static Tensor FromMatrix(Matrix matrix, DType dtype = DType.Float32)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        var values = new double[matrix.Height * matrix.Width];
        for (int i = 0; i < matrix.Height; i++)
        {
            for (int j = 0; j < matrix.Width; j++)
                values[(i * matrix.Width) + j] = matrix[i, j];
        }

        return FromDoubles(values, new Shape(matrix.Height, matrix.Width), dtype);
    }

    private static Tensor FromDoubles(ReadOnlySpan<double> values, Shape shape, DType dtype)
    {
        switch (dtype)
        {
            case DType.Float64:
                return From(values.ToArray(), shape);
            case DType.Float32:
                var floats = new float[values.Length];
                for (int i = 0; i < floats.Length; i++)
                    floats[i] = (float)values[i];
                return From(floats, shape);
            default:
                throw new ArgumentException($"Мост с ядром — только Float32 и Float64, а не {dtype}", nameof(dtype));
        }
    }

    private static double[] ToDoubles(Tensor tensor)
    {
        Tensor dense = tensor.IsContiguous ? tensor : tensor.Contiguous();
        switch (dense.DType)
        {
            case DType.Float64:
                return dense.AsReadOnlySpan<double>().ToArray();
            case DType.Float32:
                ReadOnlySpan<float> floats = dense.AsReadOnlySpan<float>();
                var values = new double[floats.Length];
                for (int i = 0; i < values.Length; i++)
                    values[i] = floats[i];
                return values;
            default:
                throw new ArgumentException($"В Vector/Matrix переводится вещественный тензор, а не {dense.DType}", nameof(tensor));
        }
    }
}
