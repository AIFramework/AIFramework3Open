using AI.DataStructs.Algebraic;
using AI.ML.DataHandling.DataSets;
using System;
using System.Collections.Generic;

namespace AI.ML.Regression;

/// <summary>
/// Полиномиальная регрессия
/// </summary>
[Serializable]
public class PolynomialRegression
{
    private readonly MultipleRegression mR;
    private readonly int _nPoly;
    /// <summary>
    /// Полиномиальная регрессия
    /// </summary>
    public PolynomialRegression(Vector inp, Vector outp, int nPoly = 3)
    {
        _nPoly = nPoly;
        Vector[] vects = new Vector[inp.Count];

        for (int i = 0; i < inp.Count; i++)
        {
            vects[i] = ExtensionOfFeatureSpace.Polinomial(inp[i], nPoly);
        }

        mR = new MultipleRegression(true);
        mR.Train(vects, outp);
    }

    /// <summary>
    /// Предупреждения обучения (от МНК ядра): степени многочлена линейно зависимы на данных
    /// (точек с разными x не больше степени), сильная мультиколлинеарность; пусто — замечаний нет
    /// </summary>
    public IReadOnlyList<string> Warnings => mR.Warnings;


    /// <summary>
    /// Прогноз
    /// </summary>
    /// <param name="inp">Значение незав. переменной</param>
    public double Predict(double inp)
    {
        Vector X = ExtensionOfFeatureSpace.Polinomial(inp, _nPoly);
        return mR.Predict(X);
    }

    /// <summary>
    /// Прогноз
    /// </summary>
    /// <param name="vect">Значения незав. переменных</param>
    public Vector Predict(Vector vect)
    {
        Vector outp = new Vector(vect.Count);

        for (int i = 0; i < vect.Count; i++)
        {
            outp[i] = Predict(vect[i]);
        }

        return outp;
    }

}
