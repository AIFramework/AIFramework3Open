using AI.Geometry.Fitting;
using AI.Geometry.Transforms;
using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using AI.Geometry.Primitives;
using AI.Solvers.Chem.Structures;

namespace AI.Solvers.Chem.Dynamics;

/// <summary>
/// Результат совмещения структур
/// </summary>
/// <param name="Aligned">Совмещённая структура</param>
/// <param name="Rmsd">Среднеквадратичное отклонение после совмещения, ангстремы</param>
/// <param name="Rotation">Матрица поворота</param>
public readonly record struct AlignmentResult(MolecularStructure Aligned, double Rmsd, Matrix Rotation);

/// <summary>
/// Совмещение структур по Кабшу и связанные меры отклонения
/// </summary>
/// <remarks>
/// Поворот, наилучший в смысле наименьших квадратов, находится через сингулярное
/// разложение ковариационной матрицы. Отдельно исправляется случай det &lt; 0:
/// без этой поправки алгоритм может выдать отражение, которое формально уменьшает
/// отклонение, но превращает молекулу в её зеркальный образ.
/// </remarks>
public static class StructureAlignment
{
    /// <summary>
    /// Среднеквадратичное отклонение без совмещения
    /// </summary>
    /// <param name="first">Первая структура</param>
    /// <param name="second">Вторая структура</param>
    public static double Rmsd(MolecularStructure first, MolecularStructure second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        if (first.Count != second.Count)
            throw new ArgumentException("Структуры должны содержать одинаковое число атомов");

        return RigidAlignment.Rmsd(first.Atoms.Select(atom => atom.Position).ToArray(), second.Atoms.Select(atom => atom.Position).ToArray());
    }

    /// <summary>
    /// Совмещает структуру с образцом поворотом и переносом
    /// </summary>
    /// <param name="mobile">Совмещаемая структура</param>
    /// <param name="reference">Образец</param>
    /// <param name="indices">Номера атомов, по которым идёт совмещение; null - по всем</param>
    public static AlignmentResult Align(
        MolecularStructure mobile,
        MolecularStructure reference,
        IReadOnlyList<int> indices = null)
    {
        ArgumentNullException.ThrowIfNull(mobile);
        ArgumentNullException.ThrowIfNull(reference);

        if (mobile.Count != reference.Count)
            throw new ArgumentException("Структуры должны содержать одинаковое число атомов");

        indices ??= Enumerable.Range(0, mobile.Count).ToArray();

        if (indices.Count < 3)
            throw new ArgumentException("Для совмещения нужно не менее трёх атомов", nameof(indices));

        // Счёт — канон AI.Geometry RigidAlignment.Kabsch; здесь только атомы ↔ точки
        var mobilePoints = new Vector3[indices.Count];
        var referencePoints = new Vector3[indices.Count];

        for (int k = 0; k < indices.Count; k++)
        {
            mobilePoints[k] = mobile.Atoms[indices[k]].Position;
            referencePoints[k] = reference.Atoms[indices[k]].Position;
        }

        RigidTransform transform = RigidAlignment.Kabsch(mobilePoints, referencePoints);
        var aligned = new MolecularStructure { Cell = mobile.Cell, Name = mobile.Name };

        for (int i = 0; i < mobile.Count; i++)
            aligned.Add(mobile.Atoms[i].WithPosition(transform.Apply(mobile.Atoms[i].Position)));

        for (int k = 0; k < indices.Count; k++)
            mobilePoints[k] = aligned.Atoms[indices[k]].Position;

        return new AlignmentResult(aligned, RigidAlignment.Rmsd(mobilePoints, referencePoints), transform.Rotation.ToRotationMatrix3());
    }

    /// <summary>
    /// Среднеквадратичное отклонение каждого кадра траектории от образца
    /// </summary>
    /// <param name="trajectory">Траектория</param>
    /// <param name="reference">Образец; null - первый кадр</param>
    /// <param name="indices">Номера атомов для совмещения</param>
    public static double[] RmsdOverTime(
        Trajectory trajectory,
        MolecularStructure reference = null,
        IReadOnlyList<int> indices = null)
    {
        ArgumentNullException.ThrowIfNull(trajectory);

        reference ??= trajectory.Frames[0];
        var result = new double[trajectory.Count];

        for (int frame = 0; frame < trajectory.Count; frame++)
            result[frame] = Align(trajectory.Frames[frame], reference, indices).Rmsd;

        return result;
    }

    /// <summary>
    /// Среднеквадратичная флуктуация атомов по траектории, ангстремы
    /// </summary>
    /// <param name="trajectory">Траектория</param>
    /// <param name="align">Совмещать ли кадры перед расчётом</param>
    public static double[] Fluctuations(Trajectory trajectory, bool align = true)
    {
        ArgumentNullException.ThrowIfNull(trajectory);

        if (trajectory.Count < 2)
            throw new ArgumentException("Нужно не менее двух кадров", nameof(trajectory));

        MolecularStructure reference = trajectory.Frames[0];
        var frames = new List<MolecularStructure>(trajectory.Count);

        foreach (MolecularStructure frame in trajectory.Frames)
            frames.Add(align ? Align(frame, reference).Aligned : frame);

        int atoms = trajectory.AtomCount;
        var average = new Vector3[atoms];

        foreach (MolecularStructure frame in frames)
        {
            for (int atom = 0; atom < atoms; atom++)
                average[atom] += frame.Atoms[atom].Position;
        }

        for (int atom = 0; atom < atoms; atom++)
            average[atom] /= frames.Count;

        var fluctuations = new double[atoms];

        foreach (MolecularStructure frame in frames)
        {
            for (int atom = 0; atom < atoms; atom++)
            {
                Vector3 delta = frame.Atoms[atom].Position - average[atom];
                fluctuations[atom] += delta.Dot(delta);
            }
        }

        for (int atom = 0; atom < atoms; atom++)
            fluctuations[atom] = Math.Sqrt(fluctuations[atom] / frames.Count);

        return fluctuations;
    }
}
