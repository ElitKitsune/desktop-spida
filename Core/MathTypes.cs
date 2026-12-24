using System;

namespace DesktopSpider.Core
{
    /// <summary>Lightweight 2D vector in physical screen pixels.</summary>
    public struct V2
    {
        public double X, Y;
        public V2(double x, double y) { X = x; Y = y; }
        public static readonly V2 Zero = new V2(0, 0);
        public double Length => Math.Sqrt(X * X + Y * Y);
        public double LengthSq => X * X + Y * Y;
        public V2 Normalized { get { double l = Length; return l > 1e-9 ? new V2(X / l, Y / l) : new V2(1, 0); } }
        public V2 Perp => new V2(-Y, X);
        public double Angle => Math.Atan2(Y, X);
        public static V2 operator +(V2 a, V2 b) => new V2(a.X + b.X, a.Y + b.Y);
        public static V2 operator -(V2 a, V2 b) => new V2(a.X - b.X, a.Y - b.Y);
        public static V2 operator -(V2 a) => new V2(-a.X, -a.Y);
        public static V2 operator *(V2 a, double s) => new V2(a.X * s, a.Y * s);
        public static V2 operator *(double s, V2 a) => new V2(a.X * s, a.Y * s);
        public static V2 operator /(V2 a, double s) => new V2(a.X / s, a.Y / s);
        public static double Dot(V2 a, V2 b) => a.X * b.X + a.Y * b.Y;
        public static double Dist(V2 a, V2 b) => (a - b).Length;
        public static V2 Lerp(V2 a, V2 b, double t) => new V2(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        public static V2 FromAngle(double a, double len = 1) => new V2(Math.Cos(a) * len, Math.Sin(a) * len);
        public V2 Rotate(double a) { double c = Math.Cos(a), s = Math.Sin(a); return new V2(X * c - Y * s, X * s + Y * c); }
        public override string ToString() => $"({X:0},{Y:0})";
    }

    public struct RectD
    {
        public double X, Y, W, H;
        public RectD(double x, double y, double w, double h) { X = x; Y = y; W = w; H = h; }
        public double Right => X + W;
        public double Bottom => Y + H;
        public V2 Center => new V2(X + W / 2, Y + H / 2);
        public bool Contains(V2 p) => p.X >= X && p.X <= Right && p.Y >= Y && p.Y <= Bottom;
        public RectD Inflate(double d) => new RectD(X - d, Y - d, W + 2 * d, H + 2 * d);
        public V2 Clamp(V2 p) => new V2(Math.Clamp(p.X, X, Math.Max(X, Right)), Math.Clamp(p.Y, Y, Math.Max(Y, Bottom)));
        public double DistanceTo(V2 p)
        {
            double dx = Math.Max(Math.Max(X - p.X, 0), p.X - Right);
            double dy = Math.Max(Math.Max(Y - p.Y, 0), p.Y - Bottom);
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }

    public static class MathX
    {
        public static double Clamp01(double v) => v < 0 ? 0 : (v > 1 ? 1 : v);
        public static double Lerp(double a, double b, double t) => a + (b - a) * t;
        public static double WrapAngle(double a)
        {
            while (a > Math.PI) a -= 2 * Math.PI;
            while (a < -Math.PI) a += 2 * Math.PI;
            return a;
        }
        public static double SmoothStep(double t) { t = Clamp01(t); return t * t * (3 - 2 * t); }
        public static double Approach(double cur, double target, double maxDelta)
        {
            if (cur < target) return Math.Min(cur + maxDelta, target);
            return Math.Max(cur - maxDelta, target);
        }
        public static double TurnToward(double cur, double target, double maxDelta)
        {
            double d = WrapAngle(target - cur);
            if (Math.Abs(d) <= maxDelta) return target;
            return cur + Math.Sign(d) * maxDelta;
        }
        /// <summary>Distance from point p to segment ab.</summary>
        public static double SegDist(V2 p, V2 a, V2 b)
        {
            V2 ab = b - a; double l2 = ab.LengthSq;
            if (l2 < 1e-9) return V2.Dist(p, a);
            double t = Clamp01(V2.Dot(p - a, ab) / l2);
            return V2.Dist(p, a + ab * t);
        }
        public static double Range(this Random r, double a, double b) => a + r.NextDouble() * (b - a);
        public static bool Chance(this Random r, double p) => r.NextDouble() < p;
    }
}
