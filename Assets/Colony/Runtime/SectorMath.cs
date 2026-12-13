namespace Colony
{
    // Scalar operations shared by UdonSharp and the .NET tests.
    public static class SectorMath
    {
        public const int HalfAngle = 15;
        public const int Step = 2 * HalfAngle;
        public const float CooldownSeconds = 0.2f;

        public static float Radius(float minY, float maxX) => maxX + minY;

        public static float Angle(float x, float y, float radius)
        {
            return (float)(System.Math.Atan2(x, radius - y) * (180.0 / System.Math.PI));
        }

        public static int Crossing(float angle, float now, float readyAt)
        {
            if (now < readyAt) return 0;
            if (angle > HalfAngle) return 1;
            if (angle < -HalfAngle) return -1;
            return 0;
        }

        public static int Advance(int sector, int direction)
        {
            int next = sector + direction;
            if (next > 5) return -6;
            if (next < -6) return 5;
            return next;
        }

        // Rz(-direction * 30°). Z is unchanged. Use centerY = 0 for vectors.
        public static void Rotate(float x, float y, float centerY, int direction,
            out float rx, out float ry)
        {
            const float cos = 0.8660254037844386f;
            float sin = -direction * 0.5f;
            rx = cos * x - sin * (y - centerY);
            ry = centerY + sin * x + cos * (y - centerY);
        }

        // Left-multiply the player quaternion by the world-space Z rotation.
        public static void RotateOrientation(float x, float y, float z, float w, int direction,
            out float qx, out float qy, out float qz, out float qw)
        {
            const float cos = 0.9659258262890683f;
            float sin = -direction * 0.2588190451025207f;
            qx = cos * x - sin * y;
            qy = sin * x + cos * y;
            qz = cos * z + sin * w;
            qw = cos * w - sin * z;
        }

        // Signed shortest distance from local to remote. Half a turn maps to -6.
        public static int SectorDelta(int localSector, int remoteSector)
        {
            const int count = 360 / Step;
            int delta = (remoteSector - localSector) % count;
            if (delta >= count / 2) return delta - count;
            if (delta < -count / 2) return delta + count;
            return delta;
        }

        // Rz(delta * Step) about (0, radius, 0).
        public static void RemotePosition(float x, float y, float z, float radius, int delta,
            out float rx, out float ry, out float rz)
        {
            rz = z;
            if (delta == 0)
            {
                rx = x;
                ry = y;
                return;
            }

            double angle = delta * (Step * System.Math.PI / 180.0);
            double cos = System.Math.Cos(angle);
            double sin = System.Math.Sin(angle);
            double offsetY = (double)y - radius;
            rx = (float)(cos * x - sin * offsetY);
            ry = (float)(radius + sin * x + cos * offsetY);
        }

        // World-space rotation: Rz(delta * Step) * remote orientation.
        public static void RemoteOrientation(float x, float y, float z, float w, int delta,
            out float qx, out float qy, out float qz, out float qw)
        {
            double halfAngle = delta * (HalfAngle * System.Math.PI / 180.0);
            double cos = System.Math.Cos(halfAngle);
            double sin = System.Math.Sin(halfAngle);
            qx = (float)(cos * x - sin * y);
            qy = (float)(sin * x + cos * y);
            qz = (float)(cos * z + sin * w);
            qw = (float)(cos * w - sin * z);
        }

        // Undo accumulated teleport rotations to express the point in sector zero.
        public static void ToOrigin(float x, float y, float z, float radius, int sector,
            out float ox, out float oy, out float oz)
        {
            RemotePosition(x, y, z, radius, sector, out ox, out oy, out oz);
        }

        public static void FromOrigin(float ox, float oy, float oz, float radius, int sector,
            out float x, out float y, out float z)
        {
            RemotePosition(ox, oy, oz, radius, -sector, out x, out y, out z);
        }
    }
}
