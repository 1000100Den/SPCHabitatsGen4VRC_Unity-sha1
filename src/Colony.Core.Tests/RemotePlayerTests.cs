using Colony;
using System.Numerics;

public class RemotePlayerTests
{
    private const float Radius = 360;

    [Fact]
    public void DeltaIsShortestForEverySectorPair()
    {
        for (int local = -6; local <= 5; local++)
        for (int remote = -6; remote <= 5; remote++)
        {
            int delta = SectorMath.SectorDelta(local, remote);
            Assert.InRange(delta, -6, 5);
            Assert.Equal(0, (local + delta - remote) % 12);
        }
    }

    [Fact]
    public void SameSectorPreservesPoseExactly()
    {
        SectorMath.RemotePosition(12, 0.001f, 7, Radius, 0, out var x, out var y, out var z);
        Assert.Equal((12f, 0.001f, 7f), (x, y, z));
        SectorMath.RemoteOrientation(.5f, -.5f, .5f, .5f, 0,
            out var qx, out var qy, out var qz, out var qw);
        Assert.Equal((.5f, -.5f, .5f, .5f), (qx, qy, qz, qw));
    }

    [Theory]
    [InlineData(1, 30)]
    [InlineData(-1, -30)]
    [InlineData(6, 180)]
    [InlineData(-6, -180)]
    public void RemotePoseRotatesInWorldSpace(int delta, int degrees)
    {
        var spin = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, degrees * MathF.PI / 180);
        var center = new Vector3(0, Radius, 0);
        var point = new Vector3(12, -15, 7);
        var expected = center + Vector3.Transform(point - center, spin);
        SectorMath.RemotePosition(point.X, point.Y, point.Z, Radius, delta,
            out var x, out var y, out var z);
        Assert.True(Vector3.Distance(expected, new Vector3(x, y, z)) < 0.0001f);
        Assert.Equal(point.Z, z);

        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        SectorMath.RemoteOrientation(q.X, q.Y, q.Z, q.W, delta,
            out var qx, out var qy, out var qz, out var qw);
        var actual = new Quaternion(qx, qy, qz, qw);
        Assert.True((spin * q - actual).Length() < 0.000001f);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void OriginRoundTripsAndStaysContinuousAcrossTeleports(int direction)
    {
        var point = new Vector3(direction * 100, 10, 7);
        SectorMath.Rotate(point.X, point.Y, Radius, direction, out var tx, out var ty);
        for (int sector = -6; sector <= 5; sector++)
        {
            SectorMath.ToOrigin(point.X, point.Y, point.Z, Radius, sector,
                out var ox, out var oy, out var oz);
            SectorMath.FromOrigin(ox, oy, oz, Radius, sector, out var x, out var y, out var z);
            Assert.True(Vector3.Distance(point, new Vector3(x, y, z)) < 0.0001f);
            Assert.Equal(point.Z, oz);

            int next = SectorMath.Advance(sector, direction);
            SectorMath.ToOrigin(tx, ty, point.Z, Radius, next, out var nx, out var ny, out var nz);
            Assert.True(Vector3.Distance(new Vector3(ox, oy, oz), new Vector3(nx, ny, nz)) < 0.0001f);
        }
    }
}
