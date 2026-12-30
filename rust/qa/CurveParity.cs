using System;
using System.Linq;
using grapher.CurveEditing;
using Reference = LightMoveReference;

internal static class CurveParity
{
    private static int comparisons;

    private static void Equal(double actual, double expected, string label)
    {
        comparisons++;
        if (double.IsNaN(actual) || Math.Abs(actual - expected) > 3e-12)
            throw new Exception($"{label}: {actual:R} differs from {expected:R}");
    }

    private static int Main()
    {
        var random = new Random(875691);
        for (int run = 0; run < 100; run++)
        {
            int count = 2 + run % 11;
            double speed = 0;
            var points = new CurvePoint[count];
            for (int i = 0; i < count; i++)
            {
                points[i] = new CurvePoint(speed, .1 + random.NextDouble() * 15.9);
                speed += .25 + random.NextDouble() * 25;
            }
            var rust = new CurveModel(points);
            var legacy = new Reference.CurveModel(points.Select(p => new Reference.CurvePoint(p.X, p.Y)));
            var rustTable = rust.Export();
            var legacyTable = legacy.Export();
            Equal(rustTable.Count, legacyTable.Count, "LUT length");
            for (int i = 0; i < legacyTable.Count; i++)
            {
                Equal(rustTable[i].X, legacyTable[i].X, "LUT speed");
                Equal(rustTable[i].Y, legacyTable[i].Y, "LUT gain");
            }
            foreach (var x in new[] { -5.0, 0.0, .001, points[count - 1].X, speed + 1000 })
            {
                Equal(rust.Evaluate(x), legacy.Evaluate(x), "Cubic endpoint");
                Equal(rust.ExportedValue(x), legacy.ExportedValue(x), "LUT endpoint");
            }
            for (int i = 0; i < 32; i++)
            {
                var x = random.NextDouble() * speed;
                Equal(rust.Evaluate(x), legacy.Evaluate(x), "Cubic interior");
                Equal(rust.ExportedValue(x), legacy.ExportedValue(x), "LUT interior");
            }
        }
        Console.WriteLine($"PASS: {comparisons} Rust/legacy curve parity checks.");
        return 0;
    }
}
