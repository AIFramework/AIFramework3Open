using System;
using AI.DataStructs.Algebraic;
using AI.Econometrics;
using Order = AI.Econometrics.ArimaOrder;

namespace AI.Economics.Forecasting;

/// <summary>Порядок модели ARIMA (прежнее имя).</summary>
/// <remarks>Понятие модели живёт в AI.Econometrics; здесь — данные без логики и неявное преобразование.</remarks>
[Obsolete("Используйте AI.Econometrics.ArimaOrder.")]
public sealed record ArimaOrder
{
    /// <summary>Порядок авторегрессии.</summary>
    public int P { get; init; }

    /// <summary>Порядок обычного дифференцирования.</summary>
    public int D { get; init; }

    /// <summary>Порядок скользящего среднего.</summary>
    public int Q { get; init; }

    /// <summary>Порядок сезонной авторегрессии.</summary>
    public int SeasonalP { get; init; }

    /// <summary>Порядок сезонного дифференцирования.</summary>
    public int SeasonalD { get; init; }

    /// <summary>Порядок сезонного скользящего среднего.</summary>
    public int SeasonalQ { get; init; }

    /// <summary>Длина сезонного цикла; 1 отключает сезонную часть.</summary>
    public int Season { get; init; } = 1;

    /// <summary>Порядок в новом типе.</summary>
    /// <param name="order">Прежний порядок</param>
    public static implicit operator Order(ArimaOrder order) => order is null ? null! : new Order
    {
        P = order.P, D = order.D, Q = order.Q,
        SeasonalP = order.SeasonalP, SeasonalD = order.SeasonalD, SeasonalQ = order.SeasonalQ,
        Season = order.Season,
    };

    /// <inheritdoc />
    public override string ToString() => ((Order)this).ToString();
}

/// <summary>
/// Модель ARIMA/SARIMAX для прогнозов спроса: фасад над <see cref="ArimaModel"/> (AI.Econometrics), собирающий
/// <see cref="ForecastResult"/> с толкованием.
/// </summary>
public sealed class Arima
{
    private readonly ArimaModel _model = new();

    /// <summary>Порядок модели.</summary>
    public Order Order => _model.Order;

    /// <summary>Коэффициенты авторегрессии.</summary>
    public Vector AutoRegressive => _model.AutoRegressive;

    /// <summary>Коэффициенты скользящего среднего.</summary>
    public Vector MovingAverage => _model.MovingAverage;

    /// <summary>Коэффициенты внешних регрессоров.</summary>
    public Vector ExogenousCoefficients => _model.ExogenousCoefficients;

    /// <summary>Оценка стандартного отклонения ошибки.</summary>
    public double Sigma => _model.Sigma;

    /// <summary>Обучает модель и строит прогноз (прежний тип порядка приводится неявно).</summary>
    /// <param name="series">Исторический ряд.</param>
    /// <param name="order">Порядок модели.</param>
    /// <param name="horizon">Горизонт прогноза.</param>
    /// <param name="exogenous">Внешние регрессоры: строки — периоды истории и горизонта, столбцы — переменные.</param>
    /// <param name="confidenceLevel">Уровень доверия интервалов.</param>
    /// <returns>Прогноз с интервалами и диагностикой.</returns>
    public ForecastResult Fit(Vector series, Order order, int horizon, Matrix? exogenous = null, double confidenceLevel = 0.9) =>
        ForecastResult.From(_model.Fit(series, order, horizon, exogenous, confidenceLevel));

    /// <summary>Подбирает порядок модели перебором по сетке с выбором по AIC (см. <see cref="ArimaModel.AutoFit"/>).</summary>
    /// <param name="series">Исторический ряд.</param>
    /// <param name="horizon">Горизонт прогноза.</param>
    /// <param name="season">Длина сезонного цикла; 1 отключает сезонную часть.</param>
    /// <param name="maxOrder">Максимальный порядок обычных частей.</param>
    /// <param name="confidenceLevel">Уровень доверия интервалов.</param>
    /// <returns>Прогноз лучшей по AIC модели.</returns>
    public static ForecastResult AutoFit(Vector series, int horizon, int season = 1, int maxOrder = 2, double confidenceLevel = 0.9) =>
        ForecastResult.From(ArimaModel.AutoFit(series, horizon, season, maxOrder, confidenceLevel));
}
