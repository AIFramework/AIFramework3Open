using AI.Statistics;
using System;
using System.Collections.Generic;
using System.Linq;
using AI.DataStructs.Algebraic;
using AI.Econometrics;
using AI.HighLevelFunctions;

using AI.Insights;

namespace AI.Economics.Survival;

/// <summary>Оценка одного коэффициента регрессии Кокса.</summary>
public sealed record CoxCoefficient
{
    /// <summary>Имя ковариаты.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Оценка коэффициента <c>beta</c>.</summary>
    public double Beta { get; init; }

    /// <summary>Стандартная ошибка оценки.</summary>
    public double StandardError { get; init; }

    /// <summary>
    /// Отношение рисков <c>exp(beta)</c>: во сколько раз меняется мгновенный
    /// риск оттока при росте признака на единицу.
    /// </summary>
    public double HazardRatio { get; init; }

    /// <summary>Нижняя граница доверительного интервала отношения рисков.</summary>
    public double HazardRatioLower { get; init; }

    /// <summary>Верхняя граница доверительного интервала отношения рисков.</summary>
    public double HazardRatioUpper { get; init; }

    /// <summary>Статистика Вальда <c>beta / SE</c>.</summary>
    public double ZScore { get; init; }

    /// <summary>Двустороннее p-значение.</summary>
    public double PValue { get; init; }
}

/// <summary>
/// Регрессия пропорциональных рисков Кокса: какие признаки клиента ускоряют
/// или замедляют его уход.
/// </summary>
/// <remarks>
/// <para>
/// Модель <c>h(t | x) = h0(t) exp(beta' x)</c>. Базовый риск <c>h0(t)</c>
/// остаётся непараметрическим — это и делает метод устойчивым: форму кривой
/// оттока угадывать не нужно, оцениваются только относительные эффекты.
/// </para>
/// <para>
/// Совпадающие моменты событий обрабатываются приближением Бреслоу.
/// Ответ на вопрос «кто уйдёт и когда» собирается из двух частей:
/// <see cref="Coefficients"/> объясняют, кто в группе риска, а
/// <see cref="PredictSurvival"/> даёт индивидуальную кривую дожития.
/// </para>
/// </remarks>
public sealed partial class CoxProportionalHazards
{
    // Счёт — AI.Econometrics.CoxRegression (единственная реализация); здесь — записи клиентов, таблица и толкование
    private CoxFit? _fit;

    private bool _informationLost;

    /// <summary>Оценки коэффициентов.</summary>
    public IReadOnlyList<CoxCoefficient> Coefficients { get; private set; } = [];

    /// <summary>Логарифм частичного правдоподобия в точке оптимума.</summary>
    public double LogPartialLikelihood { get; private set; }

    /// <summary>Индекс конкордации Харрелла — доля верно упорядоченных пар.</summary>
    public double ConcordanceIndex { get; private set; }

    /// <summary>Число итераций Ньютона до сходимости.</summary>
    public int Iterations { get; private set; }

    /// <summary>Моменты, в которых оценён базовый накопленный риск.</summary>
    public Vector BaselineTimes => new(_fit?.BaselineTimes ?? []);

    /// <summary>Базовый накопленный риск по Бреслоу.</summary>
    public Vector BaselineCumulativeHazard => new(_fit?.BaselineCumulativeHazard ?? []);

    /// <summary>Обучает модель методом Ньютона — Рафсона по частичному правдоподобию.</summary>
    /// <param name="data">Наблюдения с заполненными ковариатами.</param>
    /// <param name="covariateNames">Имена ковариат для отчёта.</param>
    /// <param name="maxIterations">Максимум итераций Ньютона.</param>
    /// <param name="tolerance">Порог сходимости по приросту правдоподобия.</param>
    /// <exception cref="ArgumentNullException">Данные не заданы.</exception>
    /// <exception cref="ArgumentException">Нет ковариат или наблюдений.</exception>
    /// <exception cref="InvalidOperationException">
    /// Информационная матрица в начальной точке не положительно определена: ковариаты постоянны,
    /// линейно зависимы или событий нет.
    /// </exception>
    public void Fit(
        IReadOnlyList<SurvivalRecord> data,
        IReadOnlyList<string>? covariateNames = null,
        int maxIterations = 50,
        double tolerance = 1e-9)
    {
        ArgumentNullException.ThrowIfNull(data);

        List<SurvivalRecord> ordered = [.. data.Where(r => r.Covariates is { Count: > 0 }).OrderBy(r => r.Time)];
        if (ordered.Count == 0)
            throw new ArgumentException("Нужны наблюдения с ковариатами.", nameof(data));

        int p = ordered[0].Covariates!.Count;
        int n = ordered.Count;
        var x = new double[n, p];

        for (int i = 0; i < n; i++)
        {
            Vector cov = ordered[i].Covariates!;
            for (int j = 0; j < p; j++) x[i, j] = cov[j];
        }

        CoxFit fit = CoxRegression.Fit(x, [.. ordered.Select(r => r.Time)], [.. ordered.Select(r => r.Event)], maxIterations, tolerance);
        _fit = fit;
        _informationLost = fit.Covariance is null;
        Iterations = fit.Iterations;
        LogPartialLikelihood = fit.LogPartialLikelihood;

        var names = covariateNames is { Count: > 0 }
            ? covariateNames
            : Enumerable.Range(1, p).Select(i => $"x{i}").ToArray();

        var coefficients = new List<CoxCoefficient>(p);
        for (int j = 0; j < p; j++)
        {
            double se = fit.StandardError(j);
            // Модель правдоподобия: z, p и интервал по нормальному закону — общее правило таблицы коэффициентов
            CoefficientEstimate row = CoefficientEstimate.Table([fit.Beta[j]], [se > 0 ? se : double.NaN], double.PositiveInfinity)[0];

            coefficients.Add(new CoxCoefficient
            {
                Name = j < names.Count ? names[j] : $"x{j + 1}",
                Beta = fit.Beta[j],
                StandardError = se,
                HazardRatio = Math.Exp(fit.Beta[j]),
                HazardRatioLower = Math.Exp(row.Low),
                HazardRatioUpper = Math.Exp(row.High),
                ZScore = row.Statistic,
                PValue = row.PValue,
            });
        }

        Coefficients = coefficients;
        ConcordanceIndex = fit.ConcordanceIndex;
    }

    /// <summary>Линейный предиктор <c>beta' x</c> — логарифм относительного риска.</summary>
    /// <param name="covariates">Ковариаты клиента.</param>
    /// <returns>Значение линейного предиктора.</returns>
    /// <exception cref="ArgumentNullException">Ковариаты не заданы.</exception>
    public double RiskScore(Vector covariates)
    {
        ArgumentNullException.ThrowIfNull(covariates);
        return _fit?.RiskScore(covariates.ToArray()) ?? 0;
    }

    /// <summary>
    /// Индивидуальная кривая дожития <c>S(t | x) = exp(-H0(t) exp(beta' x))</c>.
    /// </summary>
    /// <param name="covariates">Ковариаты клиента.</param>
    /// <returns>Значения кривой в моменты <see cref="BaselineTimes"/>.</returns>
    public Vector PredictSurvival(Vector covariates) => new(_fit?.PredictSurvival(covariates.ToArray()) ?? []);
}
