using AI.DataStructs.Algebraic;
using AI.Statistics;

namespace AI.Psychology.Internal;

/// <summary>Мелкая численная арифметика, общая для моделей сборки</summary>
internal static class Numerics
{
    /// <summary>Логистическая функция без переполнения при больших по модулю аргументах</summary>
    public static double Logistic(double x)
        => x >= 0 ? 1 / (1 + Math.Exp(-x)) : Math.Exp(x) / (1 + Math.Exp(x));

    /// <summary>ln(1 + eˣ) без переполнения</summary>
    public static double Softplus(double x)
        => x > 0 ? x + Math.Log(1 + Math.Exp(-x)) : Math.Log(1 + Math.Exp(x));

    /// <summary>Прямая y = a + b·x методом наименьших квадратов и доля объяснённой дисперсии</summary>
    /// <remarks>Частный случай МНК ядра (<see cref="OrdinaryLeastSquares"/>) с матрицей плана [1, x].</remarks>
    /// <exception cref="ArgumentException">
    /// Длины не совпадают, пар не больше двух (МНК ядра требует остаточных степеней свободы), все x совпадают.
    /// </exception>
    public static (double Intercept, double Slope, double RSquared) Line(IReadOnlyList<double> x, IReadOnlyList<double> y)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);

        if (x.Count != y.Count)
            throw new ArgumentException("Нужны пары значений одинаковой длины", nameof(y));

        var design = new Matrix(x.Count, 2);
        var response = new Vector(y.Count);

        for (int i = 0; i < x.Count; i++)
        {
            RequireFinite(x[i], nameof(x));
            RequireFinite(y[i], nameof(y));

            design[i, 0] = 1;
            design[i, 1] = x[i];
            response[i] = y[i];
        }

        LeastSquaresFit fit = OrdinaryLeastSquares.Fit(design, response);

        if (fit.Rank < 2)
            throw new ArgumentException("Все значения аргумента совпадают: наклон не определён", nameof(x));

        // Все y одинаковы: прямая точная, доля объяснённой дисперсии по соглашению 1 (у МНК ядра она 0/0)
        double rSquared = double.IsNaN(fit.RSquared) ? 1 : fit.RSquared;

        return (fit.Coefficients[0], fit.Coefficients[1], rSquared);
    }

    /// <summary>Требует конечное число</summary>
    public static void RequireFinite(double value, string name)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(name, "Значение должно быть конечным числом");
    }

    /// <summary>Требует положительное конечное число</summary>
    public static void RequirePositive(double value, string name)
    {
        if (!(value > 0) || double.IsInfinity(value))
            throw new ArgumentOutOfRangeException(name, "Значение должно быть положительным конечным числом");
    }

    /// <summary>Требует вероятность из отрезка [0; 1]</summary>
    public static void RequireProbability(double value, string name)
    {
        if (!(value >= 0 && value <= 1))
            throw new ArgumentOutOfRangeException(name, "Вероятность лежит на отрезке [0; 1]");
    }
}
