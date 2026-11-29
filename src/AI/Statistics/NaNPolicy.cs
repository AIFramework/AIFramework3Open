using System;
using System.Threading;

namespace AI.Statistics;

/// <summary>
/// Правило обращения с <c>NaN</c> в описательной статистике: по умолчанию, как в numpy, <c>NaN</c> попадает в результат.
/// </summary>
/// <remarks>
/// <para>
/// Пропуск значений — решение вызывающего, и оно должно быть видно в коде. Два способа: параметр <c>skipNaN</c>
/// (<see cref="StatUtils.MeanAndVariance"/>, <see cref="Statistic.ExpectedValue(DataStructs.Algebraic.IAlgebraicStructure{double}, bool)"/>)
/// или область действия, которая распространяется на дисперсию, ковариацию, корреляцию, моменты и z-оценки:
/// </para>
/// <code>
/// using (NaNPolicy.Skip())
/// {
///     double mean = column.Mean();   // NaN выброшены
/// }
/// </code>
/// <para>
/// Область ограничена блоком и потоком выполнения (<see cref="AsyncLocal{T}"/>): параллельные вычисления в других
/// потоках её не видят, задачи, запущенные внутри блока, — видят. Глобального флага нет. Явный параметр сильнее области.
/// </para>
/// <para>
/// Прежде пропуск был умолчанием: среднее столбца с пропусками молча считалось по оставшимся значениям, и то, что
/// данных меньше, чем кажется, не было видно ни в результате, ни в коде.
/// </para>
/// </remarks>
public static class NaNPolicy
{
    private static readonly AsyncLocal<int> s_depth = new();

    /// <summary>Действует ли сейчас область пропуска <c>NaN</c>.</summary>
    public static bool SkipsNaN => s_depth.Value > 0;

    /// <summary>Открывает область, в которой описательная статистика выбрасывает <c>NaN</c>; закрывается <c>Dispose</c>.</summary>
    /// <returns>Область; вызывайте в <c>using</c>.</returns>
    public static IDisposable Skip()
    {
        s_depth.Value++;
        return new Scope();
    }

    /// <summary>Итоговое решение: явный параметр, а без него — действующая область.</summary>
    /// <param name="skipNaN">Явный параметр вызывающего; <c>null</c> — не задан.</param>
    public static bool Resolve(bool? skipNaN) => skipNaN ?? SkipsNaN;

    private sealed class Scope : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;

            _disposed = true;
            s_depth.Value = Math.Max(0, s_depth.Value - 1);
        }
    }
}
