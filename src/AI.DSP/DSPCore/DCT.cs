using AI.DataStructs.Algebraic;
using AI.SignalProcessing;
using System;


namespace AI.DSP.DSPCore;

/// <summary>
/// Ортонормированное ДКП-II с усечением до первых коэффициентов. Адаптер над <see cref="Dct"/> — единственной реализацией.
/// </summary>
[Serializable]
public class DCT
{
    private int _count, _outputs;

    /// <summary>
    /// Матрица прямого преобразования (вход — строка, выход — строка)
    /// </summary>
    public Matrix MainMatrix { get; set; }

    /// <summary>
    /// Матрица обратного преобразования
    /// </summary>
    public Matrix InvMatrix { get; set; }

    /// <summary>
    /// Дискретно-косинусное преобразование
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Dct.")]
    public DCT()
    {
    }

    /// <summary>
    /// Дискретно-косинусное преобразование
    /// </summary>
    /// <param name="countInp">Кол-во входов</param>
    /// <param name="countOutp">Кол-во выходов (первые коэффициенты)</param>
    [Obsolete("Используйте AI.SignalProcessing.Dct.")]
    public DCT(int countInp, int countOutp)
    {
        _count = countInp;
        _outputs = countOutp;
        InvMatrix = GetMatrW(countInp, countOutp);
        MainMatrix = InvMatrix.Transpose();
    }

    /// <summary>
    /// Матрица ортонормированного ДКП-II: M строк (коэффициенты) × Count столбцов (отсчёты)
    /// </summary>
    /// <param name="Count">Число отсчётов</param>
    /// <param name="M">Число коэффициентов</param>
    [Obsolete("Используйте AI.SignalProcessing.Dct.Forward(x, orthonormal: true).")]
    public static Matrix GetMatrW(int Count, int M)
    {
        Matrix W = new Matrix(M, Count);
        var unit = new double[Count];

        // Столбец j — ДКП единичного импульса в отсчёте j
        for (int j = 0; j < Count; j++)
        {
            unit[j] = 1;
            double[] column = Dct.Forward(unit, orthonormal: true);
            unit[j] = 0;

            for (int i = 0; i < M; i++) W[i, j] = column[i];
        }

        return W;
    }

    /// <summary>
    /// Прямое ортонормированное ДКТ, первые countOutp коэффициентов
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Dct.Forward(x, orthonormal: true).")]
    public Vector DirectDCTNorm(Vector inp) => new Vector(Dct.Forward(inp.ToArray(), orthonormal: true)[..Math.Min(_outputs, inp.Count)]);

    /// <summary>
    /// Обратное ортонормированное ДКТ: недостающие коэффициенты — нули, длина — число входов
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Dct.Inverse(X, orthonormal: true).")]
    public Vector InversDCTNorm(Vector inp)
    {
        var full = new double[Math.Max(_count, inp.Count)];
        Array.Copy(inp.ToArray(), full, inp.Count);
        return new Vector(Dct.Inverse(full, orthonormal: true));
    }
}
