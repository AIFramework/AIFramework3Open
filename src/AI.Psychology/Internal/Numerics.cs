using AI.DataStructs.Algebraic;
using AI.Statistics;

namespace AI.Psychology.Internal;

/// <summary>Мелкая численная арифметика, общая для моделей сборки</summary>
internal static class Numerics
{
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
            Require.Finite(x[i], nameof(x));
            Require.Finite(y[i], nameof(y));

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
}
