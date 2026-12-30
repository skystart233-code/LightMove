#if LIGHTMOVE_RUST
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace grapher.CurveEditing
{
    public static class RustCore
    {
        private const string Library = "lightmove_core.dll";
        private const int PresetPointCount = 6;
        private const int MaxExportPoints = 128;

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int lm_calibrate([In] double[] slow, int ns, [In] double[] fast, int nf, int strength, [Out] double[] result);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int lm_preset(int strength, [Out] double[] result);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int lm_is_neutral([In] double[] xy, int count);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int lm_distance(double counts, double gain, int dpi, [Out] double[] result);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int lm_trial_remaining(long start, long now);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int lm_match_app([MarshalAs(UnmanagedType.LPWStr)] string name, int len, [MarshalAs(UnmanagedType.LPWStr)] string rules, int rulesLen);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int lm_export([In] double[] xy, int count, [Out] double[] output, int capacity);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern double lm_evaluate([In] double[] xy, int count, double speed);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern double lm_sample([In] double[] xy, int count, double speed);

        /// <summary>Estimated input speed and resulting count magnitude from the existing Raw Input receiver.</summary>
        public static event Action<double, double> Motion;
        internal static bool HasMotionSubscribers => Motion != null;
        internal static void ReportMotion(double speed, double counts)
        {
            if (speed > 0 && !double.IsNaN(speed) && !double.IsInfinity(speed) && counts > 0)
                Motion?.Invoke(speed, counts);
        }

        internal static double[] Coordinates(CurveModel model)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            var xy = new double[model.Points.Count * 2];
            for (int i = 0; i < model.Points.Count; i++)
            {
                xy[2 * i] = model.Points[i].X;
                xy[2 * i + 1] = model.Points[i].Y;
            }
            return xy;
        }

        private static List<CurvePoint> ReadPoints(double[] xy, int count)
        {
            var points = new List<CurvePoint>(count);
            for (int i = 0; i < count; i++)
                points.Add(new CurvePoint(xy[2 * i], xy[2 * i + 1]));
            return points;
        }

        public static CurveModel Preset(int strength)
        {
            var result = new double[PresetPointCount * 2];
            if (lm_preset(strength, result) != 0) throw new ArgumentException("手感预设无效。", nameof(strength));
            return new CurveModel(ReadPoints(result, PresetPointCount));
        }

        public static CurveModel Calibrate(double[] slow, double[] fast, int strength)
        {
            if (slow == null || fast == null) throw new ArgumentException("请完成慢移与快速横扫采样。");
            var result = new double[PresetPointCount * 2];
            switch (lm_calibrate(slow, slow.Length, fast, fast.Length, strength, result))
            {
                case 0: return new CurveModel(ReadPoints(result, PresetPointCount));
                case 1: throw new ArgumentException("有效移动太少，请持续移动并重新采样。");
                case 2: throw new ArgumentException("两次移动的速度太接近，请更慢地微调，再快速横扫。");
                default: throw new ArgumentException("校准参数无效，请重新开始。");
            }
        }

        public static bool IsNeutral(CurveModel model) => lm_is_neutral(Coordinates(model), model.Points.Count) == 1;

        [ThreadStatic] private static double[] distanceBuffer;

        public static bool Distance(double counts, double gain, int dpi, out double moved, out double saved)
        {
            if (distanceBuffer == null) distanceBuffer = new double[2];
            bool success = lm_distance(counts, gain, dpi, distanceBuffer) == 0;
            moved = success ? distanceBuffer[0] : 0;
            saved = success ? distanceBuffer[1] : 0;
            return success;
        }

        public static int Remaining(long start, long now) => lm_trial_remaining(start, now);

        public static int MatchApp(string name, string rules) =>
            string.IsNullOrEmpty(name) || string.IsNullOrEmpty(rules) ? -1 : lm_match_app(name, name.Length, rules, rules.Length);

        internal static double Evaluate(CurveModel model, double speed) =>
            lm_evaluate(Coordinates(model), model.Points.Count, speed);

        internal static double Sample(CurveModel model, double speed) =>
            lm_sample(Coordinates(model), model.Points.Count, speed);

        internal static List<CurvePoint> Export(CurveModel model)
        {
            var xy = new double[MaxExportPoints * 2];
            int count = lm_export(Coordinates(model), model.Points.Count, xy, MaxExportPoints);
            if (count < 0) throw new ArgumentException("控制点坐标无效或过于接近。");
            return ReadPoints(xy, count);
        }
    }
}
#endif
