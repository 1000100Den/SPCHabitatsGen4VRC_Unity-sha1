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

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(90)]
    public void FirstPoseSnapsThenPositionAndAngleConverge(int fps)
    {
        Assert.Equal(1f, SectorMath.RemoteBlend(0, false));
        Assert.Equal(0f, SectorMath.RemoteBlend(0, true));
        float blend = SectorMath.RemoteBlend(1f / fps, true);
        var target = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        var q = Quaternion.Identity;
        var p = Vector3.Zero;
        float distance = 1, angle = MathF.PI / 2;
        for (int i = 1; i <= fps / 5; i++)
        {
            p = Vector3.Lerp(p, Vector3.UnitX, blend);
            q = Quaternion.Slerp(q, target, blend);
            float remaining = Vector3.Distance(p, Vector3.UnitX);
            Quaternion error = Quaternion.Inverse(q) * target;
            float radians = 2 * MathF.Atan2(MathF.Abs(error.Y), error.W);
            Assert.True(remaining < distance && radians < angle);
            distance = remaining;
            angle = radians;
            if (i == fps / 10)
            {
                Assert.InRange(distance, .049f, .051f);
                Assert.InRange(angle * 180 / MathF.PI, 4.4f, 4.6f);
            }
        }
        Assert.True(distance < .003f);
        Assert.True(angle * 180 / MathF.PI < .25f);
    }

    private static Quaternion Turn(Quaternion q, int sectors)
    {
        SectorMath.RemoteOrientation(q.X, q.Y, q.Z, q.W, sectors,
            out var x, out var y, out var z, out var w);
        return new Quaternion(x, y, z, w);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, -1)]
    [InlineData(5, 1)]
    [InlineData(-6, -1)]
    public void CrossingDuringSmoothingMatchesUninterruptedMotion(int sector, int direction)
    {
        int next = SectorMath.Advance(sector, direction);
        float blend = SectorMath.RemoteBlend(1f / 60, true);
        // Compare the same target encoded before and after the owner's teleport.
        float x = direction * 100;
        SectorMath.Rotate(x, 10, Radius, direction, out var tx, out var ty);
        SectorMath.ToOrigin(x, 10, 7, Radius, sector, out var ox, out var oy, out var oz);
        SectorMath.ToOrigin(tx, ty, 7, Radius, next, out var nx, out var ny, out var nz);
        var start = new Vector3(ox, oy, oz - 1);
        var p = Vector3.Lerp(start, new Vector3(nx, ny, nz), blend);
        var facing = Quaternion.CreateFromYawPitchRoll(1, .4f, -.2f);
        var q = Quaternion.Slerp(Turn(Quaternion.Identity, sector),
            Turn(Turn(facing, -direction), next), blend);

        // A crossing observer must see the full frame change on this very step.
        foreach (int observer in new[] { sector, next })
        {
            SectorMath.FromOrigin(p.X, p.Y, p.Z, Radius, observer, out var a, out var b, out var c);
            var expected = observer == sector ? new Vector3(x, 10, 6 + blend)
                                             : new Vector3(tx, ty, 6 + blend);
            Assert.True(Vector3.Distance(expected, new Vector3(a, b, c)) < .0001f);
            var expectedRotation = Turn(Quaternion.Slerp(Quaternion.Identity, facing, blend),
                observer == sector ? 0 : -direction);
            var actual = Turn(q, -observer);
            Assert.True(MathF.Min((actual - expectedRotation).Length(),
                (actual + expectedRotation).Length()) < .00001f);
        }
    }
}
