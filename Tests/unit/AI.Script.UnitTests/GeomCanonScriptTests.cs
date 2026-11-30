using AI.Script.Hosting;
using AI.Script.Runtime;
using Xunit;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.Script.UnitTests;

/// <summary>geom.intersect, geom.angle, geom.ray_box — привязки к канону геометрии (волна 6, Д13).</summary>
public class GeomCanonScriptTests
{
    [Fact]
    public void Geom_CanonFunctions_KeepPrecisionAndRaySemantics()
    {
        RunResult result = Script.RunOk("""
            emit far = geom.intersect(<1000000, 1000000>, <1000002, 1000002>, <1000000, 1000002>, <1000002, 1000000>)
            emit tiny = geom.intersect(<0, 0>, <0.000001, 0.000001>, <0, 0.000001>, <0.000001, 0>)
            emit parallel = geom.intersect(<0, 0>, <1, 0>, <0, 1>, <1, 1>)
            emit angle = geom.angle(<1, 0, 0>, <1, 0.000000001, 0>)
            emit back = geom.ray_box(<0, 0, 0>, <-1, 0, 0>, <4, -1, -1>, <5, 1, 1>)
            emit face = geom.ray_box(<-1, 0, 0.5>, <1, 0, 0>, <0, 0, 0>, <1, 1, 1>)
            emit center = geom.centroid(mat.of([<0, 0>, <2, 4>]))
            """);

        Assert.Equal(new[] { 1000001.0, 1000001.0 }, ((Vector)result.Emitted["far"]!).ToArray());
        Assert.Equal(new[] { 5e-7, 5e-7 }, ((Vector)result.Emitted["tiny"]!).ToArray());
        Assert.Null(result.Emitted["parallel"]);
        Assert.Equal(1e-9, (double)result.Emitted["angle"]!, 1e-22);
        Assert.Null(result.Emitted["back"]);
        Assert.Equal(new[] { 1.0, 2.0 }, ((Vector)result.Emitted["face"]!).ToArray());
        Assert.Equal(new[] { 1.0, 2.0 }, ((Vector)result.Emitted["center"]!).ToArray());
    }
}
