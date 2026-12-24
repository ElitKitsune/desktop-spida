using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using DesktopSpider.Core;
using DesktopSpider.Model;
using DesktopSpider.Platform;

namespace DesktopSpider.Sim
{
    public sealed partial class Brain
    {
        private static readonly string[] CornerNames = { "top-left", "top-right", "bottom-right", "bottom-left" };
        private static readonly Color Red = Color.FromRgb(240, 70, 60);
        private static readonly Color Pink = Color.FromRgb(255, 105, 150);
        private static readonly Color Yellow = Color.FromRgb(255, 220, 90);
        private static readonly Color White = Color.FromRgb(235, 240, 255);

        private V2 _threat; private bool _escapeJump; private bool _forceHome;
        private Prey _eating; private Web _newWeb;

        private void ReplacePlan(params Func<double, bool>[] steps)
        {
            _plan.Clear(); _planVer++;
            _plan.AddRange(steps);
        }

        private void BuildPlan(Behavior b)
        {
            var nest = W.NestWeb;
            switch (b)
            {
                case Behavior.Idle:
                    Activity = "Idling";
                    _plan.Add(Look(R.Range(2, 5)));
                    _plan.Add(Wait(R.Range(1, 3), PoseMode.Normal));
                    break;

                case Behavior.Walking:
                {
                    Activity = "Wandering";
                    var m = Monitors.At(Pos);
                    var target = Monitors.ClampToWork(Pos + V2.FromAngle(R.NextDouble() * Math.PI * 2, R.Range(150, 450) * Sc), 25);
                    if (!m.Work.Contains(target)) target = Monitors.RandomPoint(m, R, 40);
                    _plan.Add(Go(target, R.Range(40, 70), bursts: true));
                    if (R.Chance(0.4)) _plan.Add(Look(R.Range(1, 3)));
                    break;
                }

                case Behavior.Climbing: PlanClimb(); break;

                case Behavior.Exploring:
                {
                    Activity = "Exploring";
                    int n = R.Next(3, 7);
                    var here = Monitors.At(Pos);
                    for (int i = 0; i < n; i++)
                    {
                        var m = Monitors.All.Count > 1 && R.Chance(0.3) ? Monitors.All[R.Next(Monitors.All.Count)] : here;
                        _plan.Add(Go(Monitors.RandomPoint(m, R, 40), R.Range(50, 75), bursts: true, timeout: 40));
                        if (B.Species.CanCasualHop && R.Chance(0.18)) _plan.Add(JumpTo(() => Pos + V2.FromAngle(B.Heading, 45 * Sc), 0.35));
                        _plan.Add(Look(R.Range(1, 3.5)));
                    }
                    _plan.Add(Do(() =>
                    {
                        F.ExplorerDrift = Math.Clamp(F.ExplorerDrift + 0.004, -0.4, 0.4);
                        F.HomeBody = Math.Clamp(F.HomeBody - 0.002, 0, 1);
                    }));
                    break;
                }

                case Behavior.SearchingForNest: PlanSearchNest(); break;
                case Behavior.BuildingWeb: PlanBuild(); break;
                case Behavior.MaintainingWeb: PlanRepair(); break;
                case Behavior.Hunting: PlanHunt(); break;

                case Behavior.Resting:
                    if (nest != null && (_forceHome || N.Hunger > 0.5 || R.Chance(F.HomeBody)))
                    {
                        Activity = _forceHome ? "Heading home" : "Heading to its web";
                        _plan.Add(Go(nest.Hub, _forceHome ? 80 : 55, arrive: 2));
                        _plan.Add(Do(() => Activity = N.Hunger > 0.5 ? "Lurking in the web, waiting for prey" : "Resting in its web"));
                    }
                    else _plan.Add(Do(() => Activity = "Resting"));
                    _forceHome = false;
                    _plan.Add(Wait(R.Range(8, 25), PoseMode.Normal));
                    break;

                case Behavior.Sleeping:
                    Activity = nest != null ? "Going home to sleep" : "Getting sleepy";
                    if (nest != null) _plan.Add(Go(nest.Hub, 50, arrive: 2));
                    _plan.Add(Do(() =>
                    {
                        Activity = nest != null ? "Sleeping in its web" : "Sleeping";
                        D.Stats.Naps++; W.Event($"{D.Name} fell asleep.");
                    }));
                    _plan.Add(dt =>
                    {
                        B.Mode = PoseMode.Sleep;
                        _zzTimer -= dt;
                        if (_zzTimer <= 0) { _zzTimer = R.Range(2, 3.5); B.Emote("z", White, R.Range(10, 14)); }
                        bool done = N.Energy >= 0.985 || (!NightTime() && N.Energy > 0.93) || N.Hunger > 0.95;
                        if (done) W.Event($"{D.Name} woke up.");
                        return done;
                    });
                    break;

                case Behavior.Curious:
                    Activity = "Curious about the cursor";
                    _plan.Add(Do(() => B.Emote("?", Yellow)));
                    _plan.Add(Face(() => _cur.Pos, R.Range(1.5, 3), PoseMode.Rear));
                    if (N.Trust > 0.5)
                    {
                        _plan.Add(Go(() => CursorApproachPoint(70), 30, PoseMode.Normal, 4, 6));
                        _plan.Add(Face(() => _cur.Pos, R.Range(1, 2), PoseMode.Rear));
                    }
                    break;

                case Behavior.Interacting:
                    Activity = "Saying hello";
                    _plan.Add(Go(() => CursorApproachPoint(55), 55, PoseMode.Normal, 5, 10));
                    _plan.Add(Do(() => B.Emote("♪", Yellow)));
                    _plan.Add(Face(() => _cur.Pos, R.Range(2, 3.5), PoseMode.Rear));
                    _plan.Add(Do(() => N.Trust += 0.004));
                    break;

                case Behavior.Escaping: PlanEscape(); break;
            }
        }

        private V2 CursorApproachPoint(double stopDip)
        {
            var d = _cur.Pos - Pos;
            double len = d.Length, stop = stopDip * Sc;
            if (len <= stop) return Pos;
            return Monitors.ClampToWork(Pos + d.Normalized * (len - stop), 10);
        }

        // ------------------------------------------------------------------ climbing

        private void PlanClimb()
        {
            Activity = "Climbing along the edge";
            var m = Monitors.At(Pos);
            var r = m.Work.Inflate(-9 * m.Scale);
            double[] dists = { Pos.X - r.X, Pos.Y - r.Y, r.Right - Pos.X, r.Bottom - Pos.Y }; // 0 left, 1 top, 2 right, 3 bottom
            int edge = Array.IndexOf(dists, dists.Min());
            V2 p0 = EdgePoint(r, edge, edge % 2 == 0 ? (Pos.Y - r.Y) / r.H : (Pos.X - r.X) / r.W);
            _plan.Add(Go(p0, 60));
            int legs = R.Next(1, 4);
            for (int i = 0; i < legs; i++)
            {
                if (R.Chance(0.45))
                {
                    bool toEnd = R.Chance(0.5);
                    _plan.Add(Go(EdgePoint(r, edge, toEnd ? 1 : 0), R.Range(40, 60), PoseMode.Climb));
                    // corner reached: continue on the adjacent edge
                    edge = toEnd ? (edge + 1) % 4 : (edge + 3) % 4;
                }
                else _plan.Add(Go(EdgePoint(r, edge, R.NextDouble()), R.Range(40, 60), PoseMode.Climb));
                if (R.Chance(0.35)) _plan.Add(Look(R.Range(0.8, 2)));
            }
        }

        /// <summary>Point along an edge; t=0 start, t=1 end (edges go clockwise around the rect).</summary>
        private static V2 EdgePoint(RectD r, int edge, double t)
        {
            t = MathX.Clamp01(t);
            switch (edge)
            {
                case 0: return new V2(r.X, r.Bottom - t * r.H);      // left, bottom->top
                case 1: return new V2(r.X + t * r.W, r.Y);           // top, left->right
                case 2: return new V2(r.Right, r.Y + t * r.H);       // right, top->bottom
                default: return new V2(r.Right - t * r.W, r.Bottom); // bottom, right->left
            }
        }

        // ------------------------------------------------------------------ nest search & colony attachment

        private void PlanSearchNest()
        {
            // If we already have a nest web, attach the NEXT web directly onto an existing web's rim!
            if (W.NestWeb != null)
            {
                var attachOptions = W.FindAttachmentCandidates();
                if (attachOptions.Count > 0)
                {
                    var pick = attachOptions[R.Next(attachOptions.Count)];
                    var pRim = pick.parent.GetRim();
                    V2 weldJunction = pick.side == 1 ? pRim[0] : pRim[pRim.Count - 1];
                    Activity = "Attaching a new web to its existing web";
                    _plan.Add(Go(weldJunction, R.Range(65, 88), PoseMode.Normal, 4, 45));
                    _plan.Add(Do(() => Activity = "Inspecting existing silk rim to weld onto"));
                    _plan.Add(Look(R.Range(1.2, 2.5)));
                    _plan.Add(Do(() =>
                    {
                        if (!W.Webs.Contains(pick.parent) || pick.parent.Collapsed) return;
                        _newWeb = Web.CreateAttached(pick.monitor, pick.parent, pick.side, R);
                        if (_newWeb == null) return;
                        W.AddWeb(_newWeb);
                        W.Event($"{D.Name} latched onto its existing web to weave a connected wing.");
                        B.Emote("!", Yellow);
                    }));
                    _plan.Add(Go(() => _newWeb?.Corner ?? Pos, 55, PoseMode.Climb, 3));
                    return;
                }
            }

            bool outpost = W.NestWeb != null;
            Activity = outpost ? "Scouting new corner" : "Searching for a nest site";
            var cands = new List<(MonitorInfo m, int c, double s)>();
            foreach (var m in Monitors.All)
            {
                double diag = Math.Sqrt(m.Work.W * m.Work.W + m.Work.H * m.Work.H);
                for (int c = 0; c < 4; c++)
                {
                    var cp = Web.CornerPoint(m, c, 0);
                    if (W.Webs.Any(w => !w.Collapsed && (V2.Dist(w.Corner, cp) < 60 * m.Scale || w.Contains(cp, 140 * m.Scale)))) continue;
                    double s = R.Range(0, 0.5) + (c == P.PreferredCorner ? 0.3 : 0) + F.CornerAffinity[c] * 0.4
                               - V2.Dist(Pos, cp) / diag * 0.35 + (m.Primary ? 0.08 : 0) + (c == 1 ? -0.12 : 0);
                    if (outpost && W.NestWeb.Data.Monitor == m.Name) s += 0.1;
                    cands.Add((m, c, s));
                }
            }
            if (cands.Count == 0) return;
            var top = cands.OrderByDescending(x => x.s).Take(R.Chance(0.4) ? 2 : 1).ToList();
            var inspected = new double[top.Count];
            for (int i = 0; i < top.Count; i++)
            {
                int idx = i; var cand = top[i];
                var look = Web.CornerPoint(cand.m, cand.c, 0) + Web.Inward(cand.c) * (30 * cand.m.Scale);
                _plan.Add(Go(look, R.Range(70, 95), bursts: true, timeout: 50));
                _plan.Add(Do(() => Activity = $"Inspecting the {CornerNames[cand.c]} corner"));
                _plan.Add(Look(R.Range(1.5, 3)));
                _plan.Add(Do(() => inspected[idx] = cand.s + R.Range(-0.15, 0.15)));
            }
            _plan.Add(Do(() =>
            {
                int best = Array.IndexOf(inspected, inspected.Max());
                var ch = top[best];
                double radius = R.Range(75, 105) * (outpost ? 0.85 : 1);
                _newWeb = Web.Create(ch.m, ch.c, radius, R);
                W.AddWeb(_newWeb);
                if (!outpost) D.NestWebId = _newWeb.Data.Id;
                string mon = Monitors.All.Count > 1 ? (ch.m.Primary ? " of the main screen" : " of another screen") : "";
                W.Event($"{D.Name} chose the {CornerNames[ch.c]} corner{mon} for {(outpost ? "a new web" : "its nest")}.");
                B.Emote("!", Yellow);
            }));
            _plan.Add(Go(() => _newWeb?.Corner ?? Pos, 55, arrive: 3));
        }

        // ------------------------------------------------------------------ web building / repair

        private Func<double, bool> SpinStrand(Web w, bool repair)
        {
            int idx = -1, phase = 0;
            int cableGroup = 0;
            List<int> groupIndices = null;
            V2 cableStart = default, cableEnd = default;
            double stuckT = 0;

            return dt =>
            {
                if (!W.Webs.Contains(w)) return true;
                if (idx < 0 || idx >= w.Data.Strands.Count)
                {
                    idx = repair ? w.NearestDamaged(Pos) : w.NextUnbuilt();
                    if (idx < 0) return true;
                    phase = 0;
                    stuckT = 0;
                    var first = w.Data.Strands[idx];
                    cableGroup = !repair ? first.CableGroup : 0;
                    if (cableGroup > 0)
                    {
                        groupIndices = new List<int>();
                        for (int i = idx; i < w.Data.Strands.Count; i++)
                            if (w.Data.Strands[i].CableGroup == cableGroup && !w.Data.Strands[i].Built)
                                groupIndices.Add(i);
                        cableStart = Web.Start(w.Data.Strands[groupIndices[0]]);
                        cableEnd = Web.End(w.Data.Strands[groupIndices[groupIndices.Count - 1]]);
                    }
                    else groupIndices = null;
                }
                stuckT += dt;

                // Atomic edge-to-edge cable: spider hugs the screen borders (wallA -> Corner -> wallB)
                // trailing silk from wallA to its spinnerets, then pins taut at wallB! Never flies into empty air.
                if (cableGroup > 0 && groupIndices != null)
                {
                    Activity = $"Anchoring border cable ({w.Completion:P0})";
                    if (phase == 0)
                    {
                        B.Mode = PoseMode.Climb;
                        if (MoveToward(cableStart, 65, dt, 2.5, false) || stuckT > 14) { phase = 1; stuckT = 0; }
                        return false;
                    }
                    if (phase == 1)
                    {
                        // Attach silk to Wall A and hug border into the corner
                        B.Mode = PoseMode.Climb;
                        bool atCorner = MoveToward(w.Corner, 44, dt, 3.0, false) || stuckT > 14;
                        w.ActiveIndex = idx; w.ActiveAnchor = cableStart; w.ActivePoint = Pos; w.Dirty = true;
                        if (atCorner) { phase = 2; stuckT = 0; }
                        return false;
                    }
                    // Phase 2: Hug adjacent border from corner out to Wall B, pulling the silk across
                    B.Mode = PoseMode.Climb;
                    bool atEnd = MoveToward(cableEnd, 44, dt, 3.0, false) || stuckT > 14;
                    w.ActiveIndex = idx; w.ActiveAnchor = cableStart; w.ActivePoint = Pos; w.Dirty = true;
                    if (!atEnd) return false;
                    foreach (int gi in groupIndices)
                    {
                        w.Data.Strands[gi].Built = true;
                        D.Stats.StrandsSpun++;
                    }
                    w.ActiveIndex = -1; w.Dirty = true;
                    N.Energy -= 0.0025;
                    return true;
                }

                // Normal strand (both endpoints already anchored on borders or existing built cables)
                var s = w.Data.Strands[idx];
                V2 a = Web.Start(s), b = Web.End(s);
                if (repair && V2.Dist(Pos, b) < V2.Dist(Pos, a)) { var t = a; a = b; b = t; }
                Activity = repair ? $"Repairing its web ({w.DamagedCount} broken)" : $"Spinning silk ({w.Completion:P0})";
                if (phase == 0)
                {
                    B.Mode = PoseMode.Normal;
                    if (MoveToward(a, 58, dt, 2.5, false) || stuckT > 12) { phase = 1; stuckT = 0; }
                    return false;
                }
                B.Mode = PoseMode.Spin;
                bool arrived = MoveToward(b, repair ? 34 : 30, dt, 2.2, false) || stuckT > 12;
                if (!repair) { w.ActiveIndex = idx; w.ActiveAnchor = a; w.ActivePoint = Pos; w.Dirty = true; }
                if (!arrived) return false;
                if (repair) { s.Damaged = false; D.Stats.Repairs++; }
                else { s.Built = true; D.Stats.StrandsSpun++; }
                w.ActiveIndex = -1; w.Dirty = true;
                N.Energy -= 0.0015;
                return true;
            };
        }

        private void PlanBuild()
        {
            var nest = W.NestWeb;
            var w = W.Webs.FirstOrDefault(x => x == nest && !x.Complete && !x.Collapsed)
                 ?? W.Webs.FirstOrDefault(x => !x.Complete && !x.Collapsed);
            if (w == null)
            {
                // All current webs are complete — expand colony by welding a new web onto an existing web!
                if (W.CanAttachAnotherWeb()) { SwitchTo(Behavior.SearchingForNest); }
                return;
            }
            if (w.BuiltCount == 0) W.Event($"{D.Name} started spinning {(w.IsAttached ? "a connected web" : "a new web")}.");
            int count = (int)(R.Range(14, 42) * (0.5 + N.Energy));
            for (int i = 0; i < count; i++) _plan.Add(SpinStrand(w, false));
            _plan.Add(Do(() =>
            {
                if (w.Complete && !w.Collapsed && W.Webs.Contains(w))
                {
                    D.Stats.WebsBuilt++; N.Comfort = MathX.Clamp01(N.Comfort + 0.1);
                    W.Event($"{D.Name} finished its {(w.IsAttached ? "connected web!" : "web!")}"); B.Emote("✓", White);
                }
            }));
            _plan.Add(Go(() => w.Hub, 50, arrive: 2));
            _plan.Add(Wait(R.Range(2, 5), PoseMode.Normal));
        }

        private void PlanRepair()
        {
            var w = W.Webs.Where(x => !x.Collapsed && x.DamagedCount > 0).OrderByDescending(x => x.DamagedCount).FirstOrDefault();
            if (w == null) return;
            Activity = "Repairing its torn web";
            int n = Math.Min(w.DamagedCount, 20);
            for (int i = 0; i < n; i++) _plan.Add(SpinStrand(w, true));
            _plan.Add(Do(() => { if (!w.Collapsed && w.DamagedCount == 0) W.Event($"{D.Name} finished repairing its web."); }));
        }

        // ------------------------------------------------------------------ hunting

        private Prey FindPrey()
        {
            Prey best = null; double bs = double.MaxValue;
            foreach (var p in W.Prey)
            {
                if (p.State == PreyState.Gone) continue;
                double d = DistDip(p.Pos);
                if (p.State == PreyState.Flying && d > 450) continue;
                double s = d - (p.State == PreyState.Dazed ? 300 : 0) - (p.State == PreyState.Stuck ? 200 : 0);
                if (s < bs) { bs = s; best = p; }
            }
            return best;
        }

        private void ReleasePreyHold()
        {
            if (_eating != null && _eating.State != PreyState.Gone && _eating.Wrap < 1) _eating.Wrap = 0;
            _eating = null;
        }

        private void PlanHunt()
        {
            var prey = FindPrey();
            if (prey == null) return;
            Activity = prey.FromUser ? "Going for the treat" : prey.State == PreyState.Flying ? "Hunting a fly" : "Fetching a trapped fly";
            int tries = 0; double t = 0, cd = 0, jt = 0; bool jumping = false; V2 jf = default, jto = default;
            _plan.Add(dt =>
            {
                t += dt; cd -= dt; B.Excitement = 1;
                if (jumping)
                {
                    jt += dt / 0.32; double k = Math.Min(1, jt);
                    Pos = V2.Lerp(jf, jto, k); B.JumpHeight = Math.Sin(Math.PI * k); B.Mode = PoseMode.Air;
                    B.Velocity = (jto - jf) / 0.32; CurSpeed = B.Velocity.Length; _moved = true;
                    if (jt >= 1)
                    {
                        jumping = false; B.JumpHeight = 0; B.Mode = PoseMode.Normal; B.PlantAll(); cd = 1.2; tries++;
                        if (prey.State == PreyState.Flying && V2.Dist(Pos, prey.Pos) < 20 * Sc && R.Chance(0.45 + P.Boldness * 0.3))
                        { prey.State = PreyState.Dazed; prey.Life = 999; B.Emote("!", Yellow); }
                        else if (prey.State == PreyState.Flying) B.Emote("?", Yellow);
                    }
                    return false;
                }
                if (prey.State == PreyState.Gone || t > 35 || tries >= 4) return true;
                if (prey.State != PreyState.Flying) { B.Mode = PoseMode.Normal; return MoveToward(prey.Pos, 80, dt, 10, false); }
                double d = DistDip(prey.Pos);
                if (d < 80 && cd <= 0)
                {
                    jumping = true; jt = 0; jf = Pos; jto = Monitors.ClampToWork(prey.Pos + prey.Vel * 0.25, 4);
                    B.Heading = (jto - jf).Angle;
                    return false;
                }
                B.Mode = PoseMode.Normal;
                MoveToward(prey.Pos, 100, dt, 6, false);
                return false;
            });
            double eatT = 0;
            _plan.Add(dt =>
            {
                if (prey.State == PreyState.Gone || prey.State == PreyState.Flying || DistDip(prey.Pos) > 20) return true;
                _eating = prey;
                B.Mode = PoseMode.Eat; B.Excitement = 0.5;
                B.Heading = MathX.TurnToward(B.Heading, (prey.Pos - Pos).Angle, 4 * dt);
                prey.Pos = V2.Lerp(prey.Pos, Pos + V2.FromAngle(B.Heading, 13 * Sc), Math.Min(1, dt * 8));
                if (prey.Wrap < 1) { prey.Wrap = Math.Min(1, prey.Wrap + dt / 2.5); Activity = "Wrapping its prey in silk"; return false; }
                Activity = "Eating"; eatT += dt;
                if (eatT < 4) return false;
                prey.State = PreyState.Gone; prey.StuckIn = null; _eating = null;
                N.Hunger = MathX.Clamp01(N.Hunger - 0.45); N.Energy = MathX.Clamp01(N.Energy + 0.05);
                N.Comfort = MathX.Clamp01(N.Comfort + 0.05);
                D.Stats.PreyCaught++;
                if (prey.FromUser)
                {
                    D.Stats.TimesFed++; N.Trust += 0.05 * (1.2 - N.Trust);
                    B.Emote("♥", Pink); W.Event($"{D.Name} ate the fly you gave it.");
                }
                else { B.Emote("♪", Yellow); W.Event($"{D.Name} caught and ate a fly."); }
                return true;
            });
        }

        // ------------------------------------------------------------------ escaping / cursor

        private void PlanEscape()
        {
            Activity = "Escaping!";
            B.Emote("!", Red, 15);
            var away = Pos - _threat;
            away = away.LengthSq < 1 ? V2.FromAngle(R.NextDouble() * Math.PI * 2) : away.Normalized;
            var nest = W.NestWeb;
            V2 target = nest != null && V2.Dot((nest.Hub - Pos).Normalized, away) > 0.2 && DistDip(nest.Hub) < 900
                ? nest.Hub
                : Monitors.ClampToWork(Pos + away * (R.Range(180, 320) * Sc), 20);
            if (_escapeJump) _plan.Add(JumpTo(() => Monitors.ClampToWork(Pos + away * (55 * Sc), 10), 0.3));
            _plan.Add(Go(target, 160 + P.Boldness * 40, PoseMode.Normal, 6, 8));
            _plan.Add(Do(() => Activity = "Hiding, frozen still"));
            _plan.Add(Wait(R.Range(1.5, 4), PoseMode.Normal));
            _escapeJump = false;
        }

        private void CursorReactions(double dt)
        {
            double d = DistDip(_cur.Pos), v = _cur.Speed / Sc;
            bool approaching = V2.Dot(_cur.Vel, Pos - _cur.Pos) > 0;
            if (Current == Behavior.Escaping) return;
            if (Current == Behavior.Sleeping)
            {
                if (d < 45 && v > 700 && _reactCd <= 0)
                {
                    _reactCd = 5; N.Trust -= 0.01; _annoyance += 0.1;
                    W.Event($"{D.Name} was startled awake.");
                    if (R.Chance(0.5)) { _threat = _cur.Pos; SwitchTo(Behavior.Escaping); } else SwitchTo(Behavior.Curious);
                }
                return;
            }
            if (_reactCd > 0) return;
            if (d < 120 && v > 900 && approaching)
            {
                _reactCd = R.Range(3, 6);
                double fear = (1 - N.Trust) * (1 - F.CursorTolerance) * (1.25 - P.Boldness);
                F.CursorTolerance = Math.Min(1, F.CursorTolerance + 0.004);
                if (R.NextDouble() < fear * 1.4)
                {
                    N.Trust -= 0.008; _annoyance += 0.04; _threat = _cur.Pos; _escapeJump = d < 55;
                    var nest = W.NestWeb;
                    if (nest != null && DistDip(nest.Hub) > 600)
                    {
                        F.HomeBody = Math.Min(1, F.HomeBody + 0.005);
                        F.ExplorerDrift = Math.Max(-0.4, F.ExplorerDrift - 0.005);
                    }
                    SwitchTo(Behavior.Escaping);
                }
                else if (Interruptible) SwitchTo(Behavior.Curious);
                else B.Emote("!", Yellow);
                return;
            }
            if (d < 170 && v < 220 && Interruptible && Current != Behavior.Curious && Current != Behavior.Interacting
                && R.Chance(dt * (0.25 * N.Curiosity + 0.2 * N.Trust)))
            {
                _reactCd = R.Range(6, 12);
                SwitchTo(N.Trust > 0.55 && R.Chance(P.Sociability) ? Behavior.Interacting : Behavior.Curious);
            }
        }

        // ------------------------------------------------------------------ user interaction

        public void BeginHold()
        {
            SwitchTo(Behavior.Interacting);
            ReplacePlan();
            Held = true; _heldTime = 0; _heldShake = 0;
            B.Mode = PoseMode.Held; Activity = "Being carried";
            D.Stats.TimesPickedUp++;
            B.Emote("!", Yellow);
        }

        private void UpdateHeld(double dt)
        {
            _heldTime += dt;
            if (_cur.Speed / Sc > 2500) _heldShake += dt;
            Pos = _cur.Pos + new V2(0, 13 * Sc);
            B.Heading = MathX.TurnToward(B.Heading, -Math.PI / 2, 6 * dt);
            B.Mode = PoseMode.Held; B.Scale = Sc;
            CurSpeed = 0; B.Velocity = V2.Zero;
        }

        private Func<double, bool> Drop()
        {
            double t = 0;
            return dt =>
            {
                t += dt / 0.25; B.Mode = PoseMode.Air; B.JumpHeight = Math.Max(0, 0.6 * (1 - t));
                if (t < 1) return false;
                B.JumpHeight = 0; B.Mode = PoseMode.Normal; B.PlantAll(); return true;
            };
        }

        public void EndHold()
        {
            if (!Held) return;
            Held = false;
            Pos = Monitors.ClampToWork(Pos, 4);
            bool rough = _heldShake > 0.3 || _heldTime > 10;
            if (rough)
            {
                N.Trust -= 0.03; F.LikesHandling = Math.Max(0, F.LikesHandling - 0.03); _annoyance += 0.1;
                W.Event($"{D.Name} did not enjoy being carried around.");
                _threat = _cur.Pos; _escapeJump = false;
                SwitchTo(Behavior.Escaping);
                _plan.Insert(0, Drop());
                return;
            }
            F.LikesHandling = Math.Min(1, F.LikesHandling + 0.015 * (N.Trust + 0.2));
            if (F.LikesHandling > 0.45 || N.Trust > 0.6)
            {
                N.Trust += 0.01; B.Emote("♥", Pink);
                Activity = "Enjoyed the ride";
                ReplacePlan(Drop(), Wait(1.5, PoseMode.Happy));
            }
            else
            {
                _threat = _cur.Pos; _escapeJump = false;
                SwitchTo(Behavior.Escaping);
                _plan.Insert(0, Drop());
            }
        }

        public void OnPetted()
        {
            if (Held) return;
            D.Stats.TimesPetted++;
            if (Current == Behavior.Sleeping)
            {
                B.Emote("!", Yellow); N.Trust -= 0.005; _annoyance += 0.05;
                W.Event($"{D.Name} was woken up by petting.");
                SwitchTo(Behavior.Idle);
                return;
            }
            _petsRecent += 1;
            if (_petsRecent > 5)
            {
                B.Emote("!", Red); F.LikesPetting = Math.Max(0, F.LikesPetting - 0.01);
                _annoyance += 0.05; N.Trust -= 0.004;
                return;
            }
            double joy = 0.4 + F.LikesPetting * 0.6 + N.Trust * 0.2;
            N.Trust += 0.02 * joy; F.LikesPetting = Math.Min(1, F.LikesPetting + 0.008 * N.Trust);
            N.Comfort = MathX.Clamp01(N.Comfort + 0.03);
            B.Emote("♥", Pink);
            if (Interruptible || Current == Behavior.Resting)
            {
                SwitchTo(Behavior.Interacting);
                Activity = "Enjoying being petted";
                ReplacePlan(Wait(R.Range(1.5, 2.5), PoseMode.Happy), Face(() => _cur.Pos, 1.2, PoseMode.Rear));
            }
        }

        public void OnFed()
        {
            if (Held) return;
            if (Current == Behavior.Sleeping && N.Hunger < 0.6) return;
            B.Emote("?", Yellow);
            if (Current != Behavior.Hunting) SwitchTo(Behavior.Hunting);
        }

        public void CallHome()
        {
            if (Held || W.NestWeb == null) return;
            _forceHome = true;
            SwitchTo(Behavior.Resting);
        }

        public void OnWebTorn(Web w, bool collapsed, V2 tearPos)
        {
            if (Held) return;
            bool inside = V2.Dist(Pos, w.Hub) < w.Radius * 1.4 || w.Contains(Pos, 24 * Sc);
            N.Comfort = MathX.Clamp01(N.Comfort - (collapsed ? 0.14 : 0.03));
            if (collapsed)
            {
                N.Trust = MathX.Clamp01(N.Trust - 0.03);
                _annoyance += 0.12;
                B.Emote("!", Red, 16);
                if (inside || Current == Behavior.Sleeping || Current == Behavior.BuildingWeb || Current == Behavior.MaintainingWeb)
                {
                    _threat = tearPos;
                    _escapeJump = inside;
                    SwitchTo(Behavior.Escaping);
                }
            }
            else if (inside || Current == Behavior.Sleeping || Current == Behavior.Resting)
            {
                if (_reactCd <= 0)
                {
                    _reactCd = 2.0;
                    B.Emote("!", Red, 14);
                }
                if (Current == Behavior.Sleeping)
                {
                    _threat = tearPos;
                    SwitchTo(Behavior.Escaping);
                }
            }
        }

        public void ForceBehavior(Behavior b)
        {
            if (Held) return;
            SwitchTo(b);
        }
    }
}
