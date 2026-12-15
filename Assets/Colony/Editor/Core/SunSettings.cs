namespace Colony
{
    public enum SunAngle { Current, Axial, Overhead }

    public static class SunSettings
    {
        public const SunAngle DefaultAngle = SunAngle.Current;
        public const bool OverrideDistance = false;
        public const float Bias = .05f, NormalBias = .4f, NearPlane = .2f, Strength = 1f;
        public const float Low = 100f, Medium = 150f, High = 200f, Mobile = 50f;

        public static (float x, float y, float z) Euler(SunAngle angle) => angle switch
        {
            SunAngle.Current => (50f, -30f, 0f),
            SunAngle.Axial => (50f, 0f, 0f),
            SunAngle.Overhead => (75f, -30f, 0f),
            _ => throw new System.ArgumentOutOfRangeException(nameof(angle))
        };
    }
}
