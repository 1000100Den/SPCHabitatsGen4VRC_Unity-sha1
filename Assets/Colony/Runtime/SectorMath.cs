namespace Colony
{
    // Scalar operations shared by UdonSharp and the .NET tests.
    public static class SectorMath
    {
        // Defaults for legacy sidecars and scenes.
        public const float Step = 30f;
        public const float HalfAngle = Step / 2f;
        public const float CooldownSeconds = 0.2f;

        // Exponential response: close ~95% of a step in 100 ms at any frame rate.
        public const float RemoteFollowRate = 30f; // per second

        public static float RemoteBlend(float deltaSeconds, bool initialized)
        {
            if (!initialized) return 1f;
            return (float)(1.0 - System.Math.Exp(-RemoteFollowRate * deltaSeconds));
        }

        // Check the JSON number before narrowing it to the Udon field.
        public static bool IsValidWidth(double width) =>
            width > 0 && 360.0 % width == 0 && 360.0 / width <= int.MaxValue &&
            (int)(360.0 / width) % 2 == 0;

        public static void ValidateWidth(float width)
        {
            // Udon cannot throw. The scene builder validates the width before use.
#if !COMPILER_UDONSHARP
            if (!IsValidWidth(width))
                throw new System.ArgumentOutOfRangeException(nameof(width), width,
                    "Sector width must divide a full turn into an even number of sectors.");
#endif
        }

        public static int SectorCount(float width = Step)
        {
            ValidateWidth(width);
            return (int)(360.0 / width);
        }

        public static float Radius(float minY, float maxX) => maxX + minY;

        public static float Angle(float x, float y, float radius)
        {
            return (float)(System.Math.Atan2(x, radius - y) * (180.0 / System.Math.PI));
        }

        public static int Crossing(float angle, float now, float readyAt, float width = Step)
        {
            ValidateWidth(width);
            float halfAngle = width / 2f;
            if (now < readyAt) return 0;
            if (angle > halfAngle) return 1;
            if (angle < -halfAngle) return -1;
            return 0;
        }

        public static int Advance(int sector, int direction, float width = Step)
        {
            int half = SectorCount(width) / 2;
            int next = sector + direction;
            if (next >= half) return -half;
            if (next < -half) return half - 1;
            return next;
        }

        // Rz(-direction * width). Z is unchanged. Use centerY = 0 for vectors.
        public static void Rotate(float x, float y, float centerY, int direction,
            out float rx, out float ry, float width = Step)
        {
            ValidateWidth(width);
            double angle = width * System.Math.PI / 180.0;
            float cos = (float)System.Math.Cos(angle);
            float sin = -direction * (float)System.Math.Sin(angle);
            rx = cos * x - sin * (y - centerY);
            ry = centerY + sin * x + cos * (y - centerY);
        }

        // Left-multiply the player quaternion by the world-space Z rotation.
        public static void RotateOrientation(float x, float y, float z, float w, int direction,
            out float qx, out float qy, out float qz, out float qw, float width = Step)
        {
            ValidateWidth(width);
            double angle = width / 2.0 * System.Math.PI / 180.0;
            float cos = (float)System.Math.Cos(angle);
            float sin = -direction * (float)System.Math.Sin(angle);
            qx = cos * x - sin * y;
            qy = sin * x + cos * y;
            qz = cos * z + sin * w;
            qw = cos * w - sin * z;
        }

        // Signed shortest distance from local to remote. Half a turn maps to the negative limit.
        public static int SectorDelta(int localSector, int remoteSector, float width = Step)
        {
            int count = SectorCount(width);
            int delta = (remoteSector - localSector) % count;
            if (delta >= count / 2) return delta - count;
            if (delta < -count / 2) return delta + count;
            return delta;
        }

        // Rz(delta * width) about (0, radius, 0).
        public static void RemotePosition(float x, float y, float z, float radius, int delta,
            out float rx, out float ry, out float rz, float width = Step)
        {
            ValidateWidth(width);
            rz = z;
            if (delta == 0)
            {
                rx = x;
                ry = y;
                return;
            }

            double angle = delta * (width * System.Math.PI / 180.0);
            double cos = System.Math.Cos(angle);
            double sin = System.Math.Sin(angle);
            double offsetY = (double)y - radius;
            rx = (float)(cos * x - sin * offsetY);
            ry = (float)(radius + sin * x + cos * offsetY);
        }

        // World-space rotation: Rz(delta * width) * remote orientation.
        public static void RemoteOrientation(float x, float y, float z, float w, int delta,
            out float qx, out float qy, out float qz, out float qw, float width = Step)
        {
            ValidateWidth(width);
            double halfAngle = delta * (width / 2.0 * System.Math.PI / 180.0);
            double cos = System.Math.Cos(halfAngle);
            double sin = System.Math.Sin(halfAngle);
            qx = (float)(cos * x - sin * y);
            qy = (float)(sin * x + cos * y);
            qz = (float)(cos * z + sin * w);
            qw = (float)(cos * w - sin * z);
        }

        // Undo accumulated teleport rotations to express the point in sector zero.
        public static void ToOrigin(float x, float y, float z, float radius, int sector,
            out float ox, out float oy, out float oz, float width = Step)
        {
            RemotePosition(x, y, z, radius, sector, out ox, out oy, out oz, width);
        }

        public static void FromOrigin(float ox, float oy, float oz, float radius, int sector,
            out float x, out float y, out float z, float width = Step)
        {
            RemotePosition(ox, oy, oz, radius, -sector, out x, out y, out z, width);
        }
    }
}
