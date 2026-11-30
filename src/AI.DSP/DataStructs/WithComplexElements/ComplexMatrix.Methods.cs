using AI.DataStructs.Algebraic;
using AI.DataStructs.Shapes;
using AI.DSP.DSPCore;
using AI.Extensions;
using System;
using System.IO;
using Complex = System.Numerics.Complex;
using System.Runtime.CompilerServices;
using Vector = AI.DataStructs.Algebraic.Vector;
using AI.SignalProcessing;

namespace AI.DataStructs.WithComplexElements;

public partial class ComplexMatrix
{
    #region Методы
    /// <summary>
    /// Поэлементное преобразование матриц
    /// </summary>
    /// <param name="func">Функция преобразования</param>
    /// <returns></returns>
    public ComplexMatrix Transform(Func<Complex, Complex> func)
    {
        ComplexMatrix matrix = new ComplexMatrix(Height, Width);

        for (int i = 0; i < Height; i++)
        {
            for (int j = 0; j < Width; j++)
            {
                matrix[i, j] = func(this[i, j]);
            }
        }

        return matrix;
    }
    /// <summary>
    /// Матрица изменяет саму себя
    /// </summary>
    /// <param name="func">Функция преобразования</param>
    public void TransformSelf(Func<Complex, Complex> func)
    {
        for (int i = 0; i < Height; i++)
        {
            for (int j = 0; j < Width; j++)
            {
                this[i, j] = func(this[i, j]);
            }
        }
    }
    /// <summary>
    /// Двумерное преобразование Фурье (как numpy.fft.fft2): элемент [i, j] — частота i по строкам, j по столбцам
    /// </summary>
    /// <param name="input">Вход</param>
    public static ComplexMatrix MatrixFFT(Matrix input)
    {
        var data = new double[input.Height, input.Width];

        for (int i = 0; i < input.Height; i++)
            for (int j = 0; j < input.Width; j++)
                data[i, j] = input[i, j];

        return FromArray(Fourier.Forward2D(data));
    }

    /// <summary>
    /// Обратное двумерное преобразование Фурье (как numpy.fft.ifft2, с делением на число элементов)
    /// </summary>
    /// <param name="input">Входная матрица</param>
    public static ComplexMatrix MatrixIFFT(ComplexMatrix input) => FromArray(Fourier.Inverse2D(ToArray(input)));

    /// <summary>
    /// Двумерное преобразование Фурье (как numpy.fft.fft2)
    /// </summary>
    /// <param name="input">Вход</param>
    public static ComplexMatrix MatrixFFT(ComplexMatrix input) => FromArray(Fourier.Forward2D(ToArray(input)));

    private static Complex[,] ToArray(ComplexMatrix input)
    {
        var data = new Complex[input.Height, input.Width];

        for (int i = 0; i < input.Height; i++)
            for (int j = 0; j < input.Width; j++)
                data[i, j] = input[i, j];

        return data;
    }

    private static ComplexMatrix FromArray(Complex[,] data)
    {
        var matrix = new ComplexMatrix(data.GetLength(0), data.GetLength(1));

        for (int i = 0; i < matrix.Height; i++)
            for (int j = 0; j < matrix.Width; j++)
                matrix[i, j] = data[i, j];

        return matrix;
    }
    /// <summary>
    /// Разложение матрицы на столбцы
    /// </summary>
    /// <param name="matr">Матрица</param>
    /// <returns>Массив векторов</returns>
    public static ComplexVector[] GetColumns(ComplexMatrix matr)
    {
        ComplexVector[] columns = new ComplexVector[matr.Width];

        for (int i = 0; i < columns.Length; i++)
        {
            columns[i] = new ComplexVector(matr.Height);
            for (int j = 0; j < matr.Height; j++)
            {
                columns[i][j] = matr[j, i];
            }
        }

        return columns;
    }
    /// <summary>
    /// Сопряженная матрица
    /// </summary>
    /// <returns></returns>
    public ComplexMatrix ConjugateMatr()
    {
        ComplexMatrix cm = new ComplexMatrix(Height, Width);

        for (int i = 0; i < Height; i++)
        {
            for (int j = 0; j < Width; j++)
            {
                cm[i, j] = Complex.Conjugate(this[i, j]);
            }
        }

        return cm;
    }
    /// <summary>
    /// Адамарово произведение матриц (поэлементное)
    /// </summary>
    /// <param name="complexMatrix">Матрица на которую происходит умножение</param>
    public ComplexMatrix AdamarProduct(ComplexMatrix complexMatrix)
    {
        ComplexMatrix cm = new ComplexMatrix(Height, Width);

        for (int i = 0; i < Height; i++)
        {
            for (int j = 0; j < Width; j++)
            {
                cm[i, j] = this[i, j] * complexMatrix[i, j];
            }
        }

        return cm;
    }
    /// <summary>
    /// Адамарово произведение матриц (поэлементное)
    /// </summary>
    /// <param name="matrix">Матрица на которую происходит умножение</param>
    public ComplexMatrix AdamarProduct(Matrix matrix)
    {
        ComplexMatrix cm = new ComplexMatrix(Height, Width);

        for (int i = 0; i < Height; i++)
        {
            for (int j = 0; j < Width; j++)
            {
                cm[i, j] = this[i, j] * matrix[i, j];
            }
        }

        return cm;
    }
    #endregion
}
