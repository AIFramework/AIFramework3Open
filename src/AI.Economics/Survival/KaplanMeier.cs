using System;
using System.Collections.Generic;
using System.Linq;
using AI.DataStructs.Algebraic;
using AI.Statistics;

using AI.Insights;

namespace AI.Economics.Survival;

/// <summary>
/// Непараметрическая оценка Каплана — Мейера: кривая доживания клиентов
/// с учётом цензурирования.
/// </summary>
/// <remarks>
/// Оценка не предполагает никакой формы кривой — в этом её сила и слабость.
/// Она честно показывает, что происходило на данных, но не экстраполируется
/// за горизонт наблюдений: для этого нужна параметрическая подгонка
/// (<see cref="AI.Economics.Cohorts.RetentionFitter"/>).
/// </remarks>
public sealed partial class KaplanMeier
{
    // Счёт — AI.Statistics.SurvivalAnalysis (единственная реализация); здесь — наблюдения клиентов и толкование
    private KaplanMeierCurve _curve = new([], [], [], [], [], [], double.NaN, 0.95);

    /// <summary>Моменты событий, по возрастанию.</summary>
    public Vector Times => new(_curve.Times);

    /// <summary>Оценка доли доживших в моменты событий.</summary>
    public Vector SurvivalCurve => new(_curve.Survival);

    /// <summary>Нижняя граница доверительного интервала (лог-логарифмическое преобразование).</summary>
    public Vector Lower => new(_curve.Lower);

    /// <summary>Верхняя граница доверительного интервала.</summary>
    public Vector Upper => new(_curve.Upper);

    /// <summary>Число клиентов под риском в каждый момент события.</summary>
    public Vector AtRisk => new(_curve.AtRisk);

    /// <summary>Число событий в каждый момент.</summary>
    public Vector Events => new(_curve.Events);

    /// <summary>Медианное время жизни; <c>NaN</c>, если кривая не опустилась до 0,5.</summary>
    public double MedianSurvivalTime => _curve.MedianSurvivalTime;

    /// <summary>Уровень доверия интервалов.</summary>
    public double ConfidenceLevel => _curve.ConfidenceLevel;

    /// <summary>Кривая в виде результата ядра.</summary>
    public KaplanMeierCurve Curve => _curve;

    /// <summary>Строит оценку по наблюдениям.</summary>
    /// <param name="data">Наблюдения дожития.</param>
    /// <param name="confidenceLevel">Уровень доверия интервалов.</param>
    /// <exception cref="ArgumentNullException">Данные не заданы.</exception>
    /// <exception cref="ArgumentException">Данные пусты.</exception>
    public void Fit(IReadOnlyList<SurvivalRecord> data, double confidenceLevel = 0.95)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Count == 0) throw new ArgumentException("Пустая выборка.", nameof(data));

        _curve = SurvivalAnalysis.KaplanMeier([.. data.Select(r => r.Time)], [.. data.Select(r => r.Event)], confidenceLevel);
    }

    /// <summary>Значение кривой доживания в произвольный момент (ступенчатая функция).</summary>
    /// <param name="time">Момент времени.</param>
    /// <returns>Доля доживших.</returns>
    public double SurvivalAt(double time) => _curve.SurvivalAt(time);

    /// <summary>
    /// Ограниченное среднее время жизни — площадь под кривой до момента
    /// <paramref name="tau"/>. В отличие от медианы определено всегда.
    /// </summary>
    /// <param name="tau">Правая граница интегрирования.</param>
    /// <returns>Ожидаемое время жизни на отрезке [0; tau].</returns>
    public double RestrictedMeanSurvival(double tau) => _curve.RestrictedMeanSurvival(tau);

    /// <summary>
    /// Лог-ранговый критерий сравнения кривых двух групп.
    /// </summary>
    /// <param name="data">Наблюдения с заполненным полем <see cref="SurvivalRecord.Group"/>.</param>
    /// <param name="groupA">Метка первой группы.</param>
    /// <param name="groupB">Метка второй группы.</param>
    /// <returns>Статистика хи-квадрат с одной степенью свободы и p-значение.</returns>
    /// <exception cref="ArgumentNullException">Данные не заданы.</exception>
    public static (double ChiSquare, double PValue) LogRankTest(
        IReadOnlyList<SurvivalRecord> data, int groupA = 0, int groupB = 1)
    {
        ArgumentNullException.ThrowIfNull(data);

        return SurvivalAnalysis.LogRank([.. data.Select(r => r.Time)], [.. data.Select(r => r.Event)], [.. data.Select(r => r.Group)], groupA, groupB);
    }
}
