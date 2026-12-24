using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using DesktopSpider.Core;
using DesktopSpider.Model;
using DesktopSpider.Sim;

namespace DesktopSpider.UI
{
    /// <summary>System tray icon, tooltip, tray context menu, and quick right-click menu on the spider.</summary>
    public sealed class TrayController : IDisposable
    {
        private readonly World _world;
        private readonly SettingsWindow _settings;
        private readonly Action _exit;
        private readonly NotifyIcon _notify;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _hdr, _miTop, _miWebs, _miInteract, _miTearWebs, _miLabel;
        private readonly List<(string id, ToolStripMenuItem item)> _speciesItems = new List<(string, ToolStripMenuItem)>();
        private Icon _icon;
        private bool _disposed;

        public TrayController(World world, SettingsWindow settings, Action exit)
        {
            _world = world;
            _settings = settings;
            _exit = exit;

            _icon = LoadEmbeddedIcon();

            _menu = new ContextMenuStrip();
            _hdr = new ToolStripMenuItem("Desktop Spider") { Enabled = false };
            var miOpen = new ToolStripMenuItem("Status & Settings...", null, (s, e) => _settings.ShowAndFocus());
            miOpen.Font = new Font(miOpen.Font, System.Drawing.FontStyle.Bold);

            var miSpecies = new ToolStripMenuItem("Spider Species (Tür Seç)");
            foreach (var sp in SpiderSpecies.All)
            {
                string spId = sp.Id;
                var sub = new ToolStripMenuItem(sp.Name, null, (s, e) => _world.SetSpecies(spId));
                miSpecies.DropDownItems.Add(sub);
                _speciesItems.Add((spId, sub));
            }

            _miTop = new ToolStripMenuItem("Always on Top", null, (s, e) => Toggle(st => st.AlwaysOnTop = !st.AlwaysOnTop));
            _miWebs = new ToolStripMenuItem("Show Webs", null, (s, e) => Toggle(st => st.ShowWebs = !st.ShowWebs));
            _miInteract = new ToolStripMenuItem("Allow Mouse Interaction", null, (s, e) => Toggle(st => st.AllowInteraction = !st.AllowInteraction));
            _miTearWebs = new ToolStripMenuItem("Tear Webs with Cursor", null, (s, e) => Toggle(st => st.CanTearWebs = !st.CanTearWebs));
            _miLabel = new ToolStripMenuItem("Show Activity Label", null, (s, e) => Toggle(st => st.ShowActivityLabel = !st.ShowActivityLabel));

            _menu.Items.Add(_hdr);
            _menu.Items.Add(miOpen);
            _menu.Items.Add(miSpecies);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(new ToolStripMenuItem("Feed a Fly", null, (s, e) => _world.FeedNearSpider()));
            _menu.Items.Add(new ToolStripMenuItem("Pet Spider", null, (s, e) => _world.PetFromUi()));
            _menu.Items.Add(new ToolStripMenuItem("Call to Nest", null, (s, e) => _world.CallHome()));
            _menu.Items.Add(new ToolStripMenuItem("Spin / Attach New Web", null, (s, e) => _world.TriggerBuildWeb()));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miTop);
            _menu.Items.Add(_miWebs);
            _menu.Items.Add(_miInteract);
            _menu.Items.Add(_miTearWebs);
            _menu.Items.Add(_miLabel);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(new ToolStripMenuItem("Exit", null, (s, e) => _exit()));
            _menu.Opening += (s, e) => SyncMenu();

            _notify = new NotifyIcon
            {
                Icon = _icon,
                Visible = true,
                ContextMenuStrip = _menu,
                Text = "Desktop Spider"
            };
            _notify.DoubleClick += (s, e) => _settings.ShowAndFocus();

            _world.StateChanged += UpdateTooltip;
            _world.SpiderRightClicked += OnSpiderRightClicked;
            UpdateTooltip();
        }

        private void Toggle(Action<Model.AppSettings> mut)
        {
            mut(_world.Settings);
            _world.ApplySettings();
            SyncMenu();
        }

        private void SyncMenu()
        {
            var d = _world.Data;
            _hdr.Text = $"{d.Name} — {_world.Brain.Activity}";
            _miTop.Checked = d.Settings.AlwaysOnTop;
            _miWebs.Checked = d.Settings.ShowWebs;
            _miInteract.Checked = d.Settings.AllowInteraction;
            _miTearWebs.Checked = d.Settings.CanTearWebs;
            _miLabel.Checked = d.Settings.ShowActivityLabel;
            foreach (var (id, item) in _speciesItems)
                item.Checked = id == d.Species;
        }

        private void UpdateTooltip()
        {
            if (_disposed) return;
            var d = _world.Data;
            string tip = $"{d.Name}: {_world.Brain.Activity}";
            if (tip.Length > 63) tip = tip.Substring(0, 60) + "...";
            if (_notify.Text != tip) _notify.Text = tip;
        }

        private void OnSpiderRightClicked(V2 pxPos)
        {
            SyncMenu();
            _menu.Show((int)pxPos.X, (int)pxPos.Y);
        }

        private static Icon LoadEmbeddedIcon()
        {
            try
            {
                var info = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/spider.ico", UriKind.Absolute));
                if (info?.Stream != null)
                {
                    using var ms = new MemoryStream();
                    info.Stream.CopyTo(ms);
                    ms.Position = 0;
                    return new Icon(ms);
                }
            }
            catch { }

            // Fallback procedural icon if resource failed
            using var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                using var b = new SolidBrush(Color.FromArgb(255, 60, 44, 38));
                g.FillEllipse(b, 9, 12, 14, 15);
                g.FillEllipse(b, 11, 6, 10, 9);
            }
            IntPtr hIcon = bmp.GetHicon();
            try { return (Icon)Icon.FromHandle(hIcon).Clone(); }
            finally { Platform.Native.DestroyIcon(hIcon); }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _world.StateChanged -= UpdateTooltip;
            _world.SpiderRightClicked -= OnSpiderRightClicked;
            _notify.Visible = false;
            _notify.Dispose();
            _menu.Dispose();
            _icon?.Dispose();
        }
    }
}
