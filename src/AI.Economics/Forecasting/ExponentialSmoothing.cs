using System;
using AI.DataStructs.Algebraic;
using AI.Econometrics;
using Seasonality = AI.Econometrics.SeasonalityType;

namespace AI.Economics.Forecasting;

/// <summary>Вид сезонной составляющей (прежнее имя; понятие модели живёт в AI.Econometrics).</summary>
[Obsolete("Используйте AI.Econometrics.SeasonalityType.")]
public enum SeasonalityType
{
    /// <summary>Сезонности нет.</summary>
    None = Seasonality.None,

    /// <summary>Аддитивная: сезонный размах не зависит от уровня ряда.</summary>
    Additive = Seasonality.Additive,

    /// <summary>Мультипликативная: сезонный размах растёт вместе с уровнем.</summary>
    Multiplicative = Seasonality.Multiplicative,
}

/// <summary>
/// Экспоненциальное сглаживание для прогнозов: фасад над <see cref="ExponentialSmoothingModel"/> (AI.Econometrics),
/// собирающий <see cref="ForecastResult"/> с толкованием.
/// </summary>
public sealed class ExponentialSmoothing
{
    private readonly ExponentialSmoothingModel _model = new();

    /// <summary>Вес уровня.</summary>
    public double Alpha => _model.Alpha;

    /// <summary>Вес тренда.</summary>
    public double Beta => _model.Beta;

    /// <summary>Вес сезонности.</summary>
    public double Gamma => _model.Gamma;

    /// <summary>Коэффициент затухания тренда.</summary>
    public double Phi => _model.Phi;

    /// <summary>Обучает модель и строит прогноз.</summary>
    /// <param name="series">Исторический ряд.</param>
    /// <param name="horizon">Горизонт прогноза.</param>
    /// <param name="season">Длина сезонного цикла; 1 отключает сезонность.</param>
    /// <param name="seasonality">Вид сезонной составляющей.</param>
    /// <param name="damped">Использовать ли затухающий тренд.</param>
    /// <param name="withTrend">Включать ли тренд.</param>
    /// <param name="confidenceLevel">Уровень доверия интервалов.</param>
    /// <returns>Прогноз с интервалами и диагностикой.</returns>
    public ForecastResult Fit(
        Vector series, int horizon, int season = 1, Seasonality seasonality = Seasonality.None,
        bool damped = true, bool withTrend = true, double confidenceLevel = 0.9) =>
        ForecastResult.From(_model.Fit(series, horizon, season, seasonality, damped, withTrend, confidenceLevel));

    /// <summary>Обучает модель и строит прогноз (прежний тип сезонности).</summary>
    /// <param name="series">Исторический ряд.</param>
    /// <param name="horizon">Горизонт прогноза.</param>
    /// <param name="season">Длина сезонного цикла; 1 отключает сезонность.</param>
    /// <param name="seasonality">Вид сезонной составляющей.</param>
    /// <param name="damped">Использовать ли затухающий тренд.</param>
    /// <param name="withTrend">Включать ли тренд.</param>
    /// <param name="confidenceLevel">Уровень доверия интервалов.</param>
    /// <returns>Прогноз с интервалами и диагностикой.</returns>
    [Obsolete("Используйте перегрузку с AI.Econometrics.SeasonalityType.")]
    public ForecastResult Fit(
        Vector series, int horizon, int season, SeasonalityType seasonality,
        bool damped = true, bool withTrend = true, double confidenceLevel = 0.9) =>
        Fit(series, horizon, season, (Seasonality)seasonality, damped, withTrend, confidenceLevel);

    /// <summary>Подбирает лучшую конфигурацию сглаживания по AIC (см. <see cref="ExponentialSmoothingModel.AutoFit"/>).</summary>
    /// <param name="series">Исторический ряд.</param>
    /// <param name="horizon">Горизонт прогноза.</param>
    /// <param name="season">Длина сезонного цикла.</param>
    /// <param name="confidenceLevel">Уровень доверия интервалов.</param>
    /// <returns>Прогноз лучшей конфигурации.</returns>
    public static ForecastResult AutoFit(Vector series, int horizon, int season = 1, double confidenceLevel = 0.9) =>
        ForecastResult.From(ExponentialSmoothingModel.AutoFit(series, horizon, season, confidenceLevel));
}
