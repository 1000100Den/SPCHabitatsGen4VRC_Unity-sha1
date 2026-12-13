using System.Collections.Generic;

namespace Colony
{
    // Blender golden() output (boundary spec v0.2). Points are in Unity world metres.
    public static class Golden
    {
        public static readonly double[] Min = { -0.5, -0.05, -0.5 };
        public static readonly double[] Max = { 2.05, 3.05, 4.05 };
        public static readonly IReadOnlyDictionary<string, double[]> Points =
            new Dictionary<string, double[]> {
                ["COLONY_ROOT"] = new double[] { 0, 0, 0 },
                ["MOD_CUBE"] = new double[] { 0, 0.5, 0 },
                ["MOD_FIN"] = new double[] { 0, 0.5, 0.75 },
                ["MARK_X"] = new double[] { 2, 0, 0 },
                ["MARK_Y"] = new double[] { 0, 3, 0 },
                ["MARK_Z"] = new double[] { 0, 0, 4 },
                ["MARK_CUBE"] = new double[] { 0, 0.5, 0 },
                ["MARK_FIN"] = new double[] { 0, 0.5, 0.75 }
            };

        public static void Compare(Report report, string name, double[] expected, double[] actual)
        {
            for (int i = 0; i < 3; i++)
                report.Bounds(name + "." + "xyz"[i], expected[i], actual[i]);
        }
    }
}
