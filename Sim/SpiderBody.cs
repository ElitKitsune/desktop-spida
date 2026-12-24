using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using DesktopSpider.Core;
using DesktopSpider.Model;

namespace DesktopSpider.Sim
{
    public enum PoseMode { Normal, Climb, Sleep, Spin, Rear, Held, Air, Happy, Eat }

    /// <summary>
    /// Procedural eight-legged body supporting multiple distinct spider species:
    /// planted feet in world space, alternating tetrapod gait, two-bone IK legs,
    /// species-specific anatomy/markings/eyes, breathing, poses and emote particles.
    /// </summary>
    public sealed class SpiderBody
    {
        private sealed class Leg
        {
            public int Side, K;          // side -1 left / +1 right, K 0 = front .. 3 = back
            public V2 HipB, RestB;       // body-frame (DIP), x forward / y right
            public V2 Foot, From, To;    // world px
            public double T = 1, Dur = 0.15, Lift;
            public bool Stepping;
            public bool GroupA;
            public V2 IdleOffset;
        }

        private sealed class Particle
        {
            public string Text; public V2 Off, Vel; public double Life, MaxLife; public Color Color; public double Size;
        }

        private readonly Leg[] _legs = new Leg[8];
        private readonly List<Particle> _particles = new List<Particle>();
        private readonly Random _rng;
        private double _time, _breath, _idleTimer, _palp;
        private bool _planted;
        private SpiderSpecies _species = SpiderSpecies.All[0];

        public V2 Pos;
        public double Heading;          // radians, 0 = facing +X
        public V2 Velocity;
        public double Scale = 1;
        public PoseMode Mode;
        public double JumpHeight;       // 0..1
        public double Excitement;
        public double LookOffset;

        public SpiderSpecies Species
        {
            get => _species;
            set
            {
                if (value == null || value == _species) return;
                _species = value;
                RebuildLegGeometry();
                _cacheScale = -1;
                if (_planted) PlantAll();
            }
        }

        public const double WindowWidthDip = 320;
        public const double WindowHeightDip = 200;
        public const double HitRadiusDip = 22;

        private static readonly double[] RestAngle = { 38, 78, 112, 148 };
        private static readonly double[] RestRadius = { 20, 16.5, 15.5, 19 };
        private const double BaseFemur = 10.5, BaseTibia = 12.5;

        public SpiderBody(Random rng, SpiderSpecies species = null)
        {
            _rng = rng;
            _species = species ?? SpiderSpecies.All[0];
            for (int i = 0; i < 8; i++)
            {
                int side = i < 4 ? -1 : 1, k = i % 4;
                bool groupA = (side < 0) == (k % 2 == 0);
                _legs[i] = new Leg { Side = side, K = k, GroupA = groupA };
            }
            RebuildLegGeometry();
        }

        private void RebuildLegGeometry()
        {
            double sz = _species.SizeScale;
            double ll = _species.LegLengthScale * sz;
            for (int i = 0; i < 8; i++)
            {
                var l = _legs[i];
                var hip = new V2((4.6 - l.K * 1.7) * sz, l.Side * (1.6 + (l.K == 0 || l.K == 3 ? 0.4 : 1.0)) * sz);
                double a = RestAngle[l.K] * Math.PI / 180;
                l.HipB = hip;
                l.RestB = hip + new V2(Math.Cos(a), l.Side * Math.Sin(a)) * (RestRadius[l.K] * ll);
            }
        }

        private V2 ToWorld(V2 bodyDip) => Pos + bodyDip.Rotate(Heading) * Scale;

        private V2 Ideal(Leg l)
        {
            double spread = 1.0;
            switch (Mode)
            {
                case PoseMode.Climb: spread = 1.12; break;
                case PoseMode.Sleep: spread = 0.54; break;
                case PoseMode.Eat: spread = 0.90; break;
            }
            var rest = l.HipB + (l.RestB - l.HipB) * spread + l.IdleOffset;
            return ToWorld(rest);
        }

        public void PlantAll()
        {
            foreach (var l in _legs) { l.Foot = Ideal(l); l.Stepping = false; l.T = 1; l.Lift = 0; }
            _planted = true;
        }

        public void Emote(string text, Color color, double sizeDip = 13)
        {
            _particles.Add(new Particle
            {
                Text = text, Color = color, Size = sizeDip,
                Off = new V2(_rng.Range(-6, 6), -20), Vel = new V2(_rng.Range(-8, 8), -22),
                Life = 1.8, MaxLife = 1.8
            });
            if (_particles.Count > 12) _particles.RemoveAt(0);
        }

        public bool HasParticles => _particles.Count > 0;

        public void Update(double dt)
        {
            if (!_planted) PlantAll();
            _time += dt;
            _breath += dt * (Mode == PoseMode.Sleep ? 1.4 : 2.6 + Excitement * 3);
            _palp += dt * (Mode == PoseMode.Eat ? 18 : 4 + Excitement * 6);
            double speed = Velocity.Length / Scale;

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var p = _particles[i];
                p.Life -= dt; p.Off += p.Vel * dt;
                if (p.Life <= 0) _particles.RemoveAt(i);
            }

            if (Mode == PoseMode.Held || Mode == PoseMode.Air)
            {
                foreach (var l in _legs)
                {
                    V2 b;
                    if (Mode == PoseMode.Held)
                    {
                        double ph = _time * 9 + l.K * 1.3 + (l.Side > 0 ? 2 : 0);
                        double tuck = 0.75 + 0.2 * Math.Sin(ph);
                        b = l.HipB + (l.RestB - l.HipB) * tuck + new V2(Math.Sin(ph * 1.3) * 2.5, Math.Cos(ph) * 2);
                    }
                    else b = l.HipB + (l.RestB - l.HipB) * 0.72;
                    l.Foot = ToWorld(b); l.Stepping = false; l.T = 1; l.Lift = Mode == PoseMode.Held ? 0.6 : 0.4;
                }
                return;
            }

            _idleTimer -= dt;
            if (_idleTimer <= 0)
            {
                _idleTimer = Mode == PoseMode.Sleep ? _rng.Range(3, 7) : _rng.Range(0.6, 2.5) / (1 + Excitement);
                var l = _legs[_rng.Next(8)];
                l.IdleOffset = speed < 5 && Mode != PoseMode.Sleep ? new V2(_rng.Range(-2.2, 2.2), _rng.Range(-1.5, 1.5)) : V2.Zero;
            }

            double ll = _species.LegLengthScale * _species.SizeScale;
            double threshold = (speed > 4 ? 5.5 : 2.2) * ll * Scale;
            if (Mode == PoseMode.Climb) threshold *= 0.85;
            double dur = Math.Clamp(0.22 - speed * 0.0016, 0.075, 0.22);
            if (Mode == PoseMode.Sleep) dur = 0.35;
            bool aStepping = false, bStepping = false;
            foreach (var l in _legs) if (l.Stepping) { if (l.GroupA) aStepping = true; else bStepping = true; }

            for (int i = 0; i < 8; i++)
            {
                var l = _legs[i];
                bool rear = (Mode == PoseMode.Rear && l.K == 0) || (Mode == PoseMode.Spin && l.K == 3) || (Mode == PoseMode.Eat && l.K == 0);
                if (rear)
                {
                    double w = Math.Sin(_time * (Mode == PoseMode.Rear ? 7 : 11) + l.Side);
                    var b = l.HipB + new V2((Mode == PoseMode.Spin ? -14 : 17 + w * 2) * ll, l.Side * (Mode == PoseMode.Eat ? 4 : 7 + w * 2.5) * ll);
                    l.Foot = V2.Lerp(l.Foot, ToWorld(b), Math.Min(1, dt * 14));
                    l.Lift = Mode == PoseMode.Spin ? 0.3 + 0.3 * Math.Abs(w) : 1; l.Stepping = false; l.T = 1;
                    continue;
                }
                var ideal = Ideal(l);
                if (l.Stepping)
                {
                    l.T += dt / l.Dur;
                    if (l.T >= 1) { l.T = 1; l.Stepping = false; l.Foot = l.To; l.Lift = 0; }
                    else
                    {
                        l.To = ideal + Velocity * (l.Dur * (1 - l.T) * 0.9);
                        l.Foot = V2.Lerp(l.From, l.To, MathX.SmoothStep(l.T));
                        l.Lift = Math.Sin(Math.PI * l.T);
                    }
                }
                else
                {
                    l.Lift = Math.Max(0, l.Lift - dt * 6);
                    double d = V2.Dist(l.Foot, ideal);
                    bool groupBusy = l.GroupA ? bStepping : aStepping;
                    bool force = d > threshold * 2.6;
                    if ((d > threshold && !groupBusy) || force)
                    {
                        l.Stepping = true; l.T = 0; l.Dur = dur * _rng.Range(0.9, 1.1);
                        l.From = l.Foot; l.To = ideal + Velocity * (l.Dur * 0.9);
                        if (l.GroupA) aStepping = true; else bStepping = true;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ rendering cache

        private static Brush Frozen(Brush b) { b.Freeze(); return b; }
        private static Brush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        private static Color Shift(Color c, int d, byte a = 255) => Color.FromArgb(a,
            (byte)Math.Clamp(c.R + d, 0, 255),
            (byte)Math.Clamp(c.G + d, 0, 255),
            (byte)Math.Clamp(c.B + d, 0, 255));

        private static readonly Brush HitBrush = Solid(Color.FromArgb(1, 0, 0, 0));
        private static readonly Brush ShadowBrush = Solid(Color.FromArgb(62, 0, 0, 0));
        private static readonly Brush EyeBrush = Solid(Color.FromRgb(10, 10, 14));
        private static readonly Brush GlintBrush = Solid(Color.FromArgb(235, 255, 255, 255));
        private static readonly Brush GlossBrush = Solid(Color.FromArgb(90, 255, 255, 255));
        private static readonly Brush LabelBg = Solid(Color.FromArgb(190, 22, 23, 28));
        private static readonly Typeface Face = new Typeface("Segoe UI Semibold");
        private static readonly Typeface SymFace = new Typeface("Segoe UI Symbol");

        private double _cacheScale = -1;
        private string _cacheSpeciesId;
        private Pen _legOutlinePen, _legPen, _tibPen, _liftPen, _bandPen, _palpPen, _bodyRimPen, _stripePen;
        private Brush _kneeBrush, _abdBrush, _cephBrush, _accentBrush, _accent2Brush;

        private void EnsureRenderCache(double s)
        {
            if (Math.Abs(_cacheScale - s) < 1e-4 && _cacheSpeciesId == _species.Id && _legPen != null) return;
            _cacheScale = s;
            _cacheSpeciesId = _species.Id;

            var sp = _species;
            double lt = sp.LegThickness * sp.SizeScale;
            byte bodyAlpha = sp.Translucent ? (byte)215 : (byte)255;

            var legBrush = Solid(Color.FromArgb(bodyAlpha, sp.LegColor.R, sp.LegColor.G, sp.LegColor.B));
            var outlineColor = sp.Translucent ? Color.FromArgb(115, 40, 56, 74) : Color.FromArgb(155, 10, 9, 10);
            _legOutlinePen = new Pen(Solid(outlineColor), (2.75 * lt) * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            _legPen = new Pen(legBrush, (1.85 * lt) * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            _tibPen = new Pen(legBrush, (1.32 * lt) * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

            var liftCol = Shift(sp.LegColor, 48, bodyAlpha);
            _liftPen = new Pen(Solid(liftCol), (1.55 * lt) * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            _bandPen = new Pen(Solid(sp.AccentColor), (1.45 * lt) * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            _kneeBrush = Solid(sp.RedKnees ? sp.AccentColor : liftCol);

            var palpCol = sp.Marking == MarkingStyle.JumpingStripes ? sp.AccentSecondary : Shift(sp.LegColor, 18, bodyAlpha);
            _palpPen = new Pen(Solid(palpCol), 1.45 * sp.LegThickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

            var rimCol = sp.Translucent ? Color.FromArgb(150, 255, 255, 255) : Color.FromArgb(105, 225, 200, 175);
            _bodyRimPen = new Pen(Solid(rimCol), 0.7);
            _stripePen = new Pen(Solid(sp.AccentSecondary), 1.35) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

            _legOutlinePen.Freeze(); _legPen.Freeze(); _tibPen.Freeze(); _liftPen.Freeze();
            _bandPen.Freeze(); _palpPen.Freeze(); _bodyRimPen.Freeze(); _stripePen.Freeze();

            _abdBrush = Frozen(new RadialGradientBrush(
                Shift(sp.BodyColor, sp.GlossyBody ? 65 : 48, bodyAlpha),
                Shift(sp.BodyColor, -32, bodyAlpha))
            { GradientOrigin = new Point(0.6, 0.32), Center = new Point(0.5, 0.45) });

            var cephBase = sp.EffectiveCephColor;
            _cephBrush = Frozen(new RadialGradientBrush(
                Shift(cephBase, 38, bodyAlpha),
                Shift(cephBase, -36, bodyAlpha))
            { GradientOrigin = new Point(0.55, 0.35) });

            _accentBrush = Solid(sp.AccentColor);
            _accent2Brush = Solid(sp.AccentSecondary);
        }

        public void Render(DrawingContext dc, Point center, string label, bool labelBelow = false)
        {
            double s = Scale;
            var sp = _species;
            EnsureRenderCache(s);
            double lift = JumpHeight * 14 * s;
            double sz = sp.SizeScale;
            double ll = sp.LegLengthScale * sz;

            dc.DrawEllipse(HitBrush, null, center, HitRadiusDip * s, HitRadiusDip * s);
            dc.DrawEllipse(ShadowBrush, null, new Point(center.X + 2 * s + lift * 0.4, center.Y + 3 * s + lift), 9.5 * sz * s, 7.5 * sz * s);

            var bodyCenter = center + new Vector(0, -lift);
            double hop = Mode == PoseMode.Happy ? Math.Abs(Math.Sin(_time * 10)) * 2.5 * s : 0;
            bodyCenter.Y -= hop;

            V2 c = new V2(bodyCenter.X, bodyCenter.Y);
            foreach (var l in _legs)
            {
                V2 hip = c + l.HipB.Rotate(Heading) * s;
                V2 foot = new V2(center.X, center.Y) + (l.Foot - Pos) + new V2(0, -lift * 0.3);
                double a = BaseFemur * ll * s * (1 + l.Lift * 0.08), b = BaseTibia * ll * s;
                V2 dv = foot - hip; double d = dv.Length;
                if (d > a + b - 0.5) { foot = hip + dv.Normalized * (a + b - 0.5); dv = foot - hip; d = dv.Length; }
                if (d < 1e-3) continue;
                double cosA = Math.Clamp((a * a + d * d - b * b) / (2 * a * d), -1, 1);
                double sinA = Math.Sqrt(1 - cosA * cosA);
                V2 dir = dv / d; V2 perp = dir.Perp;
                if (V2.Dot(perp, hip - c) < 0) perp = -perp;
                V2 knee = hip + dir * (a * cosA) + perp * (a * sinA + l.Lift * 2.5 * s);
                var hp = new Point(hip.X, hip.Y); var kp = new Point(knee.X, knee.Y); var fp = new Point(foot.X, foot.Y);

                dc.DrawLine(_legOutlinePen, hp, kp);
                dc.DrawLine(_legOutlinePen, kp, fp);
                dc.DrawLine(_legPen, hp, kp);
                dc.DrawLine(l.Lift > 0.5 ? _liftPen : _tibPen, kp, fp);

                if (sp.BandedLegs)
                {
                    var midF = new Point(hp.X + (kp.X - hp.X) * 0.48, hp.Y + (kp.Y - hp.Y) * 0.48);
                    var midF2 = new Point(hp.X + (kp.X - hp.X) * 0.72, hp.Y + (kp.Y - hp.Y) * 0.72);
                    var midT = new Point(kp.X + (fp.X - kp.X) * 0.40, kp.Y + (fp.Y - kp.Y) * 0.40);
                    var midT2 = new Point(kp.X + (fp.X - kp.X) * 0.62, kp.Y + (fp.Y - kp.Y) * 0.62);
                    dc.DrawLine(_bandPen, midF, midF2);
                    dc.DrawLine(_bandPen, midT, midT2);
                }

                double kneeR = (sp.RedKnees ? 2.15 : 1.2) * sp.SizeScale * s;
                dc.DrawEllipse(_kneeBrush, null, kp, kneeR, kneeR);
            }

            double breath = 1 + Math.Sin(_breath) * (Mode == PoseMode.Sleep ? 0.05 : 0.03);
            double wig = Mode == PoseMode.Spin ? Math.Sin(_time * 14) * 9 : 0;
            dc.PushTransform(new TranslateTransform(bodyCenter.X, bodyCenter.Y));
            dc.PushTransform(new RotateTransform(Heading * 180 / Math.PI));
            dc.PushTransform(new ScaleTransform(s * sz, s * sz));

            // Abdomen
            dc.PushTransform(new RotateTransform(wig, -1, 0));
            double abdX = -sp.AbdomenLen * 0.96;
            double ax = sp.AbdomenLen * breath, ay = sp.AbdomenWid * breath;
            dc.DrawEllipse(_abdBrush, _bodyRimPen, new Point(abdX, 0), ax, ay);
            DrawAbdomenMarkings(dc, sp, abdX, ax, ay);
            if (sp.GlossyBody)
                dc.DrawEllipse(GlossBrush, null, new Point(abdX + ax * 0.22, -ay * 0.34), ax * 0.32, ay * 0.18);
            dc.Pop();

            // Cephalothorax
            double cephX = 2.4;
            dc.DrawEllipse(_cephBrush, _bodyRimPen, new Point(cephX, 0), sp.CephLen, sp.CephWid);
            if (sp.Marking == MarkingStyle.WolfStripes)
            {
                dc.DrawLine(_stripePen, new Point(cephX - 3.6, -1.6), new Point(cephX + 3.2, -1.3));
                dc.DrawLine(_stripePen, new Point(cephX - 3.6, 1.6), new Point(cephX + 3.2, 1.3));
            }
            else if (sp.Marking == MarkingStyle.JumpingStripes)
            {
                dc.DrawEllipse(_accentBrush, null, new Point(cephX - 1.5, 0), 1.6, 2.5);
            }

            // Pedipalps / chelicerae
            double pw = Math.Sin(_palp) * 0.85;
            double px0 = cephX + sp.CephLen * 0.78;
            dc.DrawLine(_palpPen, new Point(px0, -1.6), new Point(px0 + 3.1 + pw, -2.5 - pw * 0.45));
            dc.DrawLine(_palpPen, new Point(px0, 1.6), new Point(px0 + 3.1 - pw, 2.5 + pw * 0.45));

            // Eyes
            DrawEyes(dc, sp, cephX);

            dc.Pop(); dc.Pop(); dc.Pop();

            // Emote particles
            foreach (var p in _particles)
            {
                double alpha = Math.Clamp(p.Life / p.MaxLife * 1.6, 0, 1);
                var br = new SolidColorBrush(Color.FromArgb((byte)(alpha * 255), p.Color.R, p.Color.G, p.Color.B));
                var ft = new FormattedText(p.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, SymFace, p.Size * s, br, 1.0);
                dc.DrawText(ft, new Point(center.X + p.Off.X * s - ft.Width / 2, center.Y + p.Off.Y * s - ft.Height / 2));
            }

            if (!string.IsNullOrEmpty(label))
            {
                var ft = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, 11.5 * s, Brushes.White, 1.0);
                double w = ft.Width + 14 * s, h = ft.Height + 6 * s;
                double y = labelBelow ? center.Y + 34 * s : center.Y - 42 * s - h;
                var r = new Rect(center.X - w / 2, y, w, h);
                dc.DrawRoundedRectangle(LabelBg, null, r, 6 * s, 6 * s);
                dc.DrawText(ft, new Point(r.X + 7 * s, r.Y + 3 * s));
            }
        }

        private void DrawAbdomenMarkings(DrawingContext dc, SpiderSpecies sp, double cx, double ax, double ay)
        {
            switch (sp.Marking)
            {
                case MarkingStyle.CrossFolium:
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx - 0.3, 0), ax * 0.65, ay * 0.38);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx + 2.4, 0), 2.0, 1.3);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx - 0.7, 0), 1.6, 1.1);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx - 3.5, 0), 1.1, 0.8);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx + 0.5, -3.5), 0.9, 0.7);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx + 0.5, 3.5), 0.9, 0.7);
                    break;

                case MarkingStyle.JumpingStripes:
                    dc.DrawEllipse(_accentBrush, null, new Point(cx + 2.5, 0), 1.6, ay * 0.68);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx - 1.2, -2.1), 1.5, 1.1);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx - 1.2, 2.1), 1.5, 1.1);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx - 4.0, 0), 1.2, 1.5);
                    break;

                case MarkingStyle.RedHourglass:
                    var g = new StreamGeometry();
                    using (var ctx = g.Open())
                    {
                        ctx.BeginFigure(new Point(cx + 3.2, -2.5), true, true);
                        ctx.LineTo(new Point(cx + 3.2, 2.5), true, false);
                        ctx.LineTo(new Point(cx - 3.2, -2.5), true, false);
                        ctx.LineTo(new Point(cx - 3.2, 2.5), true, false);
                    }
                    g.Freeze();
                    dc.DrawGeometry(_accentBrush, null, g);
                    break;

                case MarkingStyle.GoldenBanded:
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx, 0), ax * 0.78, ay * 0.55);
                    for (int i = -2; i <= 2; i++)
                        dc.DrawEllipse(_accentBrush, null, new Point(cx + i * 2.8, 0), 1.15, ay * 0.42);
                    break;

                case MarkingStyle.WolfStripes:
                    dc.DrawLine(_stripePen, new Point(cx - ax * 0.68, -2.1), new Point(cx + ax * 0.65, -1.9));
                    dc.DrawLine(_stripePen, new Point(cx - ax * 0.68, 2.1), new Point(cx + ax * 0.65, 1.9));
                    dc.DrawEllipse(_accentBrush, null, new Point(cx + 0.5, 0), ax * 0.52, 1.2);
                    break;

                case MarkingStyle.PeacockFan:
                    dc.DrawEllipse(_accentBrush, null, new Point(cx, 0), ax * 0.78, ay * 0.74);
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx + 1.4, -2.1), 2.1, 1.3);
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx + 1.4, 2.1), 2.1, 1.3);
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx - 2.6, 0), 2.0, 2.6);
                    dc.DrawEllipse(GlintBrush, null, new Point(cx + 0.3, 0), 1.1, 1.1);
                    break;

                case MarkingStyle.GhostDelicate:
                    dc.DrawEllipse(_accentBrush, null, new Point(cx + 1.2, 0), ax * 0.45, ay * 0.25);
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx - 1.8, -1.6), 1.2, 0.8);
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx - 1.8, 1.6), 1.2, 0.8);
                    break;

                case MarkingStyle.TarantulaFuzzy:
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx - 1.0, 0), ax * 0.55, ay * 0.42);
                    dc.DrawEllipse(_abdBrush, null, new Point(cx - 1.0, 0), ax * 0.42, ay * 0.30);
                    break;

                case MarkingStyle.SpinyShell:
                {
                    // 6 iconic crimson shell spikes protruding around the wide spiny orb-weaver abdomen
                    var spikeG = new StreamGeometry();
                    using (var ctx = spikeG.Open())
                    {
                        double[] sx = { cx + ax * 0.35, cx - ax * 0.05, cx - ax * 0.72 };
                        double[] sy = { ay * 0.85, ay * 0.96, ay * 0.62 };
                        double[] tx = { cx + ax * 0.62, cx - ax * 0.15, cx - ax * 1.18 };
                        double[] ty = { ay * 1.38, ay * 1.48, ay * 1.02 };
                        for (int side = -1; side <= 1; side += 2)
                        {
                            for (int i = 0; i < 3; i++)
                            {
                                ctx.BeginFigure(new Point(sx[i] + 1.3, side * sy[i] * 0.85), true, true);
                                ctx.LineTo(new Point(tx[i], side * ty[i]), true, false);
                                ctx.LineTo(new Point(sx[i] - 1.5, side * sy[i] * 0.85), true, false);
                            }
                        }
                    }
                    spikeG.Freeze();
                    dc.DrawGeometry(_accentBrush, null, spikeG);
                    // Characteristic black dots on the bright shell
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx + 2.2, -3.2), 1.0, 1.0);
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx + 2.2, 3.2), 1.0, 1.0);
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx - 0.8, -4.6), 1.05, 1.05);
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx - 0.8, 4.6), 1.05, 1.05);
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx - 0.2, 0), 1.25, 1.25);
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx - 3.6, -2.0), 0.95, 0.95);
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx - 3.6, 2.0), 0.95, 0.95);
                    break;
                }

                case MarkingStyle.GreenLynxChevron:
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx + 0.8, 0), ax * 0.68, ay * 0.34);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx + 3.0, 0), 1.6, 1.1);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx - 0.4, 0), 1.3, 0.9);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx - 3.6, 0), 1.0, 0.7);
                    break;

                case MarkingStyle.WaspZebra:
                    // Crisp horizontal yellow-and-black zebra/tiger bands
                    for (int i = -3; i <= 3; i++)
                    {
                        double bx = cx + i * 2.45;
                        double u = Math.Clamp((bx - cx) / ax, -0.92, 0.92);
                        double halfH = ay * Math.Sqrt(Math.Max(0.05, 1 - u * u)) * 0.92;
                        dc.DrawLine(_stripePen, new Point(bx, -halfH), new Point(bx, halfH));
                    }
                    break;

                case MarkingStyle.CobaltSapphire:
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx - 0.5, 0), ax * 0.55, ay * 0.36);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx + 3.2, 0), 1.3, 2.0);
                    break;

                case MarkingStyle.MarbledPumpkin:
                    // Rich marbled lattice on plump pumpkin-orange abdomen
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx + 0.5, 0), ax * 0.72, ay * 0.66);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx + 0.8, 0), ax * 0.56, ay * 0.22);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx + 2.5, -3.5), 1.6, 1.2);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx + 2.5, 3.5), 1.6, 1.2);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx - 2.2, -3.6), 1.5, 1.2);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx - 2.2, 3.6), 1.5, 1.2);
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx + 0.8, 0), 2.1, 1.1);
                    break;

                case MarkingStyle.GoliathRust:
                    dc.DrawEllipse(_accent2Brush, null, new Point(cx - 0.8, 0), ax * 0.66, ay * 0.48);
                    dc.DrawEllipse(_accentBrush, null, new Point(cx + 2.6, 0), 1.6, 2.4);
                    break;
            }
        }

        private void DrawEyes(DrawingContext dc, SpiderSpecies sp, double cephX)
        {
            double lo = Math.Clamp(LookOffset, -1, 1);
            bool closed = Mode == PoseMode.Sleep;
            double ex = cephX + sp.CephLen * 0.62;

            if (sp.BigFrontEyes)
            {
                double rMain = 1.95;
                dc.DrawEllipse(EyeBrush, null, new Point(ex + 0.6, -1.6 + lo * 0.35), closed ? 1.5 : rMain, closed ? 0.4 : rMain);
                dc.DrawEllipse(EyeBrush, null, new Point(ex + 0.6, 1.6 + lo * 0.35), closed ? 1.5 : rMain, closed ? 0.4 : rMain);
                dc.DrawEllipse(EyeBrush, null, new Point(ex - 0.5, -3.5), 1.05, 1.05);
                dc.DrawEllipse(EyeBrush, null, new Point(ex - 0.5, 3.5), 1.05, 1.05);
                if (!closed)
                {
                    dc.DrawEllipse(GlintBrush, null, new Point(ex + 1.15, -2.1 + lo * 0.35), 0.65, 0.65);
                    dc.DrawEllipse(GlintBrush, null, new Point(ex + 1.15, 1.1 + lo * 0.35), 0.65, 0.65);
                    dc.DrawEllipse(GlintBrush, null, new Point(ex + 0.1, -1.1 + lo * 0.35), 0.3, 0.3);
                    dc.DrawEllipse(GlintBrush, null, new Point(ex + 0.1, 2.1 + lo * 0.35), 0.3, 0.3);
                }
            }
            else
            {
                dc.DrawEllipse(EyeBrush, null, new Point(ex, -1.35 + lo * 0.3), closed ? 1.1 : 1.3, closed ? 0.35 : 1.3);
                dc.DrawEllipse(EyeBrush, null, new Point(ex, 1.35 + lo * 0.3), closed ? 1.1 : 1.3, closed ? 0.35 : 1.3);
                dc.DrawEllipse(EyeBrush, null, new Point(ex - 1.2, -2.9), 0.65, 0.65);
                dc.DrawEllipse(EyeBrush, null, new Point(ex - 1.2, 2.9), 0.65, 0.65);
                dc.DrawEllipse(EyeBrush, null, new Point(ex - 2.1, -1.0), 0.5, 0.5);
                dc.DrawEllipse(EyeBrush, null, new Point(ex - 2.1, 1.0), 0.5, 0.5);
                if (!closed)
                {
                    dc.DrawEllipse(GlintBrush, null, new Point(ex + 0.4, -1.7 + lo * 0.3), 0.42, 0.42);
                    dc.DrawEllipse(GlintBrush, null, new Point(ex + 0.4, 1.0 + lo * 0.3), 0.42, 0.42);
                }
            }
        }
    }
}
