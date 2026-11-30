using AI.DataStructs.Algebraic;
using AI.Geometry.Conics;
using AI.Geometry.Distances;
using AI.Geometry.Fitting;
using AI.Geometry.Intersections;
using AI.Geometry.Numerics;
using AI.Geometry.Primitives;
using AI.Geometry.Transforms;
using AI.HighLevelFunctions;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Геометрия на одном каноне (волна 6, Д13/Д14, разведка domain §5.2): каждое исправление — с эталоном стенда
/// <c>разведка\domain\harness\geometry</c> (аналитический ответ или numpy/scipy) и прежним числом в имени.
/// </summary>
public sealed class GeometryCanonTests
{
    private static Vector V(params double[] x) => new(x);

    // --- Абсолютный порог Eps.IsZero 1e-10 на ненормированных величинах (5.4) ---

    /// <summary>Отрезки длины 1e-6 крест-накрест: было null, стало (5e-7, 5e-7).</summary>
    [Fact]
    public void SegmentSegment_TinySegments_Intersect()
    {
        const double s = 1e-6;
        Vector hit = SegmentSegmentIntersection.Intersect(new Segment(V(0, 0), V(s, s)), new Segment(V(0, s), V(s, 0)));
        Assert.NotNull(hit);
        Assert.Equal(5e-7, hit[0], 1e-20);
        Assert.Equal(5e-7, hit[1], 1e-20);
    }

    /// <summary>Отрезки под углом 2e-11: было null («параллельны»), стало (0,5; 0).</summary>
    [Fact]
    public void SegmentSegment_NearlyParallel_Intersect()
    {
        Vector hit = SegmentSegmentIntersection.Intersect(new Segment(V(0, 0), V(1, 0)), new Segment(V(0, -1e-11), V(1, 1e-11)));
        Assert.NotNull(hit);
        Assert.Equal(0.5, hit[0], 1e-9);
        Assert.Equal(0, hit[1], 1e-15);
    }

    /// <summary>Пересечение на координатах 1e6 (UTM): точка находится, ошибка на уровне округления координат.</summary>
    [Fact]
    public void SegmentSegment_AtCoordinates1e6_Intersect()
    {
        Vector hit = SegmentSegmentIntersection.Intersect(
            new Segment(V(1e6, 1e6), V(1e6 + 2, 1e6 + 2)), new Segment(V(1e6, 1e6 + 2), V(1e6 + 2, 1e6)));
        Assert.NotNull(hit);
        Assert.Equal(1e6 + 1, hit[0], 1e-9);
        Assert.Equal(1e6 + 1, hit[1], 1e-9);
    }

    /// <summary>Треугольник со стороной 1e-6, луч в середину: было null, стало t = 1.</summary>
    [Fact]
    public void RayTriangle_TinyTriangle_IsHit()
    {
        const double s = 1e-6;
        double? t = RayTriangleIntersection.Intersect(new Ray(V(s / 4, s / 4, -1), V(0, 0, 1)), new Triangle(V(0, 0, 0), V(s, 0, 0), V(0, s, 0)));
        Assert.Equal(1, t!.Value, 1e-12);
    }

    /// <summary>Плоскости x = 0 и y = 0 с нормалями длины 1e-3: было null, стало прямая — ось z.</summary>
    [Fact]
    public void PlanePlane_ShortNormals_IntersectAlongZ()
    {
        Line3D line = PlanePlaneIntersection.Intersect(new Plane(V(1e-3, 0, 0), 0), new Plane(V(0, 1e-3, 0), 0))!;
        Assert.NotNull(line);
        Assert.Equal(0, line.Point[0], 1e-15);
        Assert.Equal(0, line.Point[1], 1e-15);
        Assert.True(Math.Abs(line.Direction[2]) > 0 && line.Direction[0] == 0 && line.Direction[1] == 0);
    }

    /// <summary>Плоскости x = 1, y = 2, z = 3 с нормалями 1e-4: было null, стало (1, 2, 3).</summary>
    [Fact]
    public void ThreePlanes_ShortNormals_MeetAtPoint()
    {
        Vector p = ThreePlanesIntersection.Intersect(
            new Plane(V(1e-4, 0, 0), -1e-4), new Plane(V(0, 1e-4, 0), -2e-4), new Plane(V(0, 0, 1e-4), -3e-4))!;
        Assert.Equal(1, p[0], 1e-12);
        Assert.Equal(2, p[1], 1e-12);
        Assert.Equal(3, p[2], 1e-12);
    }

    /// <summary>Тройка (0,0), (s,0), (0,s) при s = 1e-6 и 1e-8: пороговый предикат давал 0, точный +1.</summary>
    [Theory]
    [InlineData(1e-6)]
    [InlineData(1e-8)]
    public void Orientation_TinyTriangle_IsCounterClockwise(double s)
    {
#pragma warning disable CS0618 // проверяется адаптер прежнего имени
        Assert.Equal(1, AI.Geometry.Polygons.Orientation2D.Orient(V(0, 0), V(s, 0), V(0, s)));
#pragma warning restore CS0618
        Assert.Equal(1, RobustPredicates.Orient2D(V(0, 0), V(s, 0), V(0, s)));
    }

    // --- LineLine.ClosestPoints с порогом 1e-20 (5.5) ---

    /// <summary>Прямые с направлениями длины 1e-6, скрещивающиеся под 90°: было (5, 0, 0), стало (0, 0, 0).</summary>
    [Fact]
    public void LineLine_ShortDirections_AreNotParallel()
    {
        var (onA, onB) = LineLine.ClosestPoints(new Line3D(V(5, 0, 0), V(1e-6, 0, 0)), new Line3D(V(0, 7, 1), V(0, 1e-6, 0)));
        Assert.Equal(0, onA[0], 1e-9);
        Assert.Equal(0, onB[1], 1e-9);
        Assert.Equal(1, LineLine.Distance(new Line3D(V(5, 0, 0), V(1e-6, 0, 0)), new Line3D(V(0, 7, 1), V(0, 1e-6, 0))), 1e-12);
    }

    // --- RayAabb вдоль грани — NaN (5.6) ---

    /// <summary>Луч в плоскости грани [0,1]³: было (NaN, 2) и (1, NaN), стало (1, 2) — как у OBB.</summary>
    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void RayAabb_AlongFace_IsNotNaN(double y)
    {
        var hit = RayAabbIntersection.Intersect(new Ray(V(-1, y, 0.5), V(1, 0, 0)), new Aabb(V(0, 0, 0), V(1, 1, 1)));
        Assert.Equal((1.0, 2.0), hit);
        var obb = RayObbIntersection.Intersect(new Ray(V(-1, y, 0.5), V(1, 0, 0)), new Obb(V(0.5, 0.5, 0.5), V(0.5, 0.5, 0.5), Identity()));
        Assert.Equal(1.0, obb!.Value.tMin, 12);
        Assert.Equal(2.0, obb.Value.tMax, 12);
    }

    // --- Луч — это t ≥ 0 (5.12) ---

    /// <summary>Объект позади начала луча: было t = −1; (−6, −4); −5; (−5, −4); (−5, −4), стало null.</summary>
    [Fact]
    public void Ray_DoesNotHitObjectsBehindOrigin()
    {
        var backward = new Ray(V(0, 0, 0), V(-1, 0, 0));
        Assert.Null(RayTriangleIntersection.Intersect(new Ray(V(0, 0.2, 0.2), V(-1, 0, 0)), new Triangle(V(1, 0, 0), V(1, 1, 0), V(1, 0, 1))));
        Assert.Null(RaySphereIntersection.Intersect(backward, new Sphere(V(5, 0, 0), 1)));
        Assert.Null(RayPlaneIntersection.Intersect(backward, new Plane(V(1, 0, 0), -5)));
        Assert.Null(RayAabbIntersection.Intersect(backward, new Aabb(V(4, -1, -1), V(5, 1, 1))));
        Assert.Null(RayObbIntersection.Intersect(backward, new Obb(V(4.5, 0, 0), V(0.5, 1, 1), Identity())));
    }

    /// <summary>Начало внутри шара и коробки: вход 0, выход — на границе.</summary>
    [Fact]
    public void Ray_FromInside_EntersAtZero()
    {
        Assert.Equal((0.0, 1.0), RaySphereIntersection.Intersect(new Ray(V(0, 0, 0), V(1, 0, 0)), new Sphere(V(0, 0, 0), 1)));
        Assert.Equal((0.0, 0.5), RayAabbIntersection.Intersect(new Ray(V(0.5, 0.5, 0.5), V(1, 0, 0)), new Aabb(V(0, 0, 0), V(1, 1, 1))));
    }

    /// <summary>Касательный луч к далёкому шару: устойчивая формула корней.</summary>
    [Fact]
    public void RaySphere_FarSphere_IsAccurate()
    {
        var hit = RaySphereIntersection.Intersect(new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1e8, 0, 0), 1);
        Assert.Equal(1e8 - 1, hit!.Value.Enter, 1e-6);
        Assert.Equal(1e8 + 1, hit.Value.Exit, 1e-6);
    }

    // --- ConicSection (5.8) ---

    /// <summary>Парабола y = x²: было +∞ во всех точках, стало (x, x²).</summary>
    [Fact]
    public void Conic_Parabola_SamplesOnCurve()
    {
        var parabola = new ConicSection(1, 0, 0, 0, -1, 0);
        Assert.Equal(ConicType.Parabola, parabola.Classify());
        Vector[] points = parabola.Sample(5);
        Assert.Equal(5, points.Length);
        foreach (Vector p in points)
            Assert.Equal(p[0] * p[0], p[1], 1e-12);
    }

    /// <summary>Гипербола x² − y² = 1: прежде точка (0, 0) не на кривой и одна ветвь; теперь все точки на кривой, обе ветви.</summary>
    [Fact]
    public void Conic_Hyperbola_SamplesBothBranchesOnCurve()
    {
        var hyperbola = new ConicSection(1, 0, -1, 0, 0, -1);
        Assert.Equal(ConicType.Hyperbola, hyperbola.Classify());
        Vector[] points = hyperbola.Sample(9);
        Assert.All(points, p => Assert.Equal(0, (p[0] * p[0]) - (p[1] * p[1]) - 1, 1e-9));
        Assert.Contains(points, p => p[1] > 0);
        Assert.Contains(points, p => p[1] < 0);
    }

    /// <summary>Окружность r = 1e-7: было Degenerate, стало Circle; эллипс 2e4 × 1e4: было Degenerate, стало Ellipse.</summary>
    [Fact]
    public void Conic_ClassificationIsScaleFree()
    {
        Assert.Equal(ConicType.Circle, ConicSection.FromCircle(new Circle(V(0, 0), 1e-7)).Classify());
        Assert.Equal(ConicType.Ellipse, ConicSection.FromEllipse(new Ellipse(V(3, 4), 2e4, 1e4, 0.3)).Classify());
        Assert.Equal(ConicType.Degenerate, new ConicSection(1, 0, -1, 0, 0, 0).Classify());
    }

    // --- Quaternion.FromAxisAngle(Vector) с нулевой осью — NaN (5.7) ---

    /// <summary>Нулевая ось: было (0,939; NaN, NaN, NaN), стало единичный кватернион, как у перегрузки Vector3.</summary>
    [Fact]
    public void Quaternion_ZeroAxis_IsIdentity()
    {
        Quaternion q = Quaternion.FromAxisAngle(V(0, 0, 0), 0.7);
        Assert.Equal(Quaternion.Identity, q);
        Assert.Equal(Quaternion.FromAxisAngle(new Vector3(0, 0, 0), 0.7), q);
    }

    // --- PointSegment на вырожденном отрезке — NaN (5.9) ---

    /// <summary>Точка (1, 1), отрезок (0,0)–(0,0): было (NaN, NaN), стало (0, 0) и √2.</summary>
    [Fact]
    public void PointSegment_DegenerateSegment_IsItsPoint()
    {
        var segment = new Segment(V(0, 0), V(0, 0));
        Vector closest = PointSegment.ClosestPoint(V(1, 1), segment);
        Assert.Equal(2, closest.Count);
        Assert.Equal(0, closest[0]);
        Assert.Equal(0, closest[1]);
        Assert.Equal(Math.Sqrt(2), PointSegment.Distance(V(1, 1), segment), 15);
    }

    // --- VectorRotate по часовой против Affine2D (5.11) ---

    /// <summary>(1, 0) на +π/2: было (0, −1), стало (0, 1) — как Affine2D.Rotation.</summary>
    [Fact]
    public void VectorRotate_IsCounterClockwiseLikeAffine2D()
    {
        Vector rotated = AnalyticGeometryFunctions.VectorRotate(V(1, 0), Math.PI / 2, 0, 1);
        Vector affine = Affine2D.Rotation(Math.PI / 2).Apply(V(1, 0));
        Assert.Equal(0, rotated[0], 15);
        Assert.Equal(1, rotated[1], 15);
        Assert.Equal(affine[0], rotated[0], 15);
        Assert.Equal(affine[1], rotated[1], 15);
    }

    // --- Угол между векторами: acos терял 1e-9 ---

    /// <summary>Угол 1e-9: было 0 (acos), стало 1e-9 — и в ядре, и у Vector3.</summary>
    [Fact]
    public void Angle_OneNanoradian_IsNotLost()
    {
        double expected = Math.Atan(1e-9);
        Assert.Equal(expected, AnalyticGeometryFunctions.AngleRadians(V(1, 0, 0), V(1, 1e-9, 0)), 1e-24);
        Assert.Equal(expected, new Vector3(1, 0, 0).AngleRadians(new Vector3(1, 1e-9, 0)), 1e-24);
        Assert.Equal(Math.PI - expected, new Vector3(1, 0, 0).AngleRadians(new Vector3(-1, 1e-9, 0)), 1e-15);
        Assert.Equal(45, new Vector3(1, 0, 0).AngleDegrees(new Vector3(1, 1, 0)), 13);
        Assert.True(double.IsNaN(new Vector3(0, 0, 0).AngleRadians(new Vector3(1, 0, 0))));
    }

    // --- Углы Эйлера у тангажа 1,57 (5.10) ---

    /// <summary>yaw 3, pitch 1,57, roll 0,2: прежде матрица восстанавливалась с ошибкой 1,6e-4, теперь до 1e-14.</summary>
    [Fact]
    public void EulerAngles_NearGimbal_RoundTrips()
    {
        Matrix m = EulerAngles.ToMatrix(3, 1.57, 0.2);
        var (yaw, pitch, roll) = EulerAngles.FromMatrix(m);
        Matrix back = EulerAngles.ToMatrix(yaw, pitch, roll);
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                Assert.Equal(m[i, j], back[i, j], 1e-14);
    }

    // --- Ближайшая точка треугольника: одна реализация с вырожденным случаем ---

    /// <summary>Вырожденный треугольник (точки на прямой): прежние 3D-копии давали NaN, канон — ближайшая сторона.</summary>
    [Fact]
    public void ClosestPointOnTriangle_Degenerate_IsOnNearestSide()
    {
        Vector3 c = PointTriangle.ClosestPoint(new Vector3(1, 1, 0), new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(2, 0, 0));
        Assert.Equal(new Vector3(1, 0, 0), c);
        Vector c2 = PointTriangle.ClosestPoint(V(0.25, 0.25), new Triangle(V(0, 0), V(1, 0), V(0, 1)));
        Assert.Equal(2, c2.Count);
        Assert.Equal(0.25, c2[0], 15);
    }

    // --- Перенесённое в AI.Geometry (Д14) ---

    /// <summary>Кабш: известный поворот и перенос восстанавливаются; RMSD после наложения — 0.</summary>
    [Fact]
    public void Kabsch_RecoversRigidMotion()
    {
        var rotation = Quaternion.FromAxisAngle(new Vector3(1, 2, 3), 0.9);
        var shift = new Vector3(4, -5, 6);
        Vector3[] mobile = [new(0, 0, 0), new(1, 0, 0), new(0, 2, 0), new(0, 0, 3), new(1, 1, 1)];
        Vector3[] reference = mobile.Select(p => rotation.Rotate(p) + shift).ToArray();

        RigidTransform t = RigidAlignment.Kabsch(mobile, reference);
        Assert.Equal(0, RigidAlignment.Rmsd(mobile.Select(t.Apply).ToArray(), reference), 1e-12);
    }

    /// <summary>Двугранный угол: транс-цепочка — 180°, правый поворот — +90° (IUPAC).</summary>
    [Fact]
    public void Dihedral_FollowsIupacSign()
    {
        Assert.Equal(Math.PI, Math.Abs(Vector3.DihedralRadians(new(1, 1, 0), new(0, 0, 0), new(0, 0, 1), new(-1, -1, 1))), 12);
        Assert.Equal(Math.PI / 2, Vector3.DihedralRadians(new(1, 0, 0), new(0, 0, 0), new(0, 0, 1), new(0, 1, 1)), 12);
    }

    /// <summary>Сферические координаты: зенит от Z и широта — взаимно дополняют до π/2; обратимость.</summary>
    [Fact]
    public void SphericalCoordinates_ConventionsAgree()
    {
        Vector3 d = SphericalCoordinates.FromZenithAzimuth(0.3, -2.1);
        var (zenith, azimuth) = SphericalCoordinates.ZenithAzimuth(d);
        var (latitude, longitude) = SphericalCoordinates.LatitudeLongitude(d);
        Assert.Equal(0.3, zenith, 14);
        Assert.Equal(-2.1, azimuth, 14);
        Assert.Equal((Math.PI / 2) - 0.3, latitude, 14);
        Assert.Equal(azimuth, longitude);
        Assert.Equal(0, d.DistanceTo(SphericalCoordinates.FromLatitudeLongitude(latitude, longitude)), 15);
        var (theta, phi) = SphericalCoordinates.ZenithAzimuthBasis(d);
        Assert.Equal(0, theta.Dot(d), 15);
        Assert.Equal(0, phi.Dot(d), 15);
        Assert.Equal(0, theta.Dot(phi), 15);
    }

    /// <summary>Базис по вектору: единичные, взаимно перпендикулярные, правая тройка.</summary>
    [Fact]
    public void OrthonormalBasis_IsRightHanded()
    {
        foreach (Vector3 n in new[] { new Vector3(0, 0, 1), new Vector3(0, 0, -1), new Vector3(1, 2, -3).Normalized, new Vector3(1, 0, 0) })
        {
            var (e1, e2) = n.OrthonormalBasis();
            Assert.Equal(1, e1.Length, 14);
            Assert.Equal(1, e2.Length, 14);
            Assert.Equal(0, e1.Dot(e2), 14);
            Assert.Equal(0, e1.Dot(n), 14);
            Assert.Equal(1, e1.Cross(e2).Dot(n), 14);
        }
    }

    private static Matrix Identity()
    {
        var m = new Matrix(3, 3);
        for (int i = 0; i < 3; i++)
            m[i, i] = 1;
        return m;
    }
}
