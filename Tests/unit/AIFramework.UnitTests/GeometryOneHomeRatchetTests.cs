using System.Text.RegularExpressions;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Храповик геометрии (волна 6, Д13): каждый алгоритм написан один раз на <c>Vector3</c>, перегрузки на <c>Vector</c> —
/// мосты без своей логики. Признаки ищутся по формуле, а не по имени.
/// </summary>
public sealed partial class MathOneHomeRatchetTests
{
    private static readonly Dictionary<string, int> s_none = new(StringComparer.Ordinal);

    /// <summary>Ближайшая точка треугольника по зонам Вороного (Эриксон 5.1.5): было 4 копии.</summary>
    [Fact]
    public void ClosestPointOnTriangle_IsComputedInOneHome() =>
        AssertRatchet("ближайшая точка треугольника — PointTriangle.Weights", TriangleVoronoi(),
            new Dictionary<string, int>(StringComparer.Ordinal) { ["src/AI.Geometry/Distances/PointTriangle.cs"] = 1 });

    /// <summary>Ближайшие точки двух отрезков (Эриксон 5.1.9): было 2 копии.</summary>
    [Fact]
    public void SegmentSegment_IsComputedInOneHome() =>
        AssertRatchet("отрезок — отрезок — SegmentSegment.ClosestPoints", SegmentSegmentFormula(),
            new Dictionary<string, int>(StringComparer.Ordinal) { ["src/AI.Geometry/Distances/SegmentSegment.cs"] = 1 });

    /// <summary>Метод слоёв луч — коробка: было 3 копии с разным поведением на нулевой компоненте.</summary>
    [Fact]
    public void RayBoxSlabs_AreComputedInOneHome() =>
        AssertRatchet("луч — коробка — RayAabbIntersection", SlabFormula(),
            new Dictionary<string, int>(StringComparer.Ordinal) { ["src/AI.Geometry/Intersections/RayAabbIntersection.cs"] = 1 });

    /// <summary>Перпендикуляр к вектору выбором вспомогательной оси: было 5 копий, канон — Vector3.OrthonormalBasis.</summary>
    [Fact]
    public void PerpendicularByHelperAxis_IsNotHandRolled() =>
        AssertRatchet("перпендикуляр и базис — Vector3.OrthonormalBasis", HelperAxisPerpendicular(), s_none);

    /// <summary>Угол через арккосинус скалярного произведения теряет малые углы: канон — AngleRadians (atan2).</summary>
    [Fact]
    public void AngleBetweenVectors_IsNotAcosOfDot() =>
        AssertRatchet("угол между векторами — AnalyticGeometryFunctions.AngleRadians / Vector3.AngleRadians", AcosOfDot(), s_none);

    /// <summary>Матрица 3×3 на вектор: было 4 копии, канон — Vector3.Transform.</summary>
    [Fact]
    public void Matrix3TimesVector_IsComputedInOneHome() =>
        AssertRatchet("матрица 3×3 на вектор — Vector3.Transform", Matrix3Product(),
            new Dictionary<string, int>(StringComparer.Ordinal) { ["src/AI.Geometry/Primitives/Vector3.cs"] = 1 });

    /// <summary>Абсолютные пороги на ненормированных величинах: Eps.IsZero и Eps.Sign больше не вызываются.</summary>
    [Fact]
    public void AbsoluteGeometryThresholds_AreNotUsed() =>
        AssertRatchet("абсолютный порог — Eps.IsNegligible / IsDegenerate с масштабом", AbsoluteThreshold(), s_none);

    /// <summary>Обёртки предиката ориентации над кортежами: было 4, канон — RobustPredicates.Orient2D.</summary>
    [Fact]
    public void OrientationWrappers_AreNotRepeated() =>
        AssertRatchet("предикат ориентации — RobustPredicates.Orient2D", OrientationWrapper(),
            new Dictionary<string, int>(StringComparer.Ordinal) { ["src/AI.Geometry/Numerics/RobustPredicates.cs"] = 1 });

    /// <summary>
    /// Числовые допуски в коде AI.Geometry вне политики Eps (числа вида 1e-k). Было 54 в коде (без комментариев), стало 36.
    /// Оставшиеся — параметры методов, а не допуски сравнения: переход на ряд Тейлора (Quaternion, RigidTransform,
    /// выборка фон Мизеса), защита от деления на 0 (1e-300), допуски решателя эскизов и квадратуры, настроенные
    /// пороги контактов (параллельные оси SAT, сужение отрезка капсулы). Список только сокращается.
    /// </summary>
    [Fact]
    public void GeometryToleranceLiterals_OnlyDecrease() =>
        AssertRatchet("допуск вне политики Eps", ToleranceLiteral(), new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["src/AI.Geometry/Collision/BoxContacts.cs"] = 1,
            ["src/AI.Geometry/Collision/CapsuleContacts.cs"] = 4,
            ["src/AI.Geometry/Collision/CollisionDispatcher.cs"] = 1,
            ["src/AI.Geometry/Collision/Epa.cs"] = 3,
            ["src/AI.Geometry/Collision/Gjk.cs"] = 4,
            ["src/AI.Geometry/Collision/TimeOfImpact.cs"] = 1,
            ["src/AI.Geometry/Constraints/GeometricSketch.Constraints.cs"] = 1,
            ["src/AI.Geometry/Constraints/GeometricSketch.Solve.cs"] = 4,
            ["src/AI.Geometry/Curves/PlaneCurveMeasures.cs"] = 2,
            ["src/AI.Geometry/Hull/ConvexHull3D.cs"] = 2,
            ["src/AI.Geometry/MassProperties/MeshMass.cs"] = 1,
            ["src/AI.Geometry/Polygons/PolygonBoolean.cs"] = 1,
            ["src/AI.Geometry/Sampling/PolygonSampler.cs"] = 1,
            ["src/AI.Geometry/Sampling/SpaceSampling.cs"] = 4,
            ["src/AI.Geometry/Transforms/Homography.cs"] = 2,
            ["src/AI.Geometry/Transforms/Quaternion.cs"] = 3,
            ["src/AI.Geometry/Transforms/RigidTransform.cs"] = 1,
        }, path => path.StartsWith("src/AI.Geometry/", StringComparison.Ordinal) && !path.StartsWith("src/AI.Geometry/Numerics/", StringComparison.Ordinal));

    [GeneratedRegex(@"\(\s*d1\s*\*\s*d4\s*\)\s*-\s*\(\s*d3\s*\*\s*d2\s*\)|\bd1\s*\*\s*d4\s*-\s*d3\s*\*\s*d2\b")]
    private static partial Regex TriangleVoronoi();

    [GeneratedRegex(@"\(\s*b\s*\*\s*f\s*\)\s*-\s*\(\s*c\s*\*\s*e\s*\)")]
    private static partial Regex SegmentSegmentFormula();

    [GeneratedRegex(@"\(\s*[\w.]*[Mm]in[\w.\[\]]*\s*-\s*[\w.]*\b(o|origin|Origin)\b[\w.\[\]]*\s*\)\s*\*\s*inv")]
    private static partial Regex SlabFormula();

    [GeneratedRegex(@"Math\.Abs\(\s*\w+\.X\s*\)\s*<\s*0\.\d+\s*\?\s*new\s+Vector3")]
    private static partial Regex HelperAxisPerpendicular();

    [GeneratedRegex(@"Math\.Acos\(\s*Math\.Clamp\([^;]*\bDot\(")]
    private static partial Regex AcosOfDot();

    [GeneratedRegex(@"\[0,\s*0\]\s*\*\s*\w+\.X\s*\)\s*\+\s*\(\s*\w+\[0,\s*1\]")]
    private static partial Regex Matrix3Product();

    [GeneratedRegex(@"\bEps\.(IsZero|Sign)\(")]
    private static partial Regex AbsoluteThreshold();

    [GeneratedRegex(@"Orient2D\(\s*a\.X,\s*a\.Y")]
    private static partial Regex OrientationWrapper();

    [GeneratedRegex(@"\b\d+(\.\d+)?e-\d+\b|\b0\.9999\d*\b|\b0\.9995\b")]
    private static partial Regex ToleranceLiteral();
}
