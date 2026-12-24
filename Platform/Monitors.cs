using System;
using System.Collections.Generic;
using System.Linq;
using DesktopSpider.Core;

namespace DesktopSpider.Platform
{
    public sealed class MonitorInfo
    {
        public RectD Bounds;
        public RectD Work;
        public double Scale;
        public string Name;
        public bool Primary;
    }

    /// <summary>Cached physical-pixel layout of all monitors (per-monitor DPI aware).</summary>
    public static class Monitors
    {
        private static List<MonitorInfo> _all = new List<MonitorInfo>();
        public static IReadOnlyList<MonitorInfo> All => _all;
        public static event Action Changed;

        public static void Refresh()
        {
            var list = new List<MonitorInfo>();
            foreach (var m in Native.EnumerateMonitors())
            {
                list.Add(new MonitorInfo
                {
                    Bounds = new RectD(m.bounds.Left, m.bounds.Top, m.bounds.Right - m.bounds.Left, m.bounds.Bottom - m.bounds.Top),
                    Work = new RectD(m.work.Left, m.work.Top, m.work.Right - m.work.Left, m.work.Bottom - m.work.Top),
                    Scale = m.scale,
                    Name = m.name,
                    Primary = m.primary
                });
            }
            if (list.Count == 0)
                list.Add(new MonitorInfo { Bounds = new RectD(0, 0, 1920, 1080), Work = new RectD(0, 0, 1920, 1040), Scale = 1, Name = "default", Primary = true });
            _all = list;
            Changed?.Invoke();
        }

        public static MonitorInfo Primary => _all.FirstOrDefault(m => m.Primary) ?? _all[0];

        public static MonitorInfo At(V2 p)
        {
            MonitorInfo best = null; double bestD = double.MaxValue;
            foreach (var m in _all)
            {
                if (m.Bounds.Contains(p)) return m;
                double d = m.Bounds.DistanceTo(p);
                if (d < bestD) { bestD = d; best = m; }
            }
            return best ?? Primary;
        }

        public static MonitorInfo ByName(string name) => _all.FirstOrDefault(m => m.Name == name);

        public static double ScaleAt(V2 p) => At(p).Scale;

        public static bool InAnyWork(V2 p, double margin = 0)
        {
            foreach (var m in _all) if (m.Work.Inflate(-margin).Contains(p)) return true;
            return false;
        }

        /// <summary>Clamps a point into the nearest monitor working area.</summary>
        public static V2 ClampToWork(V2 p, double margin)
        {
            if (InAnyWork(p, margin)) return p;
            var m = At(p);
            var r = m.Work.Inflate(-margin * m.Scale);
            return r.Clamp(p);
        }

        public static V2 RandomPoint(MonitorInfo m, Random rng, double margin)
        {
            var r = m.Work.Inflate(-margin * m.Scale);
            return new V2(rng.Range(r.X, r.Right), rng.Range(r.Y, r.Bottom));
        }
    }
}
