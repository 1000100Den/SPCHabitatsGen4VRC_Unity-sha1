using Colony;
using System.Numerics;

public class SectorWidthTests
{
    [Fact]
    public void DefaultKeepsOriginalFloatCoefficients()
    {
        Assert.Equal(30f, SectorMath.Step);
        Assert.Equal(15f, SectorMath.HalfAngle);
        Assert.Equal(12, SectorMath.SectorCount());
        SectorMath.Rotate(1, 0, 0, 1, out float x, out float y);
        Assert.Equal((0.8660254037844386f, -0.5f), (x, y));
        SectorMath.RotateOrientation(0, 0, 0, 1, 1, out _, out _, out float z, out float w);
        Assert.Equal((-0.2588190451025207f, 0.9659258262890683f), (z, w));
    }

    [Theory]
    [InlineData(20, 18)]
    [InlineData(36, 10)]
    [InlineData(45, 8)]
    [InlineData(60, 6)]
    public void BoundariesAndShortestDistances(float width, int count)
    {
        Assert.Equal(count, SectorMath.SectorCount(width));
        int min = -count / 2, max = count / 2 - 1;
        Assert.Equal(min, SectorMath.Advance(max, 1, width));
        Assert.Equal(max, SectorMath.Advance(min, -1, width));
        foreach (int sign in new[] { -1, 1 })
        {
            Assert.Equal(0, SectorMath.Crossing(sign * width / 2, 0, 0, width));
            Assert.Equal(sign, SectorMath.Crossing(sign * (width / 2 + .01f), 0, 0, width));
        }
        for (int local = min; local <= max; local++)
        for (int remote = min; remote <= max; remote++)
        {
            int delta = SectorMath.SectorDelta(local, remote, width);
            Assert.InRange(delta, min, max);
            Assert.Equal(0, (local + delta - remote) % count);
        }
    }

    [Theory]
    [InlineData(20, 18)]
    [InlineData(45, 8)]
    public void PoseIdentityAndOriginRoundTrip(float width, int count)
    {
        const float radius = 360;
        var point = new Vector3(12, -15, 7);
        var offset = new Complex(point.X, point.Y - radius);
        var q = new Quaternion(.5f, -.5f, .5f, .5f);
        for (int sector = -count / 2; sector < count / 2; sector++)
        {
            SectorMath.ToOrigin(point.X, point.Y, point.Z, radius, sector,
                out var ox, out var oy, out var oz, width);
            SectorMath.RemoteOrientation(q.X, q.Y, q.Z, q.W, sector,
                out var a, out var b, out var c, out var d, width);
            var origin = new Vector3(ox, oy, oz);
            var rotation = new Quaternion(a, b, c, d);
            if (sector == 0)
            {
                Assert.Equal(point, origin);
                Assert.Equal(q, rotation);
            }
            var spin = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, sector * width * MathF.PI / 180);
            // Avoid single-precision quaternion rounding at large radii.
            var rotated = offset * Complex.FromPolarCoordinates(1, sector * width * Math.PI / 180);
            var expected = new Vector3((float)rotated.Real, (float)(radius + rotated.Imaginary), point.Z);
            Assert.True(Vector3.Distance(expected, origin) < .0001f, $"{sector}: {expected} vs {origin}, distance {Vector3.Distance(expected, origin)}");
            Assert.True((spin * q - rotation).Length() < .000001f);
            SectorMath.FromOrigin(ox, oy, oz, radius, sector, out var x, out var y, out var z, width);
            Assert.True(Vector3.Distance(point, new Vector3(x, y, z)) < .0001f);
            SectorMath.RemoteOrientation(a, b, c, d, -sector, out var i, out var j, out var k, out var l, width);
            Assert.True((q - new Quaternion(i, j, k, l)).Length() < .000001f);
            if (Math.Abs(sector) != 1) continue;
            SectorMath.Rotate(point.X, point.Y, radius, -sector, out var tx, out var ty, width);
            Assert.True(Vector3.Distance(origin, new Vector3(tx, ty, point.Z)) < .0001f);
            SectorMath.RotateOrientation(q.X, q.Y, q.Z, q.W, -sector,
                out var u, out var v, out var s, out var t, width);
            Assert.True((rotation - new Quaternion(u, v, s, t)).Length() < .000001f);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-30)]
    [InlineData(17)]
    [InlineData(40)]
    [InlineData(360)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidWidthIsRejected(float width)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SectorMath.SectorCount(width));
        Assert.Throws<ArgumentOutOfRangeException>(() => SectorMath.Crossing(0, 0, 0, width));
    }
}
