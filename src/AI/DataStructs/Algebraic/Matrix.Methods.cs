using AI.DataStructs.Shapes;
using AI.Extensions;
using AI.HighLevelFunctions;
using AI.Statistics;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;

namespace AI.DataStructs.Algebraic;

public partial class Matrix
{
    #region РњРµС‚РѕРґС‹
    /// <summary>
    /// Р—Р°РјРµРЅР° РЅРµРѕРїСЂРµРґРµР»РµРЅРЅРѕСЃС‚Рё(nan) РЅР° СЃСЂРµРґРЅРµРµ Р·РЅР°С‡РµРЅРёРµ
    /// </summary>
    public Matrix NanToMean()
    {
        Matrix outp = new Matrix(Height, Width);
        // Заполнение пропусков по смыслу считает среднее по известным значениям
        double m = Statistic.ExpectedValue(this, skipNaN: true);

        for (int i = 0; i < Data.Length; i++)
            outp.Data[i] = double.IsNaN(Data[i]) ? m : Data[i];

        return outp;
    }
    /// <summary>
    ///  Р—Р°РјРµРЅР° РЅРµРѕРїСЂРµРґРµР»РµРЅРЅРѕСЃС‚Рё(nan) РЅР° Р·Р°РґР°РЅРЅРѕРµ Р·РЅР°С‡РµРЅРёРµ
    /// </summary>
    /// <param name="value">Р§РёСЃР»Рѕ</param>
    public Matrix NanToValue(double value = 0)
    {
        Matrix outp = new Matrix(Height, Width);

        for (int i = 0; i < Data.Length; i++)
            outp.Data[i] = double.IsNaN(Data[i]) ? value : Data[i];

        return outp;
    }
    /// <summary>
    /// РџРѕР»СѓС‡РµРЅРёРµ РјРёРЅРѕСЂР°
    /// </summary>
    /// <param name="h">Р‘РµР· РєР°РєРѕР№ СЃС‚СЂРѕРєРё</param>
    /// <param name="w">Р‘РµР· РєР°РєРѕРіРѕ СЃС‚РѕР»Р±С†Р°</param>
    public double GetMinor(int h, int w)
    {
        Matrix result = new Matrix(Height - 1, Height - 1);

        for (int i = 0, i1 = 0; i < Height; i++)
        {
            if (i != h)
            {
                for (int j = 0, j1 = 0; j < Width; j++)
                {
                    if (j != w)
                    {
                        result[i1, j1] = this[i, j];
                        j1++;
                    }
                }
                i1++;
            }
        }

        double minor = result.Determinant;

        return minor;
    }
    /// <summary>
    /// Р’С‹С‡РёСЃР»РµРЅРёРµ РѕР±СЂР°С‚РЅРѕР№ РјР°С‚СЂРёС†С‹
    /// </summary>
    public Matrix GetInvertMatrix()
    {
        if (!IsSquared)
        {
            throw new InvalidOperationException("Matrix is not squared");
        }

        // Канон LU (AI.HighLevelFunctions.LuDecomposition) с относительным порогом вырожденности: нулевая
        // и вырожденная матрица — отказ с номером зависимого столбца. Прежде «почти
        // диагональная» матрица обращалась по одной диагонали, а остальные — через миноры, O(n⁵),
        // с абсолютным порогом |det| < 1e-10, который отвергал хорошо обусловленные матрицы малого масштаба
        return PivotedInverse();
    }
    /// <summary>
    /// РњРёРЅРёРјР°Р»СЊРЅРѕРµ Р·РЅР°С‡РµРЅРёРµ РјР°С‚СЂРёС†С‹
    /// </summary>
    /// <returns></returns>
    public double Min() => Statistic.Minimum(Data.AsSpan(0, Shape.Count));
    /// <summary>
    ///  РњР°РєСЃРёРјР°Р»СЊРЅРѕРµ Р·РЅР°С‡РµРЅРёРµ(Matrix)
    /// </summary>
    /// <returns></returns>
    public double Max() => Statistic.Maximum(Data.AsSpan(0, Shape.Count));
    /// <summary>
    /// РЎСЂРµРґРЅРµРµ Р°СЂРёС„РјРµС‚РёС‡РµСЃРєРѕРµ РјР°С‚СЂРёС†С‹ 
    /// </summary>
    public double Mean() => Statistic.ExpectedValue(this);
    /// <summary>
    /// РЎСѓРјРјР° 
    /// </summary>
    /// <remarks>
    /// <c>NaN</c> делает сумму <c>NaN</c>, как <c>numpy.sum</c>; пропуск — <see cref="Sum(bool)"/> или
    /// <see cref="NaNPolicy.Skip"/>. Прежде <c>NaN</c> выбрасывались молча
    /// </remarks>
    public double Sum() => Statistic.Sum(Data.AsSpan(0, Shape.Count));

    /// <summary>Сумма с явным правилом для <c>NaN</c></summary>
    /// <param name="skipNaN">Не включать <c>NaN</c></param>
    public double Sum(bool skipNaN) => Statistic.Sum(Data.AsSpan(0, Shape.Count), skipNaN);
    /// <summary>
    /// Р”РёСЃРїРµСЂСЃРёСЏ
    /// </summary>
    public double Dispersion() => Statistic.CalcVariance(this);

    /// <summary>
    /// Дисперсия всех элементов матрицы: выборочная (n − 1) либо генеральная (n).
    /// </summary>
    /// <param name="population">Генеральная дисперсия (делитель n).</param>
    public double Dispersion(bool population) => Statistic.CalcVariance(this, population);
    /// <summary>
    /// РЎСЂРµРґРЅРµРєРІР°РґСЂР°С‚РёС‡РЅРѕРµ РѕС‚РєР»РѕРЅРµРЅРёРµ
    /// </summary>
    public double Std() => Statistic.CalcStd(this);

    /// <summary>
    /// Среднеквадратичное отклонение всех элементов: выборочное (n − 1) либо генеральное (n).
    /// </summary>
    /// <param name="population">Генеральное отклонение (делитель n).</param>
    public double Std(bool population) => Statistic.CalcStd(this, population);
    /// <summary>
    /// РђРґР°РјР°СЂРѕРІРѕ РїСЂРѕРёР·РІРµРґРµРЅРёРµ(РїРѕСЌР»РµРјРµРЅС‚РЅРѕРµ)
    /// </summary>
    /// <param name="matrix"></param>
    /// <returns></returns>
    public Matrix AdamarProduct(Matrix matrix)
    {
        if (matrix.Shape != Shape)
            throw new InvalidOperationException("Matrices dimensions don't match for Hadamard product");

        int len = Shape.Count;
        Matrix matrixOut = new Matrix(Height, Width);

        for (int i = 0; i < len; i++)
        {
            matrixOut.Data[i] = matrix.Data[i] * Data[i];
        }

        return matrixOut;
    }

    /// <summary>
    /// РњР°РєСЃ РїСѓР»РёРЅРі
    /// </summary>
    /// <param name="poolH">РЁР°Рі РїРѕ РІС‹СЃРѕС‚Рµ</param>
    /// <param name="poolW">РЁР°Рі РїРѕ С€РёСЂРёРЅРµ</param>
    /// <param name="indexPool">РњР°РєСЃРёРјР°Р»СЊРЅС‹Рµ РёРЅРґРµРєСЃС‹ РІ РёСЃС…РѕРґРЅРѕР№ РјР°С‚СЂРёС†Рµ</param>
    /// <returns></returns>
    public Matrix MaxPool(int poolH, int poolW, out int[,] indexPool)
    {
        int newH = Height / poolH, newW = Width / poolW;
        Matrix outp = new Matrix(newH, newW);
        indexPool = new int[2, newH * newW];
        int k = 0;

        for (int i = 0; i < newH * poolH; i += poolH)
        {
            int l = 0;
            for (int j = 0; j < newW * poolW; j += poolW)
            {
                double max = this[i, j];
                int maxI = i, maxJ = j;

                for (int i2 = i; i2 < i + poolH; i2++)
                {
                    for (int j2 = j; j2 < j + poolW; j2++)
                    {
                        if (this[i2, j2] > max)
                        {
                            max = this[i2, j2];
                            maxI = i2;
                            maxJ = j2;
                        }
                    }
                }

                int poolIdx = k * newW + l;
                outp[k, l] = max;
                indexPool[0, poolIdx] = maxI;
                indexPool[1, poolIdx] = maxJ;

                l++;
            }

            k++;
        }

        return outp;
    }
    /// <summary>
    /// РЈРјРЅРѕР¶РµРЅРёРµ РјР°С‚СЂРёС†С‹ РЅР° РІРµРєС‚РѕСЂ СЃС‚РѕР»Р±РµС†
    /// </summary>
    /// <param name="vectCol">Р’РµРєС‚РѕСЂ СЃС‚РѕР»Р±РµС†</param>
    /// <returns></returns>
    public Vector MulMatrOnVectColumn(Vector vectCol)
    {
        if (vectCol.Count != Width)
            throw new ArgumentException($"Длина вектора {vectCol.Count} не равна числу столбцов матрицы {Width}.", nameof(vectCol));

        int width = Width;
        var result = new double[Height];

        for (int i = 0; i < result.Length; i++)
        {
            ReadOnlySpan<double> row = Data.AsSpan(i * width, width);
            double sum = 0;
            for (int j = 0; j < width; j++) sum += row[j] * vectCol[j];
            result[i] = sum;
        }

        return new Vector(result);
    }

    /// <summary>
    /// Матрица Грама <c>Aᵀ·W·A</c> с диагональными весами без построения <c>Aᵀ</c>
    /// </summary>
    /// <param name="weights">Веса строк (диагональ W); <c>null</c> — единичные</param>
    /// <returns>Симметричная матрица порядка <see cref="Width"/></returns>
    public Matrix Gram(Vector weights = null)
    {
        if (weights != null && weights.Count != Height)
            throw new ArgumentException($"Весов {weights.Count}, а строк {Height}.", nameof(weights));

        int n = Height, k = Width;
        var gram = new Matrix(k, k);
        double[] g = gram.Data;

        for (int i = 0; i < n; i++)
        {
            ReadOnlySpan<double> row = Data.AsSpan(i * k, k);
            double w = weights == null ? 1 : weights[i];

            for (int a = 0; a < k; a++)
            {
                double factor = w * row[a];
                Span<double> target = g.AsSpan(a * k, k);
                for (int b = a; b < k; b++) target[b] += factor * row[b];
            }
        }

        for (int a = 0; a < k; a++)
            for (int b = 0; b < a; b++) g[(a * k) + b] = g[(b * k) + a];

        return gram;
    }

    /// <summary>
    /// Произведение <c>Aᵀ·W·y</c> с диагональными весами без построения <c>Aᵀ</c>
    /// </summary>
    /// <param name="y">Вектор длины <see cref="Height"/></param>
    /// <param name="weights">Веса строк (диагональ W); <c>null</c> — единичные</param>
    public Vector TransposeMultiply(Vector y, Vector weights = null)
    {
        if (y.Count != Height)
            throw new ArgumentException($"Длина вектора {y.Count} не равна числу строк матрицы {Height}.", nameof(y));

        if (weights != null && weights.Count != Height)
            throw new ArgumentException($"Весов {weights.Count}, а строк {Height}.", nameof(weights));

        int n = Height, k = Width;
        var result = new double[k];

        for (int i = 0; i < n; i++)
        {
            ReadOnlySpan<double> row = Data.AsSpan(i * k, k);
            double factor = (weights == null ? 1 : weights[i]) * y[i];
            for (int a = 0; a < k; a++) result[a] += factor * row[a];
        }

        return new Vector(result);
    }

    /// <summary>
    /// Квадратичная форма <c>xᵀ·A·x</c>
    /// </summary>
    /// <param name="x">Вектор длины порядка матрицы</param>
    public double QuadraticForm(Vector x)
    {
        if (!IsSquared || x.Count != Width)
            throw new ArgumentException($"Квадратичная форма: матрица {Height}×{Width}, вектор длины {x.Count}.", nameof(x));

        int n = Width;
        double total = 0;

        for (int i = 0; i < n; i++)
        {
            ReadOnlySpan<double> row = Data.AsSpan(i * n, n);
            double sum = 0;
            for (int j = 0; j < n; j++) sum += row[j] * x[j];
            total += x[i] * sum;
        }

        return total;
    }

    /// <summary>
    /// РњРёРЅРёРјР°РєСЃ РЅРѕСЂРјР°Р»РёР·Р°С†РёСЏ
    /// </summary>
    /// <returns></returns>
    public Matrix Minimax(double maxValue = 1, double minValue = 0)
    {
        // Нормировка на [0; 1] — Statistic.MinMaxScale (матрица без размаха переходит в нули);
        // здесь только растяжение на maxValue и сдвиг на minValue
        double[] scaled = Statistic.MinMaxScale(Data.AsSpan(0, Shape.Count));
        var result = new Matrix(Height, Width);

        for (int i = 0; i < scaled.Length; i++) result.Data[i] = (maxValue * scaled[i]) - minValue;

        return result;
    }

    public Vector LikeVector()
    {
        if (Height != 1)
        {
            throw new InvalidCastException("Cannot convert matrix to vector");
        }

        double[] vector = new double[Width];

        for (int i = 0; i < Width; i++)
        {
            vector[i] = Data[i];
        }

        return new Vector(vector);
    }
    /// <summary>
    /// Р“СЂР°РґРёРµРЅС‚ СЃРІРµСЂС‚РєРё
    /// </summary>
    /// <param name="core"></param>
    /// <param name="delts"></param>
    /// <returns></returns>
    public Matrix GradientMatrixConvDelts(Matrix core, Matrix delts)
    {
        Matrix grad = new Matrix(core.Height, core.Width);

        for (int i = 0; i < core.Height; i++)
        {
            for (int j = 0; j < core.Width; j++)
            {
                for (int y = 0; y < delts.Height; y++)
                {
                    for (int x = 0; x < delts.Width; x++)
                    {
                        grad[i, j] += delts[y, x] * this[y + i, x + j];
                    }
                }
            }
        }

        return grad / Math.Sqrt(Height * Width);
    }
    /// <summary>
    /// Р’С‹РґРµР»РµРЅРёРµ СЂРµРіРёРѕРЅР°
    /// </summary>
    /// <param name="x"></param>
    /// <param name="y"></param>
    /// <param name="dx"></param>
    /// <param name="dy"></param>
    /// <returns></returns>
    public Matrix Region(int x, int y, int dx, int dy)
    {
        int maxX = x + dx;
        int maxY = y + dy;
        Matrix region = new Matrix(dx, dy);

        for (int i = x; i < maxX; i++)
        {
            for (int j = y; j < maxY; j++)
            {
                region[j - y, i - x] = this[j, i];
            }
        }

        return region;
    }
    /// <summary>
    /// РўСЂР°РЅСЃРїРѕРЅРёСЂРѕРІР°РЅРёРµ РјР°С‚СЂРёС†С‹
    /// </summary>
    /// <returns>Р’РѕР·РІСЂР°С‰Р°РµС‚ С‚СЂР°РЅСЃРїРѕРЅРёСЂРѕРІР°РЅРЅСѓСЋ РјР°С‚СЂРёС†Сѓ</returns>
    public Matrix Transpose()
    {
        int height = Height, width = Width;
        var transposed = new Matrix(width, height);

        for (int i = 0; i < height; i++)
        {
            for (int j = 0; j < width; j++)
            {
                transposed.Data[(j * height) + i] = Data[(i * width) + j];
            }
        }

        return transposed;
    }
    /// <summary>
    /// РўСЂР°РЅСЃС„РѕСЂРјРёСЂРѕРІР°РЅРёРµ РјР°С‚СЂРёС†С‹
    /// </summary>
    /// <param name="transformFunc">Р¤СѓРЅРєС†РёСЏ С‚СЂР°РЅСЃС„РѕСЂРјР°С†РёРё</param>
    /// <returns></returns>
    public Matrix Transform(Func<double, double> transformFunc)
    {
        Matrix T = new Matrix(Height, Width);
        int len = Shape.Count;

        for (int i = 0; i < len; i++)
        {
            T.Data[i] = transformFunc(Data[i]);
        }

        return T;
    }
    /// <summary>
    /// РљРѕРїРёСЂРѕРІР°РЅРёРµ РјР°С‚СЂРёС†С‹
    /// </summary>
    /// <returns>Р’РѕР·РІСЂР°С‰Р°РµС‚ РєРѕРїРёСЋ</returns>
    public Matrix Copy()
    {
        Matrix B = new Matrix(Height, Width);
        Buffer.BlockCopy(Data, 0, B.Data, 0, Data.Length * 8);
        return B;
    }
    /// <summary>
    /// РћРєСѓРіР»РµРЅРёРµ Р·РЅР°С‡РµРЅРёР№
    /// </summary>
    /// <param name="n">Р”Рѕ РєР°РєРѕРіРѕ Р·РЅР°РєР°</param>
    public Matrix Round(int n)
    {
        Matrix matr = new Matrix(Height, Width);
        int count = Shape.Count;

        for (int i = 0; i < count; i++)
        {
            matr.Data[i] = Math.Round(Data[i], n);
        }

        return matr;
    }
    /// <summary>
    /// РџРµСЂРµРІРѕРґРёС‚ РїСЂРѕРёР·РІРѕР»СЊРЅСѓСЋ РјР°С‚СЂРёС†Сѓ РІ С‚СЂРµСѓРіРѕР»СЊРЅСѓСЋ
    /// </summary>
    /// <returns>Р”РёР°РіРѕРЅР°Р»СЊРЅР°СЏ РјР°С‚СЂРёС†Р°</returns>
    /// <remarks>
    /// Верхнетреугольная U из разложения PA = LU с частичным выбором главного элемента. Строки
    /// переставлены, поэтому произведение диагонали равно определителю с точностью до знака
    /// перестановки. Прежде исключение шло без перестановок и заменяло NaN нулём.
    /// </remarks>
    public Matrix ToTriangularMatr()
    {
        if (!IsSquared)
        {
            throw new InvalidOperationException("Матрица не является квадратной");
        }

        return AI.HighLevelFunctions.LuDecomposition.Decompose(this).Upper;
    }
    /// <summary>
    /// Р’РѕР·РІСЂР°С‰Р°РµС‚ РІРµРєС‚РѕСЂ СЃ РЅСѓР¶РЅРѕРіРѕ СЃСЂРµР·Р°, РЅСѓР¶РЅС‹Р№ РёРЅРґРµРєСЃ
    /// </summary>
    /// <param name="index">РРЅРґРµРєСЃ</param>
    /// <param name="dimension">РЎСЂРµР·/СЂР°Р·РјРµСЂРЅРѕСЃС‚СЊ</param>
    /// <returns>Р’РµРєС‚РѕСЂ</returns>
    public Vector GetVector(int index, int dimension)
    {
        Vector result;

        switch (dimension)
        {
            case 0:
                result = new Vector(Height);
                for (int i = 0; i < Height; i++)
                {
                    result[i] = this[i, index];
                }

                return result;
            case 1:
                result = new Vector(Width);
                for (int i = 0; i < Width; i++)
                {
                    result[i] = this[index, i];
                }

                return result;
        }

        throw new Exception("РРЅРґРµРєСЃ РјРѕР¶РµС‚ Р±С‹С‚СЊ С‚РѕР»СЊРєРѕ 1 РёР»Рё 0");
    }
    /// <summary>
    /// РџРµСЂРµРіСЂСѓРїРїРёСЂРѕРІРєР° РјР°С‚СЂРёС†С‹ (Р—Р°РјРµРЅР° РёРЅРґРµРєСЃРѕРІ)
    /// </summary>
    /// <param name="i">РќР° РєР°РєРѕР№ РёРЅРґРµРєСЃ Р·Р°РјРµРЅРёС‚СЊ</param>
    /// <param name="j">РљР°РєРѕР№ РёРЅРґРµРєСЃ Р·Р°РјРµРЅРёС‚СЊ</param>
    /// <param name="dimension">Р Р°Р·РјРµСЂРЅРѕСЃС‚СЊ СЃСЂРµР·Р° 0 РёР»Рё 1</param>
    public void Swap(int i, int j, int dimension)
    {
        if (i != j)
        {
            double c;
            switch (dimension)
            {
                case 0:
                    for (int k = 0; k < Height; k++)
                    {
                        c = this[k, i];
                        this[k, i] = this[k, j];
                        this[k, j] = c;
                    }
                    break;
                case 1:
                    for (int k = 0; k < Width; k++)
                    {
                        c = this[i, k];
                        this[i, k] = this[j, k];
                        this[j, k] = c;
                    }
                    break;
            }
        }
    }
    /// <summary>
    /// След матрицы (сумма диагональных элементов).
    /// </summary>
    public double Trace()
    {
        int n = Math.Min(Height, Width);
        double sum = 0;
        for (int i = 0; i < n; i++) sum += this[i, i];
        return sum;
    }
    #endregion
}
