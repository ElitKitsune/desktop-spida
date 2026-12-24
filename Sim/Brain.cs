using System;
using System.Collections.Generic;
using System.Linq;
using DesktopSpider.Core;
using DesktopSpider.Model;
using DesktopSpider.Platform;

namespace DesktopSpider.Sim
{
    public struct CursorInfo
    {
        public V2 Pos, Vel;
        public double Speed;
    }

    /// <summary>
    /// Utility-based autonomous AI. Each behavior is expressed as a plan: a list of small steps
    /// (walk, wait, look around, spin a strand, jump...) executed frame by frame.
    /// </summary>
    public sealed partial class Brain
    {
        private readonly World W;
        private readonly SaveData D;
        private readonly SpiderBody B;
        private readonly Random R;
        private Needs N => D.Needs;
        private Personality P => D.Personality;
        private Preferences F => D.Preferences;

        public Behavior Current { get; private set; } = Behavior.Idle;
        public string Activity { get; private set; } = "Looking around";
        public double LastScore { get; private set; }
        public bool Held { get; private set; }

        private readonly List<Func<double, bool>> _plan = new List<Func<double, bool>>();
        private int _planVer;
        private readonly List<Behavior> _recent = new List<Behavior>();
        private double _behaviorTime, _decideTimer = 2, _reactCd = 3, _petsRecent, _annoyance;
        private double _burstTimer; private bool _burstMoving = true;
        private bool _moved;
        private CursorInfo _cur;
        private double _heldTime, _heldShake, _zzTimer;
        public double CurSpeed;

        public Brain(World w, SaveData d, SpiderBody body, Random rng)
        {
            W = w; D = d; B = body; R = rng;
        }

        private double Sc => Monitors.ScaleAt(B.Pos);
        private V2 Pos { get => B.Pos; set => B.Pos = value; }
        private double DistDip(V2 p) => V2.Dist(Pos, p) / Sc;

        public bool Quiet => !Held && (Current == Behavior.Sleeping || Current == Behavior.Resting || Current == Behavior.Idle)
                             && CurSpeed < 1 && !B.HasParticles;

        private bool Interruptible =>
            Current == Behavior.Idle || Current == Behavior.Walking || Current == Behavior.Exploring ||
            Current == Behavior.Resting || Current == Behavior.Climbing || Current == Behavior.Curious ||
            Current == Behavior.Interacting && !Held;

        // ------------------------------------------------------------------ main update

        public void Update(double dt, CursorInfo cur)
        {
            _cur = cur;
            UpdateNeeds(dt);
            string key = Current.ToString();
            D.BehaviorSeconds[key] = (D.BehaviorSeconds.TryGetValue(key, out var v) ? v : 0) + dt;
            _behaviorTime += dt; _reactCd -= dt;
            _petsRecent = Math.Max(0, _petsRecent - dt / 12);
            _annoyance = Math.Max(0, _annoyance - dt / 120);

            if (Held) { UpdateHeld(dt); B.Update(dt); return; }

            CursorReactions(dt);

            _moved = false;
            if (_plan.Count > 0)
            {
                var step = _plan[0]; int ver = _planVer;
                bool done = step(dt);
                if (done && ver == _planVer && _plan.Count > 0) _plan.RemoveAt(0);
            }
            if (_plan.Count == 0) Decide(true);
            else
            {
                _decideTimer -= dt;
                if (_decideTimer <= 0)
                {
                    _decideTimer = R.Range(2.5, 6);
                    if (Interruptible) Decide(false);
                }
            }
            if (!_moved) { CurSpeed = 0; B.Velocity = V2.Zero; }
            Pos = Monitors.ClampToWork(Pos, 1);
            B.Scale = Sc;
            B.Update(dt);
        }

        // ------------------------------------------------------------------ needs

        private void UpdateNeeds(double dt)
        {
            double moving = CurSpeed / Sc;
            N.Hunger += dt / 2400.0;
            double drain = 1 / 1900.0 + moving / 60.0 / 1500.0;
            if (Current == Behavior.BuildingWeb || Current == Behavior.MaintainingWeb) drain += 1 / 1600.0;
            if (N.Hunger > 0.85) drain += 1 / 1500.0;
            if (Current == Behavior.Sleeping && B.Mode == PoseMode.Sleep) N.Energy += dt / 380.0;
            else if (Current == Behavior.Resting && CurSpeed < 1) N.Energy += dt / 900.0;
            else N.Energy -= dt * drain;

            if (Current == Behavior.Exploring) N.Curiosity -= dt / 80.0;
            else if (Current == Behavior.Curious) N.Curiosity -= dt / 30.0;
            else if (Current != Behavior.Sleeping) N.Curiosity += dt / 700.0 * (0.5 + P.Inquisitive + F.ExplorerDrift);

            var nest = W.NestWeb;
            bool near = nest != null && V2.Dist(Pos, nest.Hub) < nest.Radius * 1.6;
            double target = 0.25 + 0.3 * (nest?.Integrity ?? 0) + (near ? 0.2 * (0.5 + F.HomeBody) : 0)
                            + 0.15 * (1 - N.Hunger) + 0.1 * N.Energy - _annoyance;
            N.Comfort = MathX.Approach(N.Comfort, MathX.Clamp01(target), dt / 90.0);
            N.WebIntegrity = nest?.Integrity ?? 0;
            if (Current == Behavior.Sleeping && near && B.Mode == PoseMode.Sleep)
                F.CornerAffinity[nest.Data.Corner] = Math.Min(1, F.CornerAffinity[nest.Data.Corner] + dt * 0.0003);

            N.Energy = MathX.Clamp01(N.Energy); N.Hunger = MathX.Clamp01(N.Hunger);
            N.Curiosity = MathX.Clamp01(N.Curiosity); N.Trust = MathX.Clamp01(N.Trust);
        }

        // ------------------------------------------------------------------ decisions

        private bool NightTime()
        {
            int h = DateTime.Now.Hour;
            int start = 23 + (int)Math.Round((P.NightOwl - 0.5) * 4), end = start + 8;
            int hh = h < 12 ? h + 24 : h;
            return hh >= start && hh < end;
        }

        public List<(Behavior b, double score)> Score()
        {
            var nest = W.NestWeb;
            var list = new List<(Behavior, double)>();
            bool cursorNear = DistDip(_cur.Pos) < 400;
            double hungry = N.Hunger;
            Prey prey = FindPrey();

            list.Add((Behavior.Idle, 0.16 + P.Laziness * 0.18 + (1 - N.Energy) * 0.1));
            list.Add((Behavior.Walking, 0.18 + N.Energy * 0.2));
            list.Add((Behavior.Climbing, N.Energy * (0.08 + P.ClimbLove * 0.32)));
            list.Add((Behavior.Exploring, N.Curiosity * N.Energy * (0.55 + P.Inquisitive * 0.5 + F.ExplorerDrift - F.HomeBody * 0.2)
                                          + (prey == null ? hungry * 0.25 : 0)));
            double search = 0;
            if (nest == null && N.Energy > 0.1) search = 0.95;
            else if (nest != null && W.Webs.All(w => w.Complete && !w.Collapsed) && W.Webs.Count < 4 && N.Energy > 0.45 && W.CanAttachAnotherWeb())
                search = 0.30 * (0.4 + N.Curiosity + P.Tidiness * 0.4);
            list.Add((Behavior.SearchingForNest, search));

            double build = 0;
            var unfinished = W.Webs.FirstOrDefault(w => !w.Complete && !w.Collapsed);
            if (unfinished != null && N.Energy > 0.15) build = 0.58 + (1 - unfinished.Completion) * 0.42;
            list.Add((Behavior.BuildingWeb, build));

            double repair = 0;
            foreach (var w in W.Webs)
            {
                if (w.Collapsed) continue;
                int dmg = w.DamagedCount;
                if (dmg > 0 && N.Energy > 0.1) repair = Math.Max(repair, 0.25 + Math.Min(1, dmg / (double)Math.Max(1, w.BuiltCount) * 5) * (0.65 + P.Tidiness) * 0.85);
            }
            list.Add((Behavior.MaintainingWeb, repair));

            list.Add((Behavior.Hunting, prey != null ? 0.35 + hungry * 1.3 + (prey.FromUser ? 0.3 : 0) : 0));
            list.Add((Behavior.Resting, (1 - N.Energy) * 0.7 + P.Laziness * 0.1 + (nest != null ? hungry * 0.3 : 0)));
            double sleep = N.Energy < 0.45 ? Math.Pow(1 - N.Energy, 1.5) * 1.3 : 0;
            if (NightTime() && N.Energy < 0.8) sleep += 0.25;
            list.Add((Behavior.Sleeping, sleep));
            list.Add((Behavior.Interacting, cursorNear && _cur.Speed / Sc < 300 && N.Trust > 0.45 ? N.Trust * P.Sociability * 0.6 : 0));
            list.Add((Behavior.Curious, DistDip(_cur.Pos) < 250 && _cur.Speed / Sc < 250 ? N.Curiosity * 0.35 * (F.CursorTolerance + 0.3) : 0));

            for (int i = 0; i < list.Count; i++)
            {
                var (b, s) = list[i];
                if (s <= 0) continue;
                int rep = _recent.Count(x => x == b);
                s *= R.Range(0.78, 1.22) * (1 - Math.Min(0.6, rep * 0.12));
                list[i] = (b, s);
            }
            return list;
        }

        private void Decide(bool force)
        {
            var scores = Score().Where(x => x.score > 0).OrderByDescending(x => x.score).ToList();
            if (scores.Count == 0) { SwitchTo(Behavior.Idle); return; }
            var pick = scores[0];
            if (scores.Count > 1 && R.Chance(0.2) && scores[1].score > scores[0].score * 0.7) pick = scores[1];
            if (!force)
            {
                if (pick.b == Current) return;
                double cur = scores.FirstOrDefault(x => x.b == Current).score;
                if (pick.score < cur * 1.3 + 0.05) return;
            }
            LastScore = pick.score;
            SwitchTo(pick.b);
        }

        public void SwitchTo(Behavior b)
        {
            _plan.Clear(); _planVer++;
            foreach (var w in W.Webs) if (w.ActiveIndex >= 0) { w.ActiveIndex = -1; w.Dirty = true; }
            ReleasePreyHold();
            Current = b; _behaviorTime = 0; _decideTimer = R.Range(2.5, 6);
            _recent.Add(b); if (_recent.Count > 6) _recent.RemoveAt(0);
            B.Mode = PoseMode.Normal; B.Excitement = 0; B.LookOffset = 0; B.JumpHeight = 0;
            BuildPlan(b);
            if (_plan.Count == 0) { Activity = "Pondering"; _plan.Add(Wait(R.Range(1.5, 3), PoseMode.Normal)); }
        }

        // ------------------------------------------------------------------ movement primitives

        private bool MoveToward(V2 target, double speedDip, double dt, double arriveDip, bool bursts)
        {
            double sc = Sc;
            V2 to = target - Pos; double dist = to.Length;
            if (dist < arriveDip * sc) return true;
            if (bursts)
            {
                _burstTimer -= dt;
                if (_burstTimer <= 0)
                {
                    _burstMoving = !_burstMoving;
                    _burstTimer = _burstMoving ? R.Range(0.7, 2.6) : R.Range(0.15, 0.7);
                }
                if (!_burstMoving) return false;
            }
            double desired = to.Angle;
            double turnRate = CurSpeed / sc > 80 ? 9 : 6;
            B.Heading = MathX.TurnToward(B.Heading, desired, turnRate * dt);
            double err = Math.Abs(MathX.WrapAngle(desired - B.Heading));
            double targetSpeed = speedDip * sc * P.SpeedFactor * B.Species.SpeedMult * (err > 1.2 ? 0.12 : 1 - err * 0.6) * Math.Min(1, dist / (16 * sc) + 0.25);
            CurSpeed = MathX.Approach(CurSpeed, targetSpeed, 600 * sc * dt);
            double step = Math.Min(CurSpeed * dt, dist);
            var dir = V2.FromAngle(B.Heading);
            Pos += dir * step;
            B.Velocity = dir * CurSpeed;
            _moved = true;
            return V2.Dist(Pos, target) < arriveDip * sc;
        }

        private Func<double, bool> Go(Func<V2> target, double speedDip, PoseMode pose = PoseMode.Normal,
                                      double arrive = 3, double timeout = 90, bool bursts = false)
        {
            double t = 0;
            return dt =>
            {
                t += dt; B.Mode = pose;
                return MoveToward(target(), speedDip, dt, arrive, bursts) || t > timeout;
            };
        }

        private Func<double, bool> Go(V2 target, double speedDip, PoseMode pose = PoseMode.Normal, double arrive = 3, double timeout = 90, bool bursts = false)
            => Go(() => target, speedDip, pose, arrive, timeout, bursts);

        private Func<double, bool> Wait(double secs, PoseMode pose, Action<double> each = null)
        {
            double t = 0;
            return dt => { t += dt; B.Mode = pose; each?.Invoke(dt); return t >= secs; };
        }

        private Func<double, bool> Look(double secs)
        {
            double t = 0, next = 0, targetH = 0;
            return dt =>
            {
                t += dt; next -= dt; B.Mode = PoseMode.Normal;
                if (next <= 0) { next = R.Range(0.6, 1.6); targetH = B.Heading + R.Range(-1.3, 1.3); }
                B.Heading = MathX.TurnToward(B.Heading, targetH, 2.6 * dt);
                B.LookOffset = Math.Sin(t * 2.2) * 0.8;
                return t >= secs;
            };
        }

        private Func<double, bool> Face(Func<V2> target, double secs, PoseMode pose)
        {
            double t = 0;
            return dt =>
            {
                t += dt; B.Mode = pose;
                B.Heading = MathX.TurnToward(B.Heading, (target() - Pos).Angle, 5 * dt);
                return t >= secs;
            };
        }

        private static Func<double, bool> Do(Action a) => dt => { a(); return true; };

        private Func<double, bool> JumpTo(Func<V2> target, double dur, Action onLand = null)
        {
            double t = 0; V2 from = default, to = default; bool init = false;
            return dt =>
            {
                if (!init)
                {
                    init = true; from = Pos; to = Monitors.ClampToWork(target(), 4);
                    B.Heading = (to - from).Angle;
                }
                t += dt / dur;
                B.Mode = PoseMode.Air;
                double k = Math.Min(1, t);
                Pos = V2.Lerp(from, to, k);
                B.JumpHeight = Math.Sin(Math.PI * k);
                B.Velocity = (to - from) / dur; CurSpeed = B.Velocity.Length; _moved = true;
                if (t >= 1)
                {
                    B.JumpHeight = 0; B.Mode = PoseMode.Normal; B.PlantAll();
                    onLand?.Invoke();
                    return true;
                }
                return false;
            };
        }
    }
}
