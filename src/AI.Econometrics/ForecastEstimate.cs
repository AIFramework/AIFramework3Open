using System.Collections.Generic;
using AI.DataStructs.Algebraic;

namespace AI.Econometrics;

/// <summary>
/// Результат подгонки модели прогноза (ARIMA, экспоненциальное сглаживание): точечный прогноз с интервалами,
/// подогнанные значения, остатки, параметры и диагностика. Толкование для предметной области строится в её сборке
/// (AI.Economics <c>ForecastResult</c>).
/// </summary>
public sealed record ForecastEstimate
{
    /// <summary>Название модели.</summary>
    public string Model { get; init; } = string.Empty;

    /// <summary>Точечный прогноз.</summary>
    public Vector PointForecast { get; init; } = new Vector(0);

    /// <summary>Нижняя граница интервала.</summary>
    public Vector Lower { get; init; } = new Vector(0);

    /// <summary>Верхняя граница интервала.</summary>
    public Vector Upper { get; init; } = new Vector(0);

    /// <summary>Уровень доверия интервалов.</summary>
    public double ConfidenceLevel { get; init; } = 0.9;

    /// <summary>Подогнанные значения на истории.</summary>
    public Vector Fitted { get; init; } = new Vector(0);

    /// <summary>Остатки на истории.</summary>
    public Vector Residuals { get; init; } = new Vector(0);

    /// <summary>Оценённые параметры по именам.</summary>
    public IReadOnlyDictionary<string, double> Parameters { get; init; } = new Dictionary<string, double>();

    /// <summary>Оценка стандартного отклонения ошибки.</summary>
    public double Sigma { get; init; }

    /// <summary>Информационный критерий Акаике (в шкале суммы квадратов ошибок).</summary>
    public double Aic { get; init; } = double.NaN;

    /// <summary>MASE на истории.</summary>
    public double InSampleMase { get; init; } = double.NaN;

    /// <summary>Длина сезонного цикла.</summary>
    public int SeasonalPeriod { get; init; } = 1;

    /// <summary>Автокорреляция остатков на первом лаге.</summary>
    public double ResidualAutocorrelation { get; init; } = double.NaN;
}
