/*
 * Создано в SharpDevelop.
 * Пользователь: admin
 * Дата: 10.08.2018
 * Время: 13:35
 * 
 * Для изменения этого шаблона используйте меню "Инструменты | Параметры | Кодирование | Стандартные заголовки".
 */
using AI.DataStructs;
using AI.DataStructs.Algebraic;
using AI.DataStructs.Json;
using AI.HighLevelFunctions;
using AI.MathUtils.Algebra;
using AI.Statistics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;


namespace AI.ML.Regression;

/// <summary>
/// Множественная линейная регрессия
/// </summary>
[Serializable]
public class MultipleRegression : IRegression
{
    private Vector _param, std, mean;

    [JsonIgnore] private Vector[] _x;
    [JsonIgnore] private double[] _y;
    [JsonIgnore] private int n;
    [JsonIgnore] private int m;
    [JsonIgnore] private readonly bool IsScale;

    // JSON-свойства для приватных полей модели
    [JsonPropertyName("_param")] public Vector SerParam { get => _param; set => _param = value; }
    [JsonPropertyName("_std")]   public Vector SerStd   { get => std;    set => std    = value; }
    [JsonPropertyName("_mean")]  public Vector SerMean  { get => mean;   set => mean   = value; }

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        Converters = { new VectorJsonConverter() }
    };

    /// <summary>
    /// Параметры модели
    /// </summary>
    [JsonIgnore]
    public Vector Parammetrs
    {
        get;
        private set;
    }

    /// <summary>
    /// Предупреждения последнего обучения <see cref="Train"/>: линейная зависимость признаков,
    /// сильная мультиколлинеарность (от МНК ядра <see cref="OrdinaryLeastSquares"/>); пусто — замечаний нет
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<string> Warnings { get; private set; } = [];



    /// <summary>
    /// Множественная линейная регрессия
    /// </summary>
    /// <param name="isScale">Стоит ли применить масштабирование к данным</param>
    public MultipleRegression(bool isScale = false)
    {
        IsScale = isScale;
    }


    /// <summary>
    /// Множественная линейная регрессия
    /// </summary>
    /// <param name="path">Путь до модели</param>
    public MultipleRegression(string path)
    {
        LoadModel(path);
    }

    /// <summary>
    /// Прогноз
    /// </summary>
    /// <param name="vect">Вектор входных данных</param>
    /// <returns>Выход</returns>
    public double Predict(Vector vect)
    {
        if (_param == null) return 0;

        Vector inp = vect.AddOne();
        inp -= mean;

        // Признак без разброса при обучении нормировался в нули (Vector.ScaleData) — так же и здесь, а не 0/0
        for (int i = 0; i < inp.Count; i++)
            inp[i] = std[i] == 0 ? 0 : inp[i] / std[i];

        return Vector.Dot(inp, _param);
    }


    /// <summary>
    /// Прогноз
    /// </summary>
    /// <param name="inp">Вектора входа</param>
    /// <returns>Вектор выхода</returns>
    public Vector Predict(Vector[] inp)
    {
        Vector outp = new Vector(inp.Length);

        for (int i = 0; i < inp.Length; i++)
            outp[i] = Predict(inp[i]);

        return outp;
    }


    /// <summary>
    /// Сохранение модели
    /// </summary>
    /// <param name="path">Путь до файла</param>
    public void SaveModel(string path)
    {
        try
        {
            SafeSerializer.Save(path, this, _jsonOptions);
        }
        catch (Exception ex)
        {
            throw new ArgumentException("Ошибка сохранения", ex);
        }
    }

    /// <summary>
    /// Загрузка модели
    /// </summary>
    /// <param name="path">Путь до файла</param>
    public void LoadModel(string path)
    {
        try
        {
            var mR = SafeSerializer.Load<MultipleRegression>(path, _jsonOptions);
            std    = mR.std;
            mean   = mR.mean;
            _param = mR._param;
        }
        catch (Exception ex)
        {
            throw new ArgumentException("Ошибка загрузки", ex);
        }
    }

    /// <summary>
    /// Обучение множественной регрессии
    /// </summary>
    /// <param name="data">Признаки</param>
    /// <param name="targets">Целевые выходы</param>
    public void Train(Vector[] data, Vector targets)
    {
        DataPrepaire(data, targets);

        // Признаки с единицей впереди (AddOne) — матрица плана со столбцом констант; решение — МНК ядра (QR, без
        // нормальных уравнений), при линейной зависимости признаков — решение наименьшей нормы и предупреждение
        LeastSquaresFit fit = OrdinaryLeastSquares.Fit(Matrix.FromVectorsAsRows(_x), new Vector(_y));
        _param = fit.Coefficients;
        Warnings = fit.Warnings;
    }

    /// <summary>
    /// Обучение с штрафом L1/L2 (эластичная сеть) — канон ядра <see cref="ElasticNet"/>: координатный спуск, как
    /// sklearn <c>ElasticNet</c>; свободный член не штрафуется. Предупреждение «не сошлось» — в <see cref="Warnings"/>.
    /// </summary>
    /// <param name="data">Признаки.</param>
    /// <param name="targets">Целевые выходы.</param>
    /// <param name="alpha">Сила штрафа α.</param>
    /// <param name="l1Ratio">Доля L1 ρ ∈ [0; 1]: 0 — гребень, 1 — лассо.</param>
    public void TrainElasticNet(Vector[] data, Vector targets, double alpha, double l1Ratio = 0.5)
    {
        DataPrepaire(data, targets);

        // _x — признаки с единицей впереди (AddOne): единицу отбрасываем, свободный член считает канон
        var features = new Vector[n];
        for (int i = 0; i < n; i++) features[i] = _x[i].GetInterval(1, m);

        ElasticNetFit fit = ElasticNet.Fit(Matrix.FromVectorsAsRows(features), new Vector(_y), alpha, l1Ratio, tolerance: 1e-8, maxIterations: 10000);
        _param = new Vector(fit.Coefficients.Count + 1);
        _param[0] = fit.Intercept;
        for (int k = 0; k < fit.Coefficients.Count; k++) _param[k + 1] = fit.Coefficients[k];

        Warnings = fit.Converged ? [] : [$"эластичная сеть не сошлась за {fit.Iterations} проходов"];
    }

    /// <summary>
    /// Прежнее обучение «спуском» со штрафом. Было: к производной прибавлялась константа l1 вместо l1·sign(w) (веса
    /// уползали на lr·l1·n за эпоху), накопленная производная не сбрасывалась между эпохами. Теперь — та же цель
    /// Σ½(ŷ − y)² + l1·‖w‖₁ + ½·l2·‖w‖², решённая точно (<see cref="TrainElasticNet"/>, α = (l1 + l2)/n,
    /// ρ = l1/(l1 + l2)); свободный член не штрафуется; <paramref name="epoch"/> и <paramref name="lr"/> не нужны.
    /// </summary>
    [Obsolete("Используйте TrainElasticNet(data, targets, alpha, l1Ratio) (реестр № 75); epoch и lr больше не действуют.")]
    public void TrainGrad(Vector[] data, Vector targets, double epoch, double lr, double l1, double l2)
    {
        double total = l1 + l2;
        if (total == 0) Train(data, targets);
        else TrainElasticNet(data, targets, total / data.Length, l1 / total);
    }

    /// <summary>
    /// Пред. обработка
    /// </summary>
    /// <param name="data"></param>
    /// <param name="targets"></param>
    private void DataPrepaire(Vector[] data, Vector targets)
    {
        n = data.Length;
        m = data[0].Count + 1;

        if (IsScale)
        {
            _x = Vector.ScaleData(data);
            std = FunctionsForEachElements.Sqrt(Statistic.EnsembleDispersion(data));
            mean = Statistic.MeanVector(data);
            std = std.AddOne();
            mean = mean.Shift(1);
        }
        else
        {
            std = new Vector(m) + 1;
            mean = new Vector(m);
            _x = new Vector[n];

            for (int i = 0; i < n; i++)
                _x[i] = data[i].Clone();
        }

        // append one to feaures
        for (int i = 0; i < n; i++)
            _x[i] = _x[i].AddOne();

        _y = targets;
    }
}
