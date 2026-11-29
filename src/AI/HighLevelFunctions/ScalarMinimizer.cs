using System;

namespace AI.HighLevelFunctions;

/// <summary>Итог поиска минимума функции одной переменной.</summary>
/// <param name="X">Точка минимума (лучшая найденная, если поиск не сошёлся).</param>
/// <param name="Value">Значение функции в ней.</param>
/// <param name="Converged">Достигнута ли точность по аргументу до исчерпания вычислений.</param>
/// <param name="Evaluations">Число вычислений функции.</param>
public readonly record struct ScalarMinimum(double X, double Value, bool Converged, int Evaluations);

/// <summary>
/// Минимум функции одной переменной на отрезке — единственная реализация фреймворка.
/// </summary>
/// <remarks>
/// <para>
/// Метод Брента: параболическая интерполяция, подстрахованная золотым сечением, — перенос
/// <c>scipy.optimize.fminbound</c> (<c>minimize_scalar(method="bounded")</c>) шаг в шаг: те же допуски
/// (<c>xatol</c> = 1e-5 по умолчанию), то же правило остановки. Для унимодальной функции находит минимум
/// на отрезке, для многоэкстремальной — локальный.
/// </para>
/// <para>
/// Лежит в ядре рядом с <see cref="RootFinder"/>: прежде копии жили в AI.DSP (internal), AI.Biology и
/// AI.Physics (золотое сечение), которые друг друга не видят.
/// </para>
/// </remarks>
public static class ScalarMinimizer
{
    /// <summary>Минимум функции на отрезке [<paramref name="lower"/>; <paramref name="upper"/>].</summary>
    /// <param name="f">Функция</param>
    /// <param name="lower">Левая граница</param>
    /// <param name="upper">Правая граница</param>
    /// <param name="xatol">Абсолютная точность по аргументу</param>
    /// <param name="maxIterations">Наибольшее число вычислений функции</param>
    /// <exception cref="ArgumentException">Границы не конечны или левая не меньше правой.</exception>
    public static ScalarMinimum Minimize(Func<double, double> f, double lower, double upper,
        double xatol = 1e-5, int maxIterations = 500)
    {
        ArgumentNullException.ThrowIfNull(f);
        if (!double.IsFinite(lower) || !double.IsFinite(upper) || !(lower < upper))
            throw new ArgumentException($"Нужен конечный отрезок lower < upper, а не [{lower}; {upper}]");

        bool converged = true;
        double sqrtEps = Math.Sqrt(2.2e-16);
        double goldenMean = 0.5 * (3.0 - Math.Sqrt(5.0));
        double a = lower, b = upper;
        double fulc = a + (goldenMean * (b - a));
        double nfc = fulc, xf = fulc;
        double rat = 0.0, e = 0.0;
        double x = xf;
        double fx = f(x);
        int num = 1;
        double ffulc = fx, fnfc = fx;
        double xm = 0.5 * (a + b);
        double tol1 = (sqrtEps * Math.Abs(xf)) + (xatol / 3.0);
        double tol2 = 2.0 * tol1;

        while (Math.Abs(xf - xm) > (tol2 - (0.5 * (b - a))))
        {
            bool golden = true;
            if (Math.Abs(e) > tol1)
            {
                golden = false;
                double r = (xf - nfc) * (fx - ffulc);
                double q = (xf - fulc) * (fx - fnfc);
                double p = ((xf - fulc) * q) - ((xf - nfc) * r);
                q = 2.0 * (q - r);
                if (q > 0.0)
                {
                    p = -p;
                }

                q = Math.Abs(q);
                r = e;
                e = rat;

                if (Math.Abs(p) < Math.Abs(0.5 * q * r) && p > q * (a - xf) && p < q * (b - xf))
                {
                    rat = (p + 0.0) / q;
                    x = xf + rat;
                    if ((x - a) < tol2 || (b - x) < tol2)
                    {
                        double si0 = Math.Sign(xm - xf) + ((xm - xf) == 0 ? 1 : 0);
                        rat = tol1 * si0;
                    }
                }
                else
                {
                    golden = true;
                }
            }

            if (golden)
            {
                e = xf >= xm ? a - xf : b - xf;
                rat = goldenMean * e;
            }

            double si = Math.Sign(rat) + (rat == 0 ? 1 : 0);
            x = xf + (si * Math.Max(Math.Abs(rat), tol1));
            double fu = f(x);
            num++;

            if (fu <= fx)
            {
                if (x >= xf)
                {
                    a = xf;
                }
                else
                {
                    b = xf;
                }

                (fulc, ffulc) = (nfc, fnfc);
                (nfc, fnfc) = (xf, fx);
                (xf, fx) = (x, fu);
            }
            else
            {
                if (x < xf)
                {
                    a = x;
                }
                else
                {
                    b = x;
                }

                if (fu <= fnfc || nfc == xf)
                {
                    (fulc, ffulc) = (nfc, fnfc);
                    (nfc, fnfc) = (x, fu);
                }
                else if (fu <= ffulc || fulc == xf || fulc == nfc)
                {
                    (fulc, ffulc) = (x, fu);
                }
            }

            xm = 0.5 * (a + b);
            tol1 = (sqrtEps * Math.Abs(xf)) + (xatol / 3.0);
            tol2 = 2.0 * tol1;
            if (num >= maxIterations)
            {
                converged = false;
                break;
            }
        }

        return new ScalarMinimum(xf, fx, converged, num);
    }

    /// <summary>Максимум функции на отрезке: минимум функции с обратным знаком.</summary>
    /// <param name="f">Функция</param>
    /// <param name="lower">Левая граница</param>
    /// <param name="upper">Правая граница</param>
    /// <param name="xatol">Абсолютная точность по аргументу</param>
    /// <param name="maxIterations">Наибольшее число вычислений функции</param>
    public static ScalarMinimum Maximize(Func<double, double> f, double lower, double upper,
        double xatol = 1e-5, int maxIterations = 500)
    {
        ArgumentNullException.ThrowIfNull(f);
        ScalarMinimum m = Minimize(x => -f(x), lower, upper, xatol, maxIterations);
        return m with { Value = -m.Value };
    }
}
