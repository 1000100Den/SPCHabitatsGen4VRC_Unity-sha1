using System.Collections.Generic;

namespace Colony
{
    // INS-20261210-GM §5. The named points are in Unity world metres.
    public static class Golden
    {
        public static readonly double[] Min = { -0.5, -0.1, -3.6 };
        public static readonly double[] Max = { 2.1, 3.1, 4.1 };
        public static readonly IReadOnlyDictionary<string, double[]> Points =
            new Dictionary<string, double[]> {
                ["COLONY_ROOT"] = new double[] { 0, 0, 0 },
                ["MOD_golden-cube"] = new double[] { 0, 0.5, 0 },
                ["MOD_golden-fin"] = new double[] { 0, 0.5, 1 },
                ["MARK_X"] = new double[] { 2, 0, 0 },
                ["MARK_Y"] = new double[] { 0, 3, 0 },
                ["MARK_Z"] = new double[] { 0, 0, 4 },
                ["MARK_P"] = new double[] { 1.5, 2.5, -3.5 },
                ["MARK_FIN"] = new double[] { 0, 0.5, 1.5 }
            };

        public static void Compare(Report report, string name, double[] expected, double[] actual)
        {
            for (int i = 0; i < 3; i++)
                report.Bounds(name + "." + "xyz"[i], expected[i], actual[i]);
        }
    }
}
