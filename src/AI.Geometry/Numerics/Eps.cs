using AI.Extensions;
using System;

namespace AI.Geometry.Numerics;

/// <summary>
/// Политика допусков геометрии: все сравнения с нулём ведутся относительно масштаба входа.
/// </summary>
/// <remarks>
/// <para>Два допуска, оба безразмерные:</para>
/// <list type="bullet">
/// <item><see cref="Default"/> — геометрический: точки, параметры и расстояния, отличающиеся меньше чем на
/// <c>Default · масштаб</c>, считаются совпадающими (касание, конец отрезка, точка на окружности).</item>
/// <item><see cref="Roundoff"/> — вырожденность: определитель, векторное произведение или знаменатель, который по модулю
/// не больше <c>Roundoff · произведение длин сомножителей</c>, неотличим от ошибки округления (параллельные прямые,
/// вырожденный треугольник).</item>
/// </list>
/// <para>Абсолютный порог на ненормированной величине неверен: определитель отрезков длины 10⁻⁶ равен 10⁻¹², а на
/// координатах порядка 10⁶ ошибка округления того же определителя больше 10⁻⁴. Поэтому масштаб передаётся всегда.</para>
/// </remarks>
public static class Eps
{
    /// <summary>
    /// Геометрический допуск относительно масштаба входа.
    /// </summary>
    public const double Default = 1e-10;

    /// <summary>
    /// Допуск вырожденности относительно произведения длин сомножителей (несколько единиц машинного эпсилон).
    /// </summary>
    public const double Roundoff = 1e-14;

    /// <summary>
    /// Вырожденность величины, накопившей ошибку нескольких операций, относительно её масштаба: объём сетки, младшее
    /// сингулярное число, слияние узлов пересечения, вершина симплекса GJK (решение В5).
    /// </summary>
    /// <remarks>На два порядка выше <see cref="Roundoff"/>: ошибка таких величин — сумма многих округлений, а не одного.</remarks>
    public const double Accumulated = 1e-12;

    /// <summary>
    /// Наименьший масштаб, отличимый от нуля: защита знаменателя (длина, норма, масштаб), когда величина обращается в
    /// ноль точно — совпавшие точки, нулевой вектор (решение В5).
    /// </summary>
    /// <remarks>Не допуск сравнения: величины выше него сравниваются через <see cref="IsNegligible"/> и <see cref="IsDegenerate"/>.</remarks>
    public const double Tiny = 1e-300;

    /// <summary>
    /// Почти параллельные направления: квадрат синуса угла между ними (|a × b|² / (|a|²·|b|²)) не больше этого числа —
    /// угол меньше 10⁻³ рад. Контакты капсул и рёбер ящиков (решение В5).
    /// </summary>
    public const double NearParallel = 1e-6;

    /// <summary>
    /// Приблизительное равенство двух чисел с относительным и абсолютным допуском.
    /// В отличие от <see cref="AlgebraicStructsExtensions.ApproxEquals(double, double, double, double)"/>, NaN не равен ничему.
    /// </summary>
    public static bool ApproxEqual(double a, double b, double relTol = 1e-9, double absTol = 1e-12) =>
        !double.IsNaN(a) && !double.IsNaN(b) && AlgebraicStructsExtensions.ApproxEquals(a, b, relTol, absTol);

    /// <summary>
    /// Неотличима ли величина от нуля при масштабе <paramref name="scale"/>: |x| ≤ <see cref="Default"/>·scale.
    /// </summary>
    /// <param name="x">Величина той же размерности, что масштаб.</param>
    /// <param name="scale">Масштаб входа (длина, произведение длин); не отрицательный.</param>
    public static bool IsNegligible(double x, double scale) => Math.Abs(x) <= Default * scale;

    /// <summary>
    /// Вырожден ли определитель (произведение, знаменатель): |x| ≤ <see cref="Roundoff"/>·scale.
    /// </summary>
    /// <param name="x">Определитель.</param>
    /// <param name="scale">Произведение длин сомножителей определителя.</param>
    public static bool IsDegenerate(double x, double scale) => Math.Abs(x) <= Roundoff * scale;

    /// <summary>
    /// Знак числа с учётом абсолютного допуска: +1, -1 или 0.
    /// </summary>
    [Obsolete("Абсолютный порог неверен на ненормированных величинах. Знак ориентации — RobustPredicates.Orient2D, " +
              "сравнение с нулём — IsNegligible/IsDegenerate с масштабом входа.")]
    public static int Sign(double x, double eps = 1e-10) => x > eps ? 1 : x < -eps ? -1 : 0;

    /// <summary>
    /// Проверяет, является ли число нулём с учётом абсолютного допуска.
    /// </summary>
    [Obsolete("Абсолютный порог неверен на ненормированных величинах: используйте IsNegligible или IsDegenerate с масштабом входа.")]
    public static bool IsZero(double x, double eps = 1e-10) => Math.Abs(x) <= eps;
}
