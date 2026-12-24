using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopSpider.Core;
using DesktopSpider.Model;
using DesktopSpider.Platform;

namespace DesktopSpider.Sim
{
    /// <summary>
    /// Top-level simulation controller: owns the spider, webs, flies, overlay windows,
    /// adaptive 60 FPS / idle loop, mouse interaction and periodic persistence.
    /// </summary>
    public sealed class World : IDisposable
    {
        private const int VK_LBUTTON = 0x01;

        public SaveData Data { get; private set; }
        public AppSettings Settings => Data.Settings;
        public SpiderBody Body { get; private set; }
        public Brain Brain { get; private set; }
        public List<Web> Webs { get; } = new List<Web>();
        public List<Prey> Prey { get; } = new List<Prey>();
        public OverlayWindow SpiderWindow { get; private set; }

        public Web NestWeb => string.IsNullOrEmpty(Data.NestWebId)
            ? Webs.FirstOrDefault(w => !w.Collapsed)
            : (Webs.FirstOrDefault(w => w.Data.Id == Data.NestWebId && !w.Collapsed) ?? Webs.FirstOrDefault(w => !w.Collapsed));

        public event Action StateChanged;
        public event Action<V2> SpiderRightClicked;

        private readonly Random _rng = new Random();
        private readonly Stopwatch _clock = new Stopwatch();
        private DispatcherTimer _timer;
        private double _lastTick;
        private V2 _lastCursor;
        private bool _hasCursor;
        private double _saveTimer = 30;
        private double _flyTimer;
        private double _wearTimer;
        private double _uiNotifyTimer;
        private bool _hovering;
        private bool _mouseDown;
        private V2 _mouseDownPos;
        private bool _dragging;
        private bool _disposed;
        private int _currentIntervalMs = 16;

        public void Start()
        {
            Monitors.Refresh();
            Monitors.Changed += OnMonitorsChanged;

            LoadOrCreate();

            SpiderWindow = new OverlayWindow(clickThrough: true, topmost: Settings.AlwaysOnTop);
            SpiderWindow.Renderer = RenderSpider;
            SpiderWindow.MouseLeftButtonDown += OnSpiderMouseDown;
            SpiderWindow.MouseLeftButtonUp += OnSpiderMouseUp;
            SpiderWindow.MouseRightButtonUp += OnSpiderRightClick;
            SpiderWindow.Show();

            RecreateWebWindows();
            PlaceSpiderWindow(forceRedraw: true);

            _flyTimer = _rng.Range(35, 95);
            _wearTimer = _rng.Range(240, 480);

            _clock.Start();
            _lastTick = _clock.Elapsed.TotalSeconds;
            _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
            _timer.Tick += OnTick;
            _timer.Start();

            StartupManager.SetEnabled(Settings.StartWithWindows);
            Save();
        }

        private void LoadOrCreate()
        {
            var loaded = SaveStore.Load();
            bool fresh = loaded == null;
            Data = loaded ?? CreateFreshSave();
            NormalizeData();

            Body = new SpiderBody(_rng, SpiderSpecies.ById(Data.Species));

            if (double.IsNaN(Data.PosX) || double.IsNaN(Data.PosY))
            {
                // Start near a monitor edge rather than floating in empty center space
                var p = Monitors.Primary;
                double edgePad = 14 * p.Scale;
                int side = _rng.Next(4);
                Body.Pos = side switch
                {
                    0 => new V2(p.Work.X + edgePad, p.Work.Y + p.Work.H * _rng.Range(0.2, 0.8)),
                    1 => new V2(p.Work.Right - edgePad, p.Work.Y + p.Work.H * _rng.Range(0.2, 0.8)),
                    2 => new V2(p.Work.X + p.Work.W * _rng.Range(0.2, 0.8), p.Work.Y + edgePad),
                    _ => new V2(p.Work.X + p.Work.W * _rng.Range(0.2, 0.8), p.Work.Bottom - edgePad)
                };
                Body.Heading = (p.Work.Center - Body.Pos).Angle;
            }
            else
            {
                Body.Pos = Monitors.ClampToWork(new V2(Data.PosX, Data.PosY), 8);
                Body.Heading = Data.Heading;
            }
            Body.Scale = Monitors.ScaleAt(Body.Pos);
            Body.PlantAll();

            Webs.Clear();
            foreach (var wd in Data.Webs)
            {
                if (wd == null || wd.Strands == null || wd.Strands.Count == 0 || wd.GeometryVersion < 4) continue;
                var web = new Web(wd);
                // Keep webs that still lie reasonably on a connected monitor.
                if (Monitors.InAnyWork(web.Hub, -web.Radius))
                    Webs.Add(web);
            }
            Data.Webs = Webs.Select(w => w.Data).ToList();

            Brain = new Brain(this, Data, Body, _rng);

            if (fresh)
            {
                Event($"{Data.Name} arrived on your desktop.");
            }
            else
            {
                SimulateOfflinePassage();
                Event($"{Data.Name} woke up on the desktop.");
            }
        }

        private SaveData CreateFreshSave()
        {
            string[] names = { "Webster", "Pip", "Nori", "Archie", "Mochi", "Spindle", "Loom", "Soot", "Bean", "Silk" };
            var sp = SpiderSpecies.PickRandom(_rng);
            var p = new Personality
            {
                Boldness = _rng.Range(0.25, 0.8),
                Inquisitive = _rng.Range(0.35, 0.85),
                Laziness = _rng.Range(0.2, 0.7),
                Sociability = _rng.Range(0.3, 0.8),
                Tidiness = _rng.Range(0.35, 0.85),
                SpeedFactor = _rng.Range(0.88, 1.15),
                ClimbLove = _rng.Range(0.3, 0.85),
                NightOwl = _rng.Range(0.2, 0.8),
                PreferredCorner = _rng.Next(4)
            };
            // Subtle natural personality biases per species
            if (sp.Id == "JumpingSpider" || sp.Id == "PeacockSpider" || sp.Id == "GreenLynx") { p.Inquisitive = Math.Min(1, p.Inquisitive + 0.15); p.Boldness = Math.Min(1, p.Boldness + 0.12); }
            else if (sp.Id == "Tarantula" || sp.Id == "GoliathBirdeater" || sp.Id == "CobaltBlue") { p.Laziness = Math.Min(1, p.Laziness + 0.18); }
            else if (sp.Id == "GoldenSilk" || sp.Id == "SpinyOrbWeaver" || sp.Id == "WaspSpider" || sp.Id == "MarbledPumpkin") { p.Tidiness = Math.Min(1, p.Tidiness + 0.18); }
            else if (sp.Id == "WolfSpider") { p.Boldness = Math.Min(1, p.Boldness + 0.15); }

            var pref = new Preferences
            {
                LikesPetting = _rng.Range(0.35, 0.65),
                LikesHandling = _rng.Range(0.2, 0.45),
                CursorTolerance = _rng.Range(0.25, 0.55),
                HomeBody = _rng.Range(0.35, 0.65)
            };
            pref.CornerAffinity[p.PreferredCorner] = 0.25;
            return new SaveData
            {
                Name = names[_rng.Next(names.Length)],
                Species = sp.Id,
                Born = DateTime.Now,
                LastSaved = DateTime.Now,
                Needs = new Needs
                {
                    Energy = _rng.Range(0.75, 0.95),
                    Hunger = _rng.Range(0.15, 0.35),
                    Curiosity = _rng.Range(0.55, 0.85),
                    Comfort = 0.55,
                    WebIntegrity = 0,
                    Trust = _rng.Range(0.25, 0.4)
                },
                Personality = p,
                Preferences = pref,
                Settings = new AppSettings()
            };
        }

        private void NormalizeData()
        {
            if (string.IsNullOrWhiteSpace(Data.Name)) Data.Name = "Webster";
            Data.Species = SpiderSpecies.ById(Data.Species).Id;
            Data.Needs ??= new Needs();
            Data.Personality ??= new Personality();
            Data.Preferences ??= new Preferences();
            if (Data.Preferences.CornerAffinity == null || Data.Preferences.CornerAffinity.Length != 4)
                Data.Preferences.CornerAffinity = new double[4];
            Data.Webs ??= new List<WebData>();
            Data.BehaviorSeconds ??= new Dictionary<string, double>();
            Data.History ??= new List<HistoryEntry>();
            Data.Stats ??= new Stats();
            Data.Settings ??= new AppSettings();
            if (Data.Personality.SpeedFactor < 0.5 || Data.Personality.SpeedFactor > 1.6)
                Data.Personality.SpeedFactor = 1.0;
        }

        public void SetSpecies(string speciesId)
        {
            var sp = SpiderSpecies.ById(speciesId);
            if (Data.Species == sp.Id && Body.Species.Id == sp.Id) return;
            Data.Species = sp.Id;
            Body.Species = sp;
            Event($"{Data.Name} changed species to {sp.Name}.");
            PlaceSpiderWindow(forceRedraw: true);
            Save();
            StateChanged?.Invoke();
        }

        private void SimulateOfflinePassage()
        {
            double hours = Math.Clamp((DateTime.Now - Data.LastSaved).TotalHours, 0, 72);
            if (hours < 0.05) return;
            // While PC was off, spider rested in its nest, got slightly hungrier & more curious
            Data.Needs.Energy = MathX.Clamp01(Data.Needs.Energy + hours * 0.12);
            Data.Needs.Hunger = MathX.Clamp01(Data.Needs.Hunger + Math.Min(0.45, hours * 0.04));
            Data.Needs.Curiosity = MathX.Clamp01(Data.Needs.Curiosity + Math.Min(0.4, hours * 0.05));
            if (hours > 2 && NestWeb != null && NestWeb.BuiltCount > 10)
            {
                int wear = Math.Min(4, (int)(hours / 4));
                if (wear > 0) NestWeb.DamageRandom(_rng, wear);
            }
            if (NestWeb != null && hours > 0.5)
            {
                Body.Pos = NestWeb.Hub;
                Body.PlantAll();
            }
        }

        // ------------------------------------------------------------------ simulation loop

        private void OnTick(object sender, EventArgs e)
        {
            if (_disposed) return;
            double now = _clock.Elapsed.TotalSeconds;
            double dt = Math.Clamp(now - _lastTick, 0.001, 0.08);
            _lastTick = now;

            var cp = Native.CursorPos();
            var cPos = new V2(cp.x, cp.y);
            V2 prevCursor = _hasCursor ? _lastCursor : cPos;
            V2 cVel = _hasCursor ? (cPos - _lastCursor) / dt : V2.Zero;
            _lastCursor = cPos; _hasCursor = true;
            var cursor = new CursorInfo { Pos = cPos, Vel = cVel, Speed = cVel.Length };

            UpdateMouseInteraction(cursor);

            // Update spider AI & procedural animation
            Brain.Update(dt, cursor);

            // Ambient wild flies & prey updates
            UpdatePrey(dt);

            // Interactive web tearing, elastic wobble, fluttering shreds & subtle wear
            UpdateWebsAndTearing(dt, prevCursor, cursor);

            // Render spider & dirty webs
            PlaceSpiderWindow(forceRedraw: true);
            RenderDirtyWebs();

            // Adaptive frame pacing: 60 FPS active, 12 FPS when truly idle/sleeping
            bool cursorClose = V2.Dist(cursor.Pos, Body.Pos) < 260 * Body.Scale;
            bool anyWebAnim = Webs.Any(w => w.HasActiveAnimation);
            bool needFast = !Brain.Quiet || Prey.Count > 0 || cursorClose || _hovering || _dragging || anyWebAnim;
            int targetMs = needFast ? 16 : (Brain.Current == Behavior.Sleeping ? 125 : 80);
            if (targetMs != _currentIntervalMs)
            {
                _currentIntervalMs = targetMs;
                _timer.Interval = TimeSpan.FromMilliseconds(targetMs);
            }

            // Periodic autosave
            _saveTimer -= dt;
            if (_saveTimer <= 0)
            {
                _saveTimer = 30;
                Save();
            }

            // Notify open settings UI ~3x/sec
            _uiNotifyTimer -= dt;
            if (_uiNotifyTimer <= 0)
            {
                _uiNotifyTimer = 0.35;
                StateChanged?.Invoke();
            }
        }

        private void UpdateMouseInteraction(CursorInfo cursor)
        {
            double hitPx = (SpiderBody.HitRadiusDip + 4) * Body.Scale;
            double dist = V2.Dist(cursor.Pos, Body.Pos);
            _hovering = dist <= hitPx;

            // Keep spider window click-through unless interaction is enabled and cursor is directly on the spider (or dragging)
            bool wantHit = Settings.AllowInteraction && (_hovering || _mouseDown || _dragging);
            if (SpiderWindow != null)
                SpiderWindow.ClickThrough = !wantHit;

            bool lmbDown = (Native.GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
            if (_mouseDown && !_dragging)
            {
                if (!lmbDown)
                {
                    // Short click without drag -> gentle pet
                    _mouseDown = false;
                    Brain.OnPetted();
                    StateChanged?.Invoke();
                }
                else if (V2.Dist(cursor.Pos, _mouseDownPos) > 6 * Body.Scale)
                {
                    _dragging = true;
                    Brain.BeginHold();
                    StateChanged?.Invoke();
                }
            }
            else if (_dragging && !lmbDown)
            {
                FinishDrag();
            }
        }

        private void OnSpiderMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!Settings.AllowInteraction) return;
            var cp = Native.CursorPos();
            _mouseDown = true;
            _dragging = false;
            _mouseDownPos = new V2(cp.x, cp.y);
            SpiderWindow.CaptureMouse();
            e.Handled = true;
        }

        private void OnSpiderMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (SpiderWindow.IsMouseCaptured) SpiderWindow.ReleaseMouseCapture();
            if (_dragging)
            {
                FinishDrag();
            }
            else if (_mouseDown)
            {
                _mouseDown = false;
                Brain.OnPetted();
                StateChanged?.Invoke();
            }
            e.Handled = true;
        }

        private void FinishDrag()
        {
            _dragging = false;
            _mouseDown = false;
            if (SpiderWindow != null && SpiderWindow.IsMouseCaptured) SpiderWindow.ReleaseMouseCapture();
            Brain.EndHold();
            Save();
            StateChanged?.Invoke();
        }

        private void OnSpiderRightClick(object sender, MouseButtonEventArgs e)
        {
            if (!Settings.AllowInteraction) return;
            var cp = Native.CursorPos();
            SpiderRightClicked?.Invoke(new V2(cp.x, cp.y));
            e.Handled = true;
        }

        // ------------------------------------------------------------------ prey & webs

        private void UpdatePrey(double dt)
        {
            if (Settings.WildInsects && Prey.Count < 2)
            {
                _flyTimer -= dt;
                if (_flyTimer <= 0)
                {
                    _flyTimer = _rng.Range(75, 190);
                    SpawnWildFly();
                }
            }

            for (int i = Prey.Count - 1; i >= 0; i--)
            {
                var p = Prey[i];
                p.Update(dt, this);
                if (p.State == PreyState.Gone)
                {
                    CloseOverlay(p.Window);
                    Prey.RemoveAt(i);
                }
                else p.Place();
            }
        }

        private void SpawnWildFly()
        {
            var m = Monitors.All[_rng.Next(Monitors.All.Count)];
            int edge = _rng.Next(4);
            V2 pos = edge switch
            {
                0 => new V2(m.Work.X + 4, _rng.Range(m.Work.Y + 40, m.Work.Bottom - 40)),
                1 => new V2(m.Work.Right - 4, _rng.Range(m.Work.Y + 40, m.Work.Bottom - 40)),
                2 => new V2(_rng.Range(m.Work.X + 40, m.Work.Right - 40), m.Work.Y + 4),
                _ => new V2(_rng.Range(m.Work.X + 40, m.Work.Right - 40), m.Work.Bottom - 4)
            };
            AddPrey(new Prey(_rng, pos, PreyState.Flying, fromUser: false));
        }

        public void FeedNearSpider(V2? targetPos = null)
        {
            // Drop a dazed fly near the spider (or at a specified spot)
            V2 pos;
            if (targetPos.HasValue) pos = Monitors.ClampToWork(targetPos.Value, 18);
            else
            {
                double ang = Body.Heading + _rng.Range(-0.8, 0.8);
                pos = Monitors.ClampToWork(Body.Pos + V2.FromAngle(ang, _rng.Range(55, 110) * Body.Scale), 18);
            }
            AddPrey(new Prey(_rng, pos, PreyState.Dazed, fromUser: true));
            Brain.OnFed();
            StateChanged?.Invoke();
        }

        private void AddPrey(Prey prey)
        {
            var win = new OverlayWindow(clickThrough: true, topmost: Settings.AlwaysOnTop);
            prey.Window = win;
            win.Renderer = prey.Render;
            win.Show();
            prey.Place();
            Prey.Add(prey);
        }

        private double _tearLogCd;

        private void UpdateWebsAndTearing(double dt, V2 prevCursor, CursorInfo cursor)
        {
            if (Webs.Count == 0) return;
            _tearLogCd = Math.Max(0, _tearLogCd - dt);

            _wearTimer -= dt;
            if (_wearTimer <= 0)
            {
                _wearTimer = _rng.Range(260, 540);
                var candidates = Webs.Where(w => !w.Collapsed && w.BuiltCount > 12 && w.DamagedCount < 6).ToList();
                if (candidates.Count > 0)
                    candidates[_rng.Next(candidates.Count)].DamageRandom(_rng, 1);
            }

            bool lmbDown = (Native.GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
            double cursorSpeedDip = cursor.Speed / Math.Max(0.5, Body.Scale);
            bool tearing = Settings.CanTearWebs && !_dragging && (lmbDown || cursorSpeedDip >= 550);
            bool cursorMoved = V2.Dist(prevCursor, cursor.Pos) > 0.5;

            bool removedAny = false;
            for (int i = Webs.Count - 1; i >= 0; i--)
            {
                var w = Webs[i];
                w.UpdateVisual(dt);

                if (Settings.ShowWebs && cursorMoved && !w.Collapsed)
                {
                    var (torn, collapsedNow) = w.InteractWithCursor(prevCursor, cursor.Pos, cursor.Vel, tearing, _rng);
                    if (torn > 0 || collapsedNow)
                    {
                        Brain.OnWebTorn(w, collapsedNow, cursor.Pos);
                        if (collapsedNow)
                        {
                            Event($"You shredded {Data.Name}'s web!");
                            // Any child web welded onto this parent loses its welded edge support too
                            foreach (var child in Webs)
                            {
                                if (child != w && !child.Collapsed && child.Data.ParentWebId == w.Data.Id)
                                {
                                    if (child.Data.WeldX != null)
                                    {
                                        int wn = Math.Min(child.Data.WeldX.Count, child.Data.WeldY.Count);
                                        for (int k = 0; k < wn; k++)
                                            child.DamageNear(new V2(child.Data.WeldX[k], child.Data.WeldY[k]), 24 * child.Data.Scale);
                                    }
                                    if (child.IntactCount <= Math.Max(2, (int)(child.BuiltCount * 0.35)))
                                        child.TriggerCollapse(cursor.Vel * 0.05, _rng);
                                }
                            }
                            Save();
                            StateChanged?.Invoke();
                        }
                        else if (_tearLogCd <= 0)
                        {
                            _tearLogCd = 8.0;
                            Event($"Some strands of {Data.Name}'s web were torn.");
                            StateChanged?.Invoke();
                        }
                    }
                }

                if (w.ReadyToRemove)
                {
                    CloseOverlay(w.Window);
                    Webs.RemoveAt(i);
                    Data.Webs.Remove(w.Data);
                    if (Data.NestWebId == w.Data.Id)
                        Data.NestWebId = Webs.FirstOrDefault(x => !x.Collapsed)?.Data.Id;
                    removedAny = true;
                }
            }

            if (removedAny)
            {
                Save();
                StateChanged?.Invoke();
            }
        }

        public bool CanAttachAnotherWeb() => Webs.Count(w => !w.Collapsed) < 4 && FindAttachmentCandidates().Count > 0;

        /// <summary>Finds valid monitor-border + existing-web-rim sites where a new sister web can weld onto an existing web.</summary>
        public List<(MonitorInfo monitor, Web parent, int side)> FindAttachmentCandidates()
        {
            var result = new List<(MonitorInfo, Web, int)>();
            if (Webs.Count(w => !w.Collapsed) >= 4) return result;

            foreach (var parent in Webs)
            {
                if (parent.Collapsed || !parent.Complete) continue;
                var m = Monitors.ByName(parent.Data.Monitor) ?? Monitors.At(parent.Hub);
                var rim = parent.GetRim();
                if (m == null || rim.Count < 6) continue;
                var inw = Web.Inward(parent.Data.Corner);
                double sc = m.Scale;

                for (int side = 1; side <= 2; side++)
                {
                    // Attached webs chain smoothly onward along their own border side
                    if (parent.IsAttached && parent.Data.AttachSide != side) continue;
                    // Don't double-attach on a side that already has a live child web
                    if (Webs.Any(c => !c.Collapsed && c.Data.ParentWebId == parent.Data.Id && c.Data.AttachSide == side)) continue;

                    V2 p0 = side == 1 ? rim[0] : rim[rim.Count - 1];
                    double minSpan = 105 * sc;
                    double margin = 35 * sc;
                    V2 probe = side == 1
                        ? new V2(p0.X + inw.X * minSpan, p0.Y)
                        : new V2(p0.X, p0.Y + inw.Y * minSpan);
                    if (probe.X < m.Work.X + margin || probe.X > m.Work.Right - margin) continue;
                    if (probe.Y < m.Work.Y + margin || probe.Y > m.Work.Bottom - margin) continue;

                    // Ensure probe isn't already inside another existing web
                    V2 midCheck = V2.Lerp(p0, probe, 0.65) + (side == 1 ? new V2(0, inw.Y * 25 * sc) : new V2(inw.X * 25 * sc, 0));
                    if (Webs.Any(other => other != parent && !other.Collapsed && other.Contains(midCheck, 12 * sc))) continue;

                    result.Add((m, parent, side));
                }
            }
            return result;
        }

        public void AddWeb(Web web)
        {
            Webs.Add(web);
            if (!Data.Webs.Contains(web.Data)) Data.Webs.Add(web.Data);
            AttachWebWindow(web);
            Save();
            StateChanged?.Invoke();
        }

        private void AttachWebWindow(Web web)
        {
            var win = new OverlayWindow(clickThrough: true, topmost: Settings.AlwaysOnTop);
            web.Window = win;
            win.Renderer = web.Render;
            if (Settings.ShowWebs)
            {
                win.Show();
                var (x, y, w, h) = web.PixelBounds();
                win.SetBounds(x, y, w, h);
                win.Redraw();
            }
            // Keep spider above webs
            SpiderWindow?.ApplyTopmost(Settings.AlwaysOnTop);
            web.Dirty = false;
        }

        private void RecreateWebWindows()
        {
            foreach (var web in Webs)
            {
                CloseOverlay(web.Window);
                AttachWebWindow(web);
            }
        }

        private void RenderDirtyWebs()
        {
            if (!Settings.ShowWebs) return;
            foreach (var web in Webs)
            {
                if (!web.Dirty) continue;
                if (web.Window == null) AttachWebWindow(web);
                var (x, y, w, h) = web.PixelBounds();
                web.Window.SetBounds(x, y, w, h);
                web.Window.Redraw();
                web.Dirty = false;
            }
        }

        private void PlaceSpiderWindow(bool forceRedraw)
        {
            if (SpiderWindow == null) return;
            double sc = Body.Scale;
            int w = (int)Math.Ceiling(SpiderBody.WindowWidthDip * sc);
            int h = (int)Math.Ceiling(SpiderBody.WindowHeightDip * sc);
            int x = (int)Math.Round(Body.Pos.X - w / 2.0);
            int y = (int)Math.Round(Body.Pos.Y - h / 2.0);
            SpiderWindow.SetBounds(x, y, w, h);
            if (forceRedraw) SpiderWindow.Redraw();
        }

        private void RenderSpider(DrawingContext dc)
        {
            if (SpiderWindow == null) return;
            var center = new Point(Body.Pos.X - SpiderWindow.PxX, Body.Pos.Y - SpiderWindow.PxY);
            string label = Settings.ShowActivityLabel && (_hovering || _dragging)
                ? $"{Data.Name} • {Brain.Activity}"
                : null;
            var mon = Monitors.At(Body.Pos);
            bool labelBelow = (Body.Pos.Y - mon.Work.Y) < 75 * Body.Scale;
            Body.Render(dc, center, label, labelBelow);
        }

        // ------------------------------------------------------------------ commands & settings

        public void ApplySettings()
        {
            SpiderWindow?.ApplyTopmost(Settings.AlwaysOnTop);
            foreach (var p in Prey) p.Window?.ApplyTopmost(Settings.AlwaysOnTop);
            foreach (var w in Webs)
            {
                if (w.Window == null) continue;
                if (Settings.ShowWebs)
                {
                    if (!w.Window.IsVisible) w.Window.Show();
                    w.Window.ApplyTopmost(Settings.AlwaysOnTop);
                    var (x, y, ww, wh) = w.PixelBounds();
                    w.Window.SetBounds(x, y, ww, wh);
                    w.Window.Redraw();
                }
                else if (w.Window.IsVisible)
                {
                    w.Window.Hide();
                }
            }
            if (Settings.AlwaysOnTop) SpiderWindow?.ApplyTopmost(true);
            StartupManager.SetEnabled(Settings.StartWithWindows);
            Save();
            StateChanged?.Invoke();
        }

        public void Rename(string newName)
        {
            string clean = (newName ?? "").Trim();
            if (clean.Length == 0) return;
            if (clean.Length > 28) clean = clean.Substring(0, 28);
            if (clean == Data.Name) return;
            string old = Data.Name;
            Data.Name = clean;
            Event($"Renamed from {old} to {clean}.");
            Save();
            StateChanged?.Invoke();
        }

        public void PetFromUi()
        {
            Brain.OnPetted();
            StateChanged?.Invoke();
        }

        public void CallHome()
        {
            Brain.CallHome();
            StateChanged?.Invoke();
        }

        public void TriggerBuildWeb()
        {
            if (NestWeb == null) Brain.ForceBehavior(Behavior.SearchingForNest);
            else Brain.ForceBehavior(Behavior.BuildingWeb);
            StateChanged?.Invoke();
        }

        public void TriggerExplore()
        {
            Brain.ForceBehavior(Behavior.Exploring);
            StateChanged?.Invoke();
        }

        public void TriggerSleep()
        {
            Brain.ForceBehavior(Behavior.Sleeping);
            StateChanged?.Invoke();
        }

        public void ClearWebs()
        {
            foreach (var w in Webs) CloseOverlay(w.Window);
            Webs.Clear();
            Data.Webs.Clear();
            Data.NestWebId = null;
            Data.Needs.WebIntegrity = 0;
            Event("All webs were cleared.");
            Save();
            StateChanged?.Invoke();
        }

        public void ResetSpider()
        {
            foreach (var w in Webs) CloseOverlay(w.Window);
            Webs.Clear();
            foreach (var p in Prey) CloseOverlay(p.Window);
            Prey.Clear();

            var oldSettings = Data.Settings;
            Data = CreateFreshSave();
            Data.Settings = oldSettings;
            Body = new SpiderBody(_rng, SpiderSpecies.ById(Data.Species));
            var mon = Monitors.Primary;
            Body.Pos = mon.Work.Center;
            Body.Scale = mon.Scale;
            Body.PlantAll();
            Brain = new Brain(this, Data, Body, _rng);
            Event($"{Data.Name} arrived on your desktop.");
            Save();
            StateChanged?.Invoke();
        }

        public void Event(string text)
        {
            Data.History.Add(new HistoryEntry { Time = DateTime.Now, Text = text });
            if (Data.History.Count > 80) Data.History.RemoveRange(0, Data.History.Count - 80);
        }

        public void Save()
        {
            if (Data == null || Body == null) return;
            Data.PosX = Body.Pos.X;
            Data.PosY = Body.Pos.Y;
            Data.Heading = Body.Heading;
            Data.Webs = Webs.Select(w => w.Data).ToList();
            SaveStore.Save(Data);
        }

        private void OnMonitorsChanged()
        {
            if (_disposed) return;
            Body.Pos = Monitors.ClampToWork(Body.Pos, 8);
            Body.Scale = Monitors.ScaleAt(Body.Pos);
            Body.PlantAll();
            foreach (var w in Webs) w.Dirty = true;
            PlaceSpiderWindow(forceRedraw: true);
        }

        private static void CloseOverlay(OverlayWindow win)
        {
            if (win == null) return;
            try { win.Close(); } catch { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Monitors.Changed -= OnMonitorsChanged;
            if (_timer != null) { _timer.Stop(); _timer.Tick -= OnTick; }
            Save();
            foreach (var p in Prey) CloseOverlay(p.Window);
            Prey.Clear();
            foreach (var w in Webs) CloseOverlay(w.Window);
            Webs.Clear();
            CloseOverlay(SpiderWindow);
            SpiderWindow = null;
        }
    }
}
