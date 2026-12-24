using System;
using System.Windows;
using System.Windows.Media;
using DesktopSpider.Core;
using DesktopSpider.Platform;

namespace DesktopSpider.Sim
{
    public enum PreyState { Flying, Stuck, Dazed, Gone }

    /// <summary>A small fly: wanders across the desktop, can get stuck in webs, or is offered by the user.</summary>
    public sealed class Prey
    {
        public V2 Pos, Vel;
        public PreyState State;
        public OverlayWindow Window;
        public Web StuckIn;
        public double Wrap;          // 0..1 silk wrapping progress while being eaten
        public double Life;
        public bool FromUser;
        private double _wing, _t, _turn;
        private V2 _exitDir;
        private readonly Random _rng;
        private const double WinDip = 34;

        public Prey(Random rng, V2 pos, PreyState state, bool fromUser)
        {
            _rng = rng; Pos = pos; State = state; FromUser = fromUser;
            Life = state == PreyState.Dazed ? rng.Range(70, 110) : rng.Range(45, 95);
            Vel = V2.FromAngle(rng.NextDouble() * Math.PI * 2, 120);
            _exitDir = V2.FromAngle(rng.NextDouble() * Math.PI * 2);
        }

        public double Scale => Monitors.ScaleAt(Pos);

        public void Update(double dt, World world)
        {
            _t += dt; _wing += dt * 60;
            Life -= dt;
            double sc = Scale;
            switch (State)
            {
                case PreyState.Flying:
                {
                    _turn += _rng.Range(-3, 3) * dt;
                    _turn = Math.Clamp(_turn, -2.5, 2.5);
                    double speed = (Life > 0 ? 150 : 260) * sc;
                    double ang = Vel.Angle + _turn * dt + Math.Sin(_t * 3.1) * 0.8 * dt;
                    if (Life <= 0) ang = MathX.TurnToward(ang, _exitDir.Angle, 2 * dt);
                    else if (!Monitors.InAnyWork(Pos, 30 * sc))
                    {
                        var m = Monitors.At(Pos);
                        ang = MathX.TurnToward(ang, (m.Work.Center - Pos).Angle, 4 * dt);
                    }
                    Vel = V2.FromAngle(ang, speed);
                    Pos += Vel * dt + new V2(0, Math.Sin(_t * 9) * 12 * sc * dt);
                    if (Life <= 0 && !Monitors.InAnyWork(Pos, -60 * sc)) State = PreyState.Gone;
                    if (Life > -30 && world.Settings.ShowWebs)
                    {
                        foreach (var w in world.Webs)
                        {
                            if (w.Contains(Pos, -w.Radius * 0.15) && _rng.Chance(dt * 2.2 * w.Integrity))
                            {
                                State = PreyState.Stuck; StuckIn = w; Life = _rng.Range(120, 200);
                                w.DamageNear(Pos, 3 * sc);
                                world.Event($"A fly got stuck in the web!");
                                break;
                            }
                        }
                    }
                    if (Life < -40) State = PreyState.Gone;
                    break;
                }
                case PreyState.Stuck:
                    if (StuckIn == null || !world.Webs.Contains(StuckIn)) { State = PreyState.Flying; Life = 10; break; }
                    if (Life <= 0 && Wrap <= 0)
                    {
                        // struggled free, tearing the web
                        StuckIn.DamageNear(Pos, 10 * sc);
                        State = PreyState.Flying; Life = 0; StuckIn = null;
                    }
                    break;
                case PreyState.Dazed:
                    if (Life <= 0 && Wrap <= 0) { State = PreyState.Flying; Life = 0; }
                    break;
            }
        }

        public void Place()
        {
            if (Window == null) return;
            double sc = Scale;
            int s = (int)Math.Ceiling(WinDip * sc);
            Window.SetBounds((int)Math.Round(Pos.X - s / 2.0), (int)Math.Round(Pos.Y - s / 2.0), s, s);
            Window.Redraw();
        }

        private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        private static readonly Brush BodyBrush = Frozen(Color.FromArgb(255, 35, 38, 42));
        private static readonly Brush WingBrush = Frozen(Color.FromArgb(130, 200, 220, 235));
        private static readonly Brush EyeBrush = Frozen(Color.FromArgb(255, 160, 32, 26));

        public void Render(DrawingContext dc)
        {
            if (Window == null) return;
            double sc = Scale;
            var c = new Point(Window.PxW / 2.0, Window.PxH / 2.0);
            double ang = State == PreyState.Flying ? Vel.Angle * 180 / Math.PI : (State == PreyState.Stuck ? Math.Sin(_t * 17) * 25 : 90);
            var jitter = State != PreyState.Flying && Wrap < 1 ? new Vector(Math.Sin(_t * 31) * 1.2 * sc, Math.Cos(_t * 27) * 0.8 * sc) : new Vector();
            dc.PushTransform(new TranslateTransform(c.X + jitter.X, c.Y + jitter.Y));
            dc.PushTransform(new RotateTransform(ang));
            double flap = State == PreyState.Flying ? Math.Sin(_wing) * 0.6 : (State == PreyState.Stuck ? Math.Sin(_wing * 0.7) * 0.2 : 0.05);
            if (Wrap < 0.6)
            {
                dc.PushTransform(new RotateTransform(-110 - flap * 40));
                dc.DrawEllipse(WingBrush, null, new Point(-4 * sc, 0), 5.5 * sc, 2.3 * sc);
                dc.Pop();
                dc.PushTransform(new RotateTransform(110 + flap * 40));
                dc.DrawEllipse(WingBrush, null, new Point(-4 * sc, 0), 5.5 * sc, 2.3 * sc);
                dc.Pop();
            }
            dc.DrawEllipse(BodyBrush, null, new Point(-1.5 * sc, 0), 4.5 * sc, 2.6 * sc);
            dc.DrawEllipse(BodyBrush, null, new Point(3.5 * sc, 0), 2.2 * sc, 2.2 * sc);
            dc.DrawEllipse(EyeBrush, null, new Point(4.5 * sc, -1.4 * sc), 1.1 * sc, 1.1 * sc);
            dc.DrawEllipse(EyeBrush, null, new Point(4.5 * sc, 1.4 * sc), 1.1 * sc, 1.1 * sc);
            if (Wrap > 0)
            {
                var silk = new SolidColorBrush(Color.FromArgb((byte)(Wrap * 235), 240, 240, 236));
                dc.DrawEllipse(silk, null, new Point(0, 0), 6.2 * sc, 3.6 * sc);
            }
            dc.Pop(); dc.Pop();
        }
    }
}
