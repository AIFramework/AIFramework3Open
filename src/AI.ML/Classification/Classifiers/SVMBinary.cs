using AI.DataStructs.Algebraic;
using System;

namespace AI.ML.Classification;

/// <summary>
/// Прежний «линейный SVM» — адаптер над <see cref="SupportVectorClassifier"/> с линейным ядром.
/// </summary>
/// <remarks>
/// Прежде это был линейный классификатор со своим градиентным спуском по нескольким «опорным» точкам эпохи, а не
/// SVM: двойственную задачу он не решал, итог зависел от скорости и числа эпох. Теперь — SMO двойственной задачи
/// (как sklearn <c>SVC(kernel="linear")</c>); параметры спуска ни на что не влияют.
/// </remarks>
[Serializable]
[Obsolete("Используйте SupportVectorClassifier — SVM с двойственной задачей, SMO и ядрами (linear, RBF, полиномиальное).")]
public class SVMBinary : BaseClassifier<SVMBinary>
{
    /// <summary>Не используется: двойственная задача решается SMO.</summary>
    public double LearningRate { get; set; } = 0.01;

    /// <summary>Не используется: двойственная задача решается SMO.</summary>
    public int EpochesToPass { get; set; } = 10;

    /// <summary>Не используется.</summary>
    public double L1 { get; set; }

    /// <summary>Не используется.</summary>
    public double L2 { get; set; }

    /// <summary>Не используется.</summary>
    public double MinimalMargin { get; set; }

    /// <summary>Штраф за нарушение зазора.</summary>
    public double C { get; set; } = 1;

    /// <summary>Не используется: опорные векторы определяет решение двойственной задачи.</summary>
    public int NumSupportVectors { get; set; } = 2;

    /// <summary>Обученная машина.</summary>
    public SupportVectorClassifier Machine { get; set; } = new() { Kernel = SvmKernel.Linear };

    /// <summary>Создать.</summary>
    /// <param name="dim">Размерность (не используется).</param>
    public SVMBinary(int dim)
    {
    }

    /// <inheritdoc/>
    public override int Classify(Vector inp) => Machine.Classify(inp);

    /// <inheritdoc/>
    public override Vector ClassifyProbVector(Vector inp) => Machine.ClassifyProbVector(inp);

    /// <inheritdoc/>
    public override void Train(Vector[] features, int[] classes)
    {
        Machine = new SupportVectorClassifier { Kernel = SvmKernel.Linear, C = C };
        Machine.Train(features, classes);
    }
}
