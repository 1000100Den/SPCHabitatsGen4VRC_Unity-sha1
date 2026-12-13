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
    }
}
