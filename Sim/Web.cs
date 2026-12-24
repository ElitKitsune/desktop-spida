using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using DesktopSpider.Core;
using DesktopSpider.Model;
using DesktopSpider.Platform;

namespace DesktopSpider.Sim
{
    /// <summary>
    /// 3D corner-anchored and colony-linked spiderweb with interactive cursor physics:
    /// - Primary corner webs anchor strictly to two perpendicular monitor borders.
    /// - Secondary/colony webs physically grab and weld onto an existing web's outer rim + monitor border.
    /// - Users can gently brush webs to make them wobble elastically, or swipe/drag through them to
    ///   slice strands into dangling fluttering shreds or shatter the entire web.
    /// </summary>
    public sealed class Web
    {
        private sealed class SilkShred
        {
            public V2 Pos, Vel, Dir;
            public double Len, Life, MaxLife, Phase;
        }

        public readonly WebData Data;
        public OverlayWindow Window;
        public int ActiveIndex = -1;
        public V2 ActiveAnchor;
        public V2 ActivePoint;
        public bool Dirty = true;
        public bool Collapsed { get; private set; }
        public double Wobble { get; private set; }
        public V2 WobbleOrigin;

        private readonly List<SilkShred> _shreds = new List<SilkShred>();
        private double _animTime;
        public const int MaxLevel = 3;

        public Web(WebData d) { Data = d; }

        public V2 Hub => new V2(Data.HubX, Data.HubY);
        public V2 Corner => new V2(Data.CornerX, Data.CornerY);
        public double Radius => Data.Radius;
        public int Total => Data.Strands.Count;
        public bool IsAttached => !string.IsNullOrEmpty(Data.ParentWebId);
        public bool HasActiveAnimation => Wobble > 0.015 || _shreds.Count > 0 || Collapsed;
        public bool ReadyToRemove => Collapsed && _shreds.Count == 0;

        public int BuiltCount { get { int n = 0; foreach (var s in Data.Strands) if (s.Built) n++; return n; } }
        public int DamagedCount { get { int n = 0; foreach (var s in Data.Strands) if (s.Built && s.Damaged) n++; return n; } }
        public int IntactCount { get { int n = 0; foreach (var s in Data.Strands) if (s.Built && !s.Damaged) n++; return n; } }
        public double Completion => Total == 0 ? 0 : (double)BuiltCount / Total;
        public bool Complete => BuiltCount == Total;

        public double Integrity
        {
            get
            {
                if (Total == 0 || Collapsed) return 0;
                return (double)IntactCount / Total;
            }
        }

        public List<V2> GetRim()
        {
            var list = new List<V2>();
            int n = Math.Min(Data.RimX?.Count ?? 0, Data.RimY?.Count ?? 0);
            for (int i = 0; i < n; i++) list.Add(new V2(Data.RimX[i], Data.RimY[i]));
            return list;
        }

        public bool Contains(V2 p, double extra = 0)
        {
            if (Collapsed) return false;
            var (x, y, w, h) = PixelBounds();
            return p.X >= x - extra && p.X <= x + w + extra && p.Y >= y - extra && p.Y <= y + h + extra;
        }

        public int NextUnbuilt()
        {
            for (int i = 0; i < Data.Strands.Count; i++) if (!Data.Strands[i].Built) return i;
            return -1;
        }

        public int NearestDamaged(V2 from)
        {
            int best = -1; double bd = double.MaxValue;
            for (int i = 0; i < Data.Strands.Count; i++)
            {
                var s = Data.Strands[i];
                if (!s.Built || !s.Damaged) continue;
                double d = V2.Dist(from, new V2((s.X1 + s.X2) / 2, (s.Y1 + s.Y2) / 2));
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        public static V2 Start(StrandData s) => new V2(s.X1, s.Y1);
        public static V2 End(StrandData s) => new V2(s.X2, s.Y2);

        // ------------------------------------------------------------------ interactive tearing & physics

        public void UpdateVisual(double dt)
        {
            if (!HasActiveAnimation) return;
            _animTime += dt;
            if (Wobble > 0)
            {
                Wobble = Math.Max(0, Wobble - dt * 1.45);
                Dirty = true;
            }
            if (_shreds.Count > 0)
            {
                double sc = Data.Scale;
                for (int i = _shreds.Count - 1; i >= 0; i--)
                {
                    var sh = _shreds[i];
                    sh.Life -= dt;
                    if (sh.Life <= 0) { _shreds.RemoveAt(i); continue; }
                    sh.Vel.Y += 28 * sc * dt;
                    sh.Vel *= Math.Pow(0.28, dt);
                    sh.Pos += (sh.Vel + new V2(Math.Sin(_animTime * 6 + sh.Phase) * 14 * sc, 0)) * dt;
                }
                Dirty = true;
            }
        }

        private static bool SegmentsClose(V2 a1, V2 a2, V2 b1, V2 b2, double tol)
        {
            // Fast bounding-box reject
            if (Math.Max(a1.X, a2.X) + tol < Math.Min(b1.X, b2.X)) return false;
            if (Math.Max(b1.X, b2.X) + tol < Math.Min(a1.X, a2.X)) return false;
            if (Math.Max(a1.Y, a2.Y) + tol < Math.Min(b1.Y, b2.Y)) return false;
            if (Math.Max(b1.Y, b2.Y) + tol < Math.Min(a1.Y, a2.Y)) return false;

            if (SegmentsIntersect(a1, a2, b1, b2)) return true;
            if (MathX.SegDist(a1, b1, b2) <= tol) return true;
            if (MathX.SegDist(a2, b1, b2) <= tol) return true;
            if (MathX.SegDist(b1, a1, a2) <= tol) return true;
            if (MathX.SegDist(b2, a1, a2) <= tol) return true;
            return false;
        }

        private static bool SegmentsIntersect(V2 p1, V2 p2, V2 p3, V2 p4)
        {
            static double Cross(V2 o, V2 a, V2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
            double d1 = Cross(p3, p4, p1), d2 = Cross(p3, p4, p2);
            double d3 = Cross(p1, p2, p3), d4 = Cross(p1, p2, p4);
            return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
        }

        /// <summary>
        /// Processes cursor brush / swipe / drag over this web.
        /// Returns (tornCount, collapsedNow).
        /// </summary>
        public (int torn, bool collapsedNow) InteractWithCursor(V2 prevPos, V2 curPos, V2 cursorVel, bool tearing, Random rng)
        {
            if (Collapsed || BuiltCount == 0) return (0, false);
            double sc = Data.Scale;
            double tol = (tearing ? 7.5 : 5.0) * sc;
            if (!Contains(curPos, tol * 3) && !Contains(prevPos, tol * 3)) return (0, false);

            int torn = 0;
            bool touched = false;
            V2 impulse = cursorVel.Length > 1 ? cursorVel.Normalized * Math.Min(90 * sc, cursorVel.Length * 0.08) : V2.Zero;

            for (int i = 0; i < Data.Strands.Count; i++)
            {
                var s = Data.Strands[i];
                if (!s.Built || s.Damaged) continue;
                var a = Start(s); var b = End(s);
                if (!SegmentsClose(prevPos, curPos, a, b, tol)) continue;

                touched = true;
                if (!tearing) continue;

                s.Damaged = true;
                torn++;
                SpawnShreds(a, b, impulse, rng, 2);
            }

            if (touched && !tearing)
            {
                if (Wobble < 0.55) { Wobble = 0.55; WobbleOrigin = curPos; Dirty = true; }
                return (0, false);
            }

            if (torn == 0) return (0, false);

            Wobble = 1.0;
            WobbleOrigin = curPos;
            Dirty = true;

            // Check if enough structural integrity was destroyed to collapse the entire web
            int built = BuiltCount;
            int intact = IntactCount;
            int builtMain = 0, intactMain = 0;
            foreach (var s in Data.Strands)
            {
                if (!s.Built || s.DepthLayer != 2) continue;
                builtMain++;
                if (!s.Damaged) intactMain++;
            }

            bool collapse = (built >= 5 && intact <= Math.Max(1, (int)(built * 0.28)))
                         || (builtMain >= 3 && intactMain == 0);
            if (collapse)
            {
                TriggerCollapse(impulse, rng);
                return (torn, true);
            }

            return (torn, false);
        }

        public void TriggerCollapse(V2 impulse, Random rng)
        {
            if (Collapsed) return;
            Collapsed = true;
            ActiveIndex = -1;
            int budget = 34;
            foreach (var s in Data.Strands)
            {
                if (!s.Built) continue;
                s.Damaged = true;
                if (budget-- > 0) SpawnShreds(Start(s), End(s), impulse, rng, 1);
            }
            Wobble = 1.0;
            Dirty = true;
        }

        private void SpawnShreds(V2 a, V2 b, V2 impulse, Random rng, int count)
        {
            double sc = Data.Scale;
            var dir = (b - a).Normalized;
            double len = Math.Clamp(V2.Dist(a, b) * 0.35, 6 * sc, 20 * sc);
            for (int k = 0; k < count; k++)
            {
                if (_shreds.Count >= 90) _shreds.RemoveAt(0);
                double t = rng.Range(0.2, 0.8);
                _shreds.Add(new SilkShred
                {
                    Pos = V2.Lerp(a, b, t),
                    Vel = impulse * rng.Range(0.4, 1.1) + new V2(rng.Range(-32, 32) * sc, rng.Range(-22, 18) * sc),
                    Dir = dir.Rotate(rng.Range(-0.8, 0.8)),
                    Len = len * rng.Range(0.7, 1.2),
                    Life = rng.Range(0.9, 1.6),
                    MaxLife = 1.6,
                    Phase = rng.Range(0, Math.PI * 2)
                });
            }
        }

        // ------------------------------------------------------------------ 3D corner-anchored geometry

        public static V2 CornerPoint(MonitorInfo m, int corner, double inset)
        {
            var w = m.Work;
            switch (corner)
            {
                case 0: return new V2(w.X + inset, w.Y + inset);
                case 1: return new V2(w.Right - inset, w.Y + inset);
                case 2: return new V2(w.Right - inset, w.Bottom - inset);
                default: return new V2(w.X + inset, w.Bottom - inset);
            }
        }

        public static V2 Inward(int corner)
        {
            switch (corner)
            {
                case 0: return new V2(1, 1);
                case 1: return new V2(-1, 1);
                case 2: return new V2(-1, -1);
                default: return new V2(1, -1);
            }
        }

        private static V2 QuadBezier(V2 p0, V2 p1, V2 p2, double t)
        {
            double u = 1 - t;
            return p0 * (u * u) + p1 * (2 * u * t) + p2 * (t * t);
        }

        /// <summary>Creates a primary 3D corner web anchored strictly to two perpendicular monitor borders.</summary>
        public static Web Create(MonitorInfo m, int corner, double radiusDip, Random rng)
        {
            double sc = m.Scale;
            double span = Math.Clamp(radiusDip * 1.45, 110, 175) * sc;
            var c = CornerPoint(m, corner, 1 * sc);
            var inw = Inward(corner);
            double dHub = span * rng.Range(0.32, 0.37);
            var hub = new V2(c.X + inw.X * dHub, c.Y + inw.Y * dHub);

            var d = new WebData
            {
                GeometryVersion = 4,
                AttachSide = 0,
                Monitor = m.Name,
                Corner = corner,
                CornerX = c.X,
                CornerY = c.Y,
                HubX = hub.X,
                HubY = hub.Y,
                Radius = span,
                Scale = sc,
                Level = 1,
                SpiralInner = span * 0.10,
                SpiralSpacing = span * rng.Range(0.068, 0.082),
                SpiralPhi = 0
            };

            var web = new Web(d);
            web.BuildPrimaryCorner(span, rng);
            return web;
        }

        /// <summary>
        /// Creates a connected sister web welded directly onto an existing parent web's outer rim
        /// AND anchored along the adjacent monitor border (never floating in empty space!).
        /// side == 1: extends along horizontal monitor edge; side == 2: extends along vertical monitor edge.
        /// </summary>
        public static Web CreateAttached(MonitorInfo m, Web parent, int side, Random rng)
        {
            if (m == null || parent == null || parent.Collapsed) return null;
            var pRim = parent.GetRim();
            if (pRim.Count < 6) return null;

            double sc = m.Scale;
            var inw = Inward(parent.Data.Corner);
            bool horiz = (side == 1);

            // Extract 6 exact consecutive vertices from parent's outer rim starting at the border endpoint
            var shared = new List<V2>();
            int take = Math.Min(5, pRim.Count - 1);
            if (horiz)
            {
                for (int i = 0; i <= take; i++) shared.Add(pRim[i]);
            }
            else
            {
                for (int i = 0; i <= take; i++) shared.Add(pRim[pRim.Count - 1 - i]);
            }

            V2 p0 = shared[0];                   // exact weld corner on the monitor border!
            V2 p2 = shared[take / 2];            // midpoint weld on parent's outer silk rim!
            V2 p4 = shared[take];                // far weld point on parent's outer silk rim!

            double span2 = Math.Clamp(parent.Radius * rng.Range(0.76, 0.94), 92 * sc, 158 * sc);
            double margin = 28 * sc;
            V2 wallFar;
            if (horiz)
            {
                double tx = p0.X + inw.X * span2;
                if (tx < m.Work.X + margin || tx > m.Work.Right - margin) return null;
                wallFar = new V2(tx, p0.Y);
            }
            else
            {
                double ty = p0.Y + inw.Y * span2;
                if (ty < m.Work.Y + margin || ty > m.Work.Bottom - margin) return null;
                wallFar = new V2(p0.X, ty);
            }

            // Hub rests strictly at the exact midpoint of the border-to-parent-web bridge (MidWall <-> P2)
            V2 midWall = V2.Lerp(p0, wallFar, 0.54);
            V2 hub = V2.Lerp(midWall, p2, 0.50);

            var d = new WebData
            {
                GeometryVersion = 4,
                ParentWebId = parent.Data.Id,
                AttachSide = side,
                Monitor = m.Name,
                Corner = parent.Data.Corner,
                // Corner = P0 (the weld junction on the border) so border-hugging cables trace WallFar -> P0 -> P4!
                CornerX = p0.X,
                CornerY = p0.Y,
                HubX = hub.X,
                HubY = hub.Y,
                Radius = span2,
                Scale = sc,
                Level = 1,
                SpiralInner = span2 * 0.095,
                SpiralSpacing = span2 * rng.Range(0.068, 0.082),
                SpiralPhi = 0
            };

            var web = new Web(d);
            web.BuildAttachedColony(m, shared, wallFar, midWall, span2, horiz, inw);
            return web;
        }

        private int NextCableGroup()
        {
            int max = 0;
            foreach (var s in Data.Strands) if (s.CableGroup > max) max = s.CableGroup;
            return max + 1;
        }

        private void StoreRim(List<V2> pts)
        {
            Data.RimX.Clear(); Data.RimY.Clear();
            foreach (var p in pts) { Data.RimX.Add(p.X); Data.RimY.Add(p.Y); }
        }

        private void StorePoly(List<V2> pts)
        {
            Data.PolyX.Clear(); Data.PolyY.Clear();
            foreach (var p in pts) { Data.PolyX.Add(p.X); Data.PolyY.Add(p.Y); }
        }

        private void BuildPrimaryCorner(double span, Random rng)
        {
            double sc = Data.Scale;
            var c = Corner;
            var hub = Hub;
            var inw = Inward(Data.Corner);

            double rx = span * rng.Range(0.96, 1.06);
            double ry = span * rng.Range(0.96, 1.06);
            var wallA = new V2(c.X + inw.X * rx, c.Y);           // horizontal monitor border
            var wallB = new V2(c.X, c.Y + inw.Y * ry);           // vertical monitor border
            var outerA = new V2(c.X + inw.X * rx * 1.15, c.Y);
            var outerB = new V2(c.X, c.Y + inw.Y * ry * 1.15);

            var ctrl = V2.Lerp((wallA + wallB) * 0.5, c, 0.24);
            int archSegs = 8;
            var archPts = new List<V2>(archSegs + 1);
            for (int i = 0; i <= archSegs; i++)
                archPts.Add(QuadBezier(wallA, ctrl, wallB, (double)i / archSegs));
            StoreRim(archPts);

            // Store closed corner sheet polygon for 3D translucent silk rendering
            var poly = new List<V2> { c };
            poly.AddRange(archPts);
            StorePoly(poly);

            // STEP 1: Edge-to-edge primary bridge passing directly through Hub
            double dxH = Math.Abs(hub.X - c.X);
            double dyH = Math.Abs(hub.Y - c.Y);
            var midA = new V2(c.X + inw.X * (dxH * 2.0), c.Y);
            var midB = new V2(c.X, c.Y + inw.Y * (dyH * 2.0));
            Add(midA, midB, StrandKind.Bridge, layer: 2, sag: 0, cableGroup: NextCableGroup());

            // STEP 2: Anchor Hub straight back into Corner
            Add(hub, c, StrandKind.Bridge, layer: 2, sag: 0);

            // STEP 3: Outer catenary rim cable (Wall A -> Wall B, atomic border-to-border)
            int grpOuter = NextCableGroup();
            for (int i = 0; i < archSegs; i++)
                Add(archPts[i], archPts[i + 1], StrandKind.Frame, layer: 2, sag: 1.4 * sc, cableGroup: grpOuter);

            // STEP 4: Deep 3D back-plane cable (Wall A -> Wall B, exact vertices!)
            var backA = new V2(c.X + inw.X * rx * 0.56, c.Y);
            var backB = new V2(c.X, c.Y + inw.Y * ry * 0.56);
            var backCtrl = V2.Lerp((backA + backB) * 0.5, c, 0.34);
            int backSegs = 5;
            var backPts = new List<V2>(backSegs + 1);
            for (int i = 0; i <= backSegs; i++)
                backPts.Add(QuadBezier(backA, backCtrl, backB, (double)i / backSegs));
            int grpBack = NextCableGroup();
            for (int i = 0; i < backSegs; i++)
                Add(backPts[i], backPts[i + 1], StrandKind.Mooring, layer: 0, sag: 1.1 * sc, cableGroup: grpBack);

            // Deep 3D braces connecting walls & corner strictly to EXACT vertices of backPts
            Add(new V2(c.X + inw.X * rx * 0.28, c.Y), backPts[1], StrandKind.Mooring, layer: 0, sag: 0.7 * sc);
            Add(new V2(c.X, c.Y + inw.Y * ry * 0.28), backPts[4], StrandKind.Mooring, layer: 0, sag: 0.7 * sc);
            Add(c, backPts[2], StrandKind.Mooring, layer: 0, sag: 0);
            Add(c, backPts[3], StrandKind.Mooring, layer: 0, sag: 0);

            // STEP 5: Rim guy-lines & main corner moorings (all endpoints exact!)
            Add(outerA, archPts[1], StrandKind.Mooring, layer: 2, sag: 1.1 * sc);
            Add(outerB, archPts[archSegs - 1], StrandKind.Mooring, layer: 2, sag: 1.1 * sc);
            Add(wallA, hub, StrandKind.Mooring, layer: 2, sag: 1.1 * sc);
            Add(wallB, hub, StrandKind.Mooring, layer: 2, sag: 1.1 * sc);

            // STEP 6: Radial spokes (100% anchored on monitor edges or outer rim)
            var anchors = new List<V2>
            {
                new V2(c.X + inw.X * rx * 0.25, c.Y),
                new V2(c.X + inw.X * rx * 0.58, c.Y),
                wallA
            };
            for (int i = 1; i < archSegs; i++) anchors.Add(archPts[i]);
            anchors.Add(wallB);
            anchors.Add(new V2(c.X, c.Y + inw.Y * ry * 0.58));
            anchors.Add(new V2(c.X, c.Y + inw.Y * ry * 0.25));
            anchors.Add(c);

            anchors.Sort((p1, p2) => (p1 - hub).Angle.CompareTo((p2 - hub).Angle));
            Data.SpokeAngles.Clear(); Data.SpokeLengths.Clear();
            foreach (var pt in anchors)
            {
                var v = pt - hub;
                Data.SpokeAngles.Add(v.Angle);
                Data.SpokeLengths.Add(v.Length);
                if (V2.Dist(pt, c) > 4 && V2.Dist(pt, wallA) > 4 && V2.Dist(pt, wallB) > 4)
                    Add(hub, pt, StrandKind.Spoke, layer: 1, sag: 0);
            }

            AddSpiralRings(Data.SpiralInner, span * 0.92, Data.SpiralSpacing, sc);
        }

        private void BuildAttachedColony(MonitorInfo m, List<V2> shared, V2 wallFar, V2 midWall, double span2, bool horiz, V2 inw)
        {
            double sc = Data.Scale;
            V2 p0 = shared[0], pLast = shared[shared.Count - 1];
            V2 pMid = shared[shared.Count / 2];
            V2 pBack = shared[Math.Max(1, shared.Count - 2)];
            V2 hub = Hub;

            // Record silk weld-knot points where this web grabs & glues onto the parent web!
            Data.WeldX.Clear(); Data.WeldY.Clear();
            foreach (var wp in shared) { Data.WeldX.Add(wp.X); Data.WeldY.Add(wp.Y); }

            // Outer catenary boundary cable stretched strictly from WallFar (monitor border) to pLast (parent web rim!)
            var ctrl = V2.Lerp((wallFar + pLast) * 0.5, p0, 0.08);
            int archSegs = 7;
            var archPts = new List<V2>(archSegs + 1);
            for (int i = 0; i <= archSegs; i++)
                archPts.Add(QuadBezier(wallFar, ctrl, pLast, (double)i / archSegs));

            // Keep Rim ordered so WallX end is first when horiz, WallY end is last when vert (for chaining Web #3!)
            if (horiz) StoreRim(archPts);
            else
            {
                var rev = new List<V2>(archPts);
                rev.Reverse();
                StoreRim(rev);
            }

            // Closed 3D silk sheet polygon hugging monitor border AND parent web's exact curved rim!
            var poly = new List<V2>();
            poly.AddRange(archPts);
            for (int i = shared.Count - 2; i >= 0; i--) poly.Add(shared[i]);
            StorePoly(poly);

            // STEP 1: Primary bridge strictly from monitor border (midWall) welded onto parent web (pMid) through Hub!
            Add(midWall, pMid, StrandKind.Bridge, layer: 2, sag: 0, cableGroup: NextCableGroup());

            // STEP 2: Pin Hub back into the border-parent junction P0
            Add(hub, p0, StrandKind.Bridge, layer: 2, sag: 0);

            // STEP 3: Outer catenary rim cable from monitor border (WallFar) welded onto parent web (pLast)!
            int grpOuter = NextCableGroup();
            for (int i = 0; i < archSegs; i++)
                Add(archPts[i], archPts[i + 1], StrandKind.Frame, layer: 2, sag: 1.4 * sc, cableGroup: grpOuter);

            // STEP 4: Deep 3D back-plane cable from monitor border to parent web rim
            V2 backWall = V2.Lerp(p0, wallFar, 0.58);
            var backCtrl = V2.Lerp((backWall + pBack) * 0.5, p0, 0.20);
            int backSegs = 4;
            var backPts = new List<V2>(backSegs + 1);
            for (int i = 0; i <= backSegs; i++)
                backPts.Add(QuadBezier(backWall, backCtrl, pBack, (double)i / backSegs));
            int grpBack = NextCableGroup();
            for (int i = 0; i < backSegs; i++)
                Add(backPts[i], backPts[i + 1], StrandKind.Mooring, layer: 0, sag: 1.0 * sc, cableGroup: grpBack);
            Add(V2.Lerp(p0, wallFar, 0.28), backPts[1], StrandKind.Mooring, layer: 0, sag: 0.6 * sc);
            Add(shared[1], backPts[3], StrandKind.Mooring, layer: 0, sag: 0.6 * sc);

            // STEP 5: Extra monitor-edge guy-line (strictly inside monitor work area) + anchor moorings
            V2 outerWall = horiz
                ? new V2(Math.Clamp(wallFar.X + inw.X * span2 * 0.16, m.Work.X + 2, m.Work.Right - 2), wallFar.Y)
                : new V2(wallFar.X, Math.Clamp(wallFar.Y + inw.Y * span2 * 0.16, m.Work.Y + 2, m.Work.Bottom - 2));
            if (V2.Dist(outerWall, wallFar) > 6 * sc)
                Add(outerWall, archPts[1], StrandKind.Mooring, layer: 2, sag: 1.0 * sc);
            Add(wallFar, hub, StrandKind.Mooring, layer: 2, sag: 1.0 * sc);
            Add(pLast, hub, StrandKind.Mooring, layer: 2, sag: 1.0 * sc);

            // STEP 6: Radial spokes — every spoke anchored strictly on monitor border, parent web rim, or new outer arch!
            var anchors = new List<V2>
            {
                p0,
                V2.Lerp(p0, wallFar, 0.28),
                midWall,
                V2.Lerp(p0, wallFar, 0.76),
                wallFar
            };
            for (int i = 1; i < archSegs; i++) anchors.Add(archPts[i]);
            for (int i = shared.Count - 1; i >= 1; i--) anchors.Add(shared[i]);

            anchors.Sort((a1, a2) => (a1 - hub).Angle.CompareTo((a2 - hub).Angle));
            Data.SpokeAngles.Clear(); Data.SpokeLengths.Clear();
            foreach (var pt in anchors)
            {
                var v = pt - hub;
                Data.SpokeAngles.Add(v.Angle);
                Data.SpokeLengths.Add(v.Length);
                if (V2.Dist(pt, p0) > 4 && V2.Dist(pt, midWall) > 4 && V2.Dist(pt, pMid) > 4 && V2.Dist(pt, wallFar) > 4 && V2.Dist(pt, pLast) > 4)
                    Add(hub, pt, StrandKind.Spoke, layer: 1, sag: 0);
            }

            AddSpiralRings(Data.SpiralInner, span2 * 0.88, Data.SpiralSpacing, sc);
        }

        private void AddSpiralRings(double startR, double maxR, double spacing, double sc)
        {
            int n = Data.SpokeAngles.Count;
            if (n < 4) return;
            for (double r = startR; r <= maxR; r += spacing)
            {
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    double l1 = Data.SpokeLengths[i];
                    double l2 = Data.SpokeLengths[j];
                    if (r < l1 * 0.92 && r < l2 * 0.92)
                    {
                        var p1 = Hub + V2.FromAngle(Data.SpokeAngles[i], r);
                        var p2 = Hub + V2.FromAngle(Data.SpokeAngles[j], r);
                        double sag = Math.Min(3.6 * sc, V2.Dist(p1, p2) * 0.14);
                        Add(p1, p2, StrandKind.Spiral, layer: 1, sag: sag);
                    }
                }
            }
        }

        private void Add(V2 a, V2 b, StrandKind k, int layer, double sag, int cableGroup = 0)
        {
            if (V2.Dist(a, b) < 2) return;
            Data.Strands.Add(new StrandData
            {
                X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y,
                Kind = k, DepthLayer = layer, Sag = sag, CableGroup = cableGroup
            });
        }

        public int DamageNear(V2 p, double radius)
        {
            int n = 0;
            foreach (var s in Data.Strands)
            {
                if (!s.Built || s.Damaged) continue;
                if (MathX.SegDist(p, Start(s), End(s)) < radius) { s.Damaged = true; n++; }
            }
            if (n > 0) { Wobble = Math.Max(Wobble, 0.7); WobbleOrigin = p; Dirty = true; }
            return n;
        }

        public void DamageRandom(Random rng, int count)
        {
            for (int k = 0; k < count && Data.Strands.Count > 0; k++)
            {
                var s = Data.Strands[rng.Next(Data.Strands.Count)];
                if (s.Built && s.Kind != StrandKind.Bridge && s.Kind != StrandKind.Frame && s.CableGroup == 0)
                { s.Damaged = true; Dirty = true; }
            }
        }

        // ------------------------------------------------------------------ 3D rendering

        public (int x, int y, int w, int h) PixelBounds()
        {
            double minX = Data.CornerX, minY = Data.CornerY, maxX = minX, maxY = minY;
            foreach (var s in Data.Strands)
            {
                minX = Math.Min(minX, Math.Min(s.X1, s.X2)); maxX = Math.Max(maxX, Math.Max(s.X1, s.X2));
                minY = Math.Min(minY, Math.Min(s.Y1, s.Y2)); maxY = Math.Max(maxY, Math.Max(s.Y1, s.Y2));
            }
            double pad = 22 * Data.Scale;
            int x = (int)Math.Floor(minX - pad), y = (int)Math.Floor(minY - pad);
            return (x, y, (int)Math.Ceiling(maxX + pad) - x, (int)Math.Ceiling(maxY + pad) - y);
        }

        private double _penScale = -1;
        private Pen _backShadow, _backSilk;
        private Pen _mainShadow, _mainSilk, _mainSpoke;
        private Pen _frontShadow, _frontSilk;
        private static readonly Brush DewBrush = MakeBrush(Color.FromArgb(215, 225, 242, 255));
        private static readonly Brush PinBrush = MakeBrush(Color.FromArgb(200, 238, 244, 255));
        private static readonly Brush WeldBrush = MakeBrush(Color.FromArgb(225, 248, 250, 255));

        private static Brush MakeBrush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        private static Pen MakePen(Color c, double w)
        {
            var p = new Pen(new SolidColorBrush(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            p.Freeze();
            return p;
        }

        private void EnsurePens(double sc)
        {
            if (Math.Abs(_penScale - sc) < 1e-4 && _mainSilk != null) return;
            _penScale = sc;
            _backShadow = MakePen(Color.FromArgb(45, 10, 12, 18), 1.4 * sc);
            _backSilk = MakePen(Color.FromArgb(105, 195, 206, 224), 0.72 * sc);
            _mainShadow = MakePen(Color.FromArgb(75, 12, 14, 22), 1.85 * sc);
            _mainSilk = MakePen(Color.FromArgb(178, 230, 236, 246), 0.86 * sc);
            _mainSpoke = MakePen(Color.FromArgb(196, 236, 240, 248), 1.02 * sc);
            _frontShadow = MakePen(Color.FromArgb(95, 10, 12, 18), 2.35 * sc);
            _frontSilk = MakePen(Color.FromArgb(228, 244, 248, 255), 1.28 * sc);
        }

        private Vector WobbleOffset(Point pt, double ox, double oy, double sc)
        {
            if (Wobble <= 0.015) return default;
            double dx = (pt.X + ox) - WobbleOrigin.X;
            double dy = (pt.Y + oy) - WobbleOrigin.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            double falloff = Math.Exp(-dist / (95 * sc));
            double osc = Math.Sin(_animTime * 28.0 - dist * 0.08) * Wobble * 4.5 * sc * falloff;
            return new Vector(osc * 0.65, osc);
        }

        private static void DrawCurvedStrand(DrawingContext dc, Pen pen, Point a, Point b, Point hub, double sag, Vector wob)
        {
            if (sag <= 0.4 && wob.LengthSquared < 0.04)
            {
                dc.DrawLine(pen, a, b);
                return;
            }
            var mid = new Point((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5);
            var toHub = new Vector(hub.X - mid.X, hub.Y - mid.Y);
            if (toHub.Length > 1e-3) toHub.Normalize();
            var ctrl = mid + toHub * (sag * 0.85) + new Vector(0, sag * 0.45) + wob;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(a, false, false);
                ctx.QuadraticBezierTo(ctrl, b, true, false);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        public void Render(DrawingContext dc)
        {
            if (Window == null) return;
            double ox = Window.PxX, oy = Window.PxY, sc = Data.Scale;
            EnsurePens(sc);
            Point P(double x, double y) => new Point(x - ox, y - oy);
            var hubP = P(Data.HubX, Data.HubY);
            var cornerP = P(Data.CornerX, Data.CornerY);

            if (!Collapsed)
            {
                double intactFrac = Integrity;
                if (BuiltCount >= 10 && intactFrac > 0.25)
                {
                    DrawSheet3D(dc, ox, oy, cornerP, hubP, intactFrac, sc);
                }

                for (int layer = 0; layer <= 2; layer++)
                {
                    Pen shPen = layer == 0 ? _backShadow : (layer == 2 ? _frontShadow : _mainShadow);
                    for (int pass = 0; pass < 2; pass++)
                    {
                        for (int i = 0; i < Data.Strands.Count; i++)
                        {
                            var s = Data.Strands[i];
                            if (s.DepthLayer != layer || !s.Built) continue;

                            Pen pen = pass == 0
                                ? shPen
                                : (layer == 0 ? _backSilk : (layer == 2 ? _frontSilk : (s.Kind == StrandKind.Spiral ? _mainSilk : _mainSpoke)));

                            var a = P(s.X1, s.Y1);
                            var b = P(s.X2, s.Y2);

                            if (s.Damaged)
                            {
                                // Dangling torn silk ends swaying softly
                                var v = new Vector(b.X - a.X, b.Y - a.Y);
                                double sway = Math.Sin(_animTime * 4.5 + i * 1.7) * (1.8 + Wobble * 3.5) * sc;
                                var drop1 = new Vector(sway, 7.5 * sc);
                                var drop2 = new Vector(-sway * 0.8, 7.5 * sc);
                                DrawCurvedStrand(dc, pen, a, a + v * 0.26 + drop1, a + drop1, 2.2 * sc, default);
                                DrawCurvedStrand(dc, pen, b, b - v * 0.26 + drop2, b + drop2, 2.2 * sc, default);
                                continue;
                            }

                            var mid = new Point((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5);
                            var wob = WobbleOffset(mid, ox, oy, sc);
                            DrawCurvedStrand(dc, pen, a, b, hubP, s.Sag, wob);

                            if (pass == 1 && layer == 2 && (s.Kind == StrandKind.Mooring || s.Kind == StrandKind.Bridge))
                            {
                                dc.DrawEllipse(PinBrush, null, a, 1.5 * sc, 1.5 * sc);
                                if (s.Kind == StrandKind.Bridge) dc.DrawEllipse(PinBrush, null, b, 1.5 * sc, 1.5 * sc);
                            }

                            if (pass == 1 && s.Kind == StrandKind.Spiral && ((i * 7919) % 13) == 0)
                            {
                                dc.DrawEllipse(DewBrush, null, mid + wob * 0.5, 1.25 * sc, 1.25 * sc);
                            }
                        }
                    }
                }

                // Visible silk weld-knots where an attached colony web fuses onto its parent web!
                if (IsAttached && BuiltCount >= 2 && Data.WeldX != null)
                {
                    int wn = Math.Min(Data.WeldX.Count, Data.WeldY.Count);
                    for (int i = 0; i < wn; i++)
                    {
                        var wp = P(Data.WeldX[i], Data.WeldY[i]);
                        dc.DrawEllipse(WeldBrush, null, wp, 2.0 * sc, 2.0 * sc);
                    }
                }

                // Live trailing silk while spider is spinning or hugging border to anchor a cable
                if (ActiveIndex >= 0 && ActiveIndex < Data.Strands.Count && !Data.Strands[ActiveIndex].Built)
                {
                    var anc = P(ActiveAnchor.X, ActiveAnchor.Y);
                    var cur = P(ActivePoint.X, ActivePoint.Y);
                    dc.DrawLine(_frontShadow, anc, cur);
                    dc.DrawLine(_frontSilk, anc, cur);
                    dc.DrawEllipse(PinBrush, null, anc, 1.6 * sc, 1.6 * sc);
                }
            }

            // Fluttering torn silk shreds (rendered during tearing AND collapse burst!)
            foreach (var sh in _shreds)
            {
                double alpha = Math.Clamp(sh.Life / sh.MaxLife * 1.4, 0, 1);
                var p1 = P(sh.Pos.X - sh.Dir.X * sh.Len * 0.5, sh.Pos.Y - sh.Dir.Y * sh.Len * 0.5);
                var p2 = P(sh.Pos.X + sh.Dir.X * sh.Len * 0.5, sh.Pos.Y + sh.Dir.Y * sh.Len * 0.5);
                var ctrl = new Point((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5 + 3.0 * sc);
                var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(alpha * 220), 240, 245, 255)), 1.05 * sc)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                var g = new StreamGeometry();
                using (var ctx = g.Open()) { ctx.BeginFigure(p1, false, false); ctx.QuadraticBezierTo(ctrl, p2, true, false); }
                g.Freeze();
                dc.DrawGeometry(null, pen, g);
            }
        }

        private void DrawSheet3D(DrawingContext dc, double ox, double oy, Point cornerP, Point hubP, double strength, double sc)
        {
            int pn = Math.Min(Data.PolyX?.Count ?? 0, Data.PolyY?.Count ?? 0);
            if (pn >= 3)
            {
                var sheet = new StreamGeometry();
                using (var ctx = sheet.Open())
                {
                    ctx.BeginFigure(new Point(Data.PolyX[0] - ox, Data.PolyY[0] - oy), true, true);
                    for (int i = 1; i < pn; i++)
                        ctx.LineTo(new Point(Data.PolyX[i] - ox, Data.PolyY[i] - oy), false, false);
                }
                sheet.Freeze();

                byte a = (byte)(Math.Min(1, strength * 1.2) * 32);
                var brush = new RadialGradientBrush
                {
                    MappingMode = BrushMappingMode.Absolute,
                    Center = cornerP,
                    GradientOrigin = cornerP,
                    RadiusX = Data.Radius * 1.08,
                    RadiusY = Data.Radius * 1.08
                };
                brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(a * 1.45), 14, 16, 24), 0.0));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(a, 200, 214, 232), 0.40));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(a * 0.5), 225, 235, 248), 0.74));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 235, 242, 255), 1.0));
                brush.Freeze();
                dc.DrawGeometry(brush, null, sheet);
            }

            var inw = Inward(Data.Corner);
            double nestR = Data.Radius * 0.21;
            byte nestA = (byte)(Math.Min(1, strength * 1.4) * 66);
            var nestBrush = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                Center = hubP,
                GradientOrigin = new Point(hubP.X - inw.X * nestR * 0.2, hubP.Y - inw.Y * nestR * 0.2),
                RadiusX = nestR,
                RadiusY = nestR
            };
            nestBrush.GradientStops.Add(new GradientStop(Color.FromArgb(nestA, 22, 24, 34), 0.0));
            nestBrush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(nestA * 0.85), 218, 228, 242), 0.58));
            nestBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 230, 238, 250), 1.0));
            nestBrush.Freeze();
            dc.DrawEllipse(nestBrush, null, hubP, nestR, nestR);
        }
    }
}
