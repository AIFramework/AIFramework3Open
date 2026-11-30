using AI.DataStructs.Algebraic;
using AI.Statistics;
using System;

namespace AI.ML.Classification;

/// <summary>
/// Двухклассовый линейный классификатор — логистическая регрессия на каноне ядра <see cref="BinaryLogit"/>.
/// </summary>
/// <remarks>
/// <para>Как sklearn <c>LogisticRegression(penalty="l2", C)</c>: минимум Σ ln(1 + e^{−ỹᵢ(w·xᵢ + b)}) + ‖w‖²/(2C), свободный
/// член не штрафуется. Решение — метод Ньютона логита ядра с гребнем λ = 1/C, а не собственный градиентный спуск.</para>
/// <para>Прежде веса учились спуском с параметрами скорости, эпох и штрафов L1/L2, итог от них зависел и не был
/// оптимумом какой-либо названной задачи; веса не сохранялись при сериализации. Свойства спуска оставлены для
/// совместимости и ни на что не влияют.</para>
/// </remarks>
[Serializable]
public class LinearClassifierBinarry : BaseClassifier<LinearClassifierBinarry>
{
    /// <summary>Не используется: обучение — метод Ньютона логита.</summary>
    [Obsolete("Не используется: обучение — метод Ньютона логита (BinaryLogit).")]
    public double LearningRate { get; set; } = 0.01;

    /// <summary>Не используется.</summary>
    [Obsolete("Не используется: обучение — метод Ньютона логита (BinaryLogit).")]
    public int EpochesToPass { get; set; } = 10;

    /// <summary>Не используется.</summary>
    [Obsolete("Не используется: штраф задаёт C (гребень 1/C).")]
    public double L1 { get; set; }

    /// <summary>Не используется.</summary>
    [Obsolete("Не используется: штраф задаёт C (гребень 1/C).")]
    public double L2 { get; set; }

    /// <summary>Не используется.</summary>
    [Obsolete("Не используется: обучение — метод Ньютона логита (BinaryLogit).")]
    public double MinimalMargin { get; set; }

    /// <summary>Обратная сила L2-штрафа, как C в sklearn (гребень λ = 1/C); бесконечность — без штрафа.</summary>
    public double C { get; set; } = 1;

    /// <summary>Коэффициенты: [свободный член, веса признаков].</summary>
    public Vector Coefficients { get; set; } = new Vector(0);

    /// <summary>Создать.</summary>
    /// <param name="dim">Число признаков (сохранено для совместимости).</param>
    public LinearClassifierBinarry(int dim)
    {
    }

    /// <summary>Вероятность класса 1.</summary>
    /// <param name="inp">Объект.</param>
    public double Probability(Vector inp) => BinaryLogit.Probability(Coefficients, inp);

    /// <inheritdoc/>
    public override int Classify(Vector inp) => Probability(inp) >= 0.5 ? 1 : 0;

    /// <inheritdoc/>
    public override Vector ClassifyProbVector(Vector inp)
    {
        double p = Probability(inp);
        return new Vector(1 - p, p);
    }

    /// <inheritdoc/>
    public override void Train(Vector[] features, int[] classes)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(classes);
        if (features.Length != classes.Length || features.Length == 0)
            throw new ArgumentException("Объектов и меток должно быть поровну и больше нуля", nameof(classes));
        if (!(C > 0))
            throw new ArgumentOutOfRangeException(nameof(C), "C должно быть положительным");

        int n = features.Length, d = features[0].Count;
        var design = new Matrix(n, d + 1);
        var response = new Vector(n);
        for (int i = 0; i < n; i++)
        {
            design[i, 0] = 1;
            for (int j = 0; j < d; j++)
                design[i, j + 1] = features[i][j];
            response[i] = classes[i] switch
            {
                0 => 0,
                1 => 1,
                _ => throw new ArgumentException("Двухклассовый классификатор: метки 0 и 1", nameof(classes)),
            };
        }

        Coefficients = BinaryLogit.Fit(design, response, ridge: double.IsPositiveInfinity(C) ? 0 : 1 / C).Coefficients;
    }
}
