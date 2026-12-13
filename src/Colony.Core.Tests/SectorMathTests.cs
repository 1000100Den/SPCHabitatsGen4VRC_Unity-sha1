using Colony;
using System.Numerics;

public class SectorMathTests
{
    [Theory]
    [InlineData(-15.01f, -1)]
    [InlineData(-15f, 0)]
    [InlineData(0f, 0)]
    [InlineData(15f, 0)]
    [InlineData(15.01f, 1)]
    public void StrictBoundary(float angle, int expected)
    {
        Assert.Equal(expected, SectorMath.Crossing(angle, 0, 0));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void CrossingPreservesDeckFrame(int direction)
    {
        float radius = SectorMath.Radius(-40, 400);
        Assert.Equal(360f, radius);
        var center = new Vector3(0, radius, 0);
        Quaternion Spin(int degrees) =>
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, direction * degrees * MathF.PI / 180);
        var offset = new Vector3(0, -375, 7);
        var p = center + Vector3.Transform(offset, Spin(16));
        float angle = SectorMath.Angle(p.X, p.Y, radius);
        Assert.Equal(direction * 16f, angle, 4);
        Assert.Equal(direction, SectorMath.Crossing(angle, 1, 0));
        SectorMath.Rotate(p.X, p.Y, radius, direction, out float x, out float y);
        var expected = center + Vector3.Transform(offset, Spin(-14));
        Assert.True(Vector3.Distance(expected, new Vector3(x, y, p.Z)) < 0.0001f);

        var motion = new Vector3(direction * 4, 1, -2);
        var v = Vector3.Transform(motion, Spin(16));
        SectorMath.Rotate(v.X, v.Y, 0, direction, out float vx, out float vy);
        Assert.True(Vector3.Distance(Vector3.Transform(motion, Spin(-14)),
            new Vector3(vx, vy, v.Z)) < 0.00001f);

        var facing = Quaternion.CreateFromYawPitchRoll(1, 0.4f, -0.2f);
        var q = Spin(16) * facing;
        SectorMath.RotateOrientation(q.X, q.Y, q.Z, q.W, direction,
            out float qx, out float qy, out float qz, out float qw);
        var delta = Spin(-14) * facing - new Quaternion(qx, qy, qz, qw);
        Assert.True(delta.Length() < 0.00001f);
    }

    [Theory]
    [InlineData(1, 5, -6)]
    [InlineData(-1, -6, 5)]
    public void WrapsAfterTwelveSteps(int direction, int limit, int wrapped)
    {
        Assert.Equal(wrapped, SectorMath.Advance(limit, direction));
        var visited = new HashSet<int>();
        int sector = 0;
        for (int i = 0; i < 12; i++)
        {
            Assert.InRange(sector, -6, 5);
            Assert.True(visited.Add(sector));
            sector = SectorMath.Advance(sector, direction);
        }
        Assert.Equal(0, sector);
    }

    [Fact]
    public void CooldownBlocksStalePositionAndImmediateReverse()
    {
        float ready = 1 + SectorMath.CooldownSeconds;
        Assert.Equal(0, SectorMath.Crossing(15.1f, 1, ready));
        Assert.Equal(0, SectorMath.Crossing(-15.1f, 1.01f, ready));
        Assert.Equal(-1, SectorMath.Crossing(-15.1f, ready, ready));
    }
}
