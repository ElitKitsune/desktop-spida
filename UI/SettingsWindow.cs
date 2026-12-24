using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using DesktopSpider.Model;
using DesktopSpider.Sim;

namespace DesktopSpider.UI
{
    /// <summary>Compact dark-themed status, personality, diary, and settings panel accessible from the tray icon.</summary>
    public sealed class SettingsWindow : Window
    {
        private readonly World _world;
        private readonly Action _requestExit;
        private bool _forceClose;
        private bool _suppressChecks;

        // Status controls
        private TextBox _nameBox;
        private ComboBox _speciesCombo;
        private TextBlock _speciesDescText;
        private TextBlock _activityText, _stateBadge, _ageText, _webSummaryText;
        private readonly Dictionary<string, (Border fill, TextBlock pct)> _bars = new Dictionary<string, (Border, TextBlock)>();

        // Personality & Diary controls
        private StackPanel _traitsPanel, _statsPanel;
        private ListBox _historyList;

        // Settings checkboxes
        private CheckBox _chkTop, _chkWebs, _chkInteract, _chkTearWebs, _chkLabel, _chkWild, _chkStartup;

        private static Brush Br(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }

        private static readonly Brush BgMain = Br(22, 23, 28);
        private static readonly Brush BgCard = Br(32, 34, 42);
        private static readonly Brush BgTrack = Br(46, 49, 60);
        private static readonly Brush BorderSub = Br(55, 59, 72);
        private static readonly Brush FgPrimary = Br(240, 242, 248);
        private static readonly Brush FgMuted = Br(155, 162, 178);
        private static readonly Brush Accent = Br(224, 152, 76);

        public SettingsWindow(World world, Action requestExit)
        {
            _world = world;
            _requestExit = requestExit;

            Title = "Desktop Spider";
            Width = 435;
            Height = 590;
            MinWidth = 390;
            MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = BgMain;
            Foreground = FgPrimary;
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 13;
            ResizeMode = ResizeMode.CanResize;

            try
            {
                var uri = new Uri("pack://application:,,,/Assets/spider.ico", UriKind.Absolute);
                Icon = System.Windows.Media.Imaging.BitmapFrame.Create(uri);
            }
            catch { }

            ApplyDarkStyles();
            Content = BuildLayout();

            Closing += OnWindowClosing;
            _world.StateChanged += OnWorldStateChanged;
            RefreshUi();
        }

        public void ForceClose()
        {
            _forceClose = true;
            _world.StateChanged -= OnWorldStateChanged;
            Close();
        }

        private void OnWindowClosing(object sender, CancelEventArgs e)
        {
            if (!_forceClose)
            {
                e.Cancel = true;
                Hide();
            }
        }

        private void OnWorldStateChanged()
        {
            if (!IsVisible) return;
            RefreshUi();
        }

        public void ShowAndFocus()
        {
            RefreshUi();
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        private void ApplyDarkStyles()
        {
            const string xaml = @"
<ResourceDictionary xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                    xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">
  <Style TargetType=""TabItem"">
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""TabItem"">
          <Border x:Name=""bd"" Background=""#20222A"" BorderBrush=""#373B48"" BorderThickness=""1,1,1,0""
                  CornerRadius=""6,6,0,0"" Padding=""10,5"" Margin=""0,0,4,0"">
            <ContentPresenter ContentSource=""Header"" HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True"">
              <Setter TargetName=""bd"" Property=""Background"" Value=""#2D303C""/>
            </Trigger>
            <Trigger Property=""IsSelected"" Value=""True"">
              <Setter TargetName=""bd"" Property=""Background"" Value=""#382C22""/>
              <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""#E0984C""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType=""Button"">
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""Button"">
          <Border x:Name=""bd"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
                  BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""6"" Padding=""{TemplateBinding Padding}"">
            <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True"">
              <Setter TargetName=""bd"" Property=""Background"" Value=""#3B3F50""/>
              <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""#E0984C""/>
            </Trigger>
            <Trigger Property=""IsPressed"" Value=""True"">
              <Setter TargetName=""bd"" Property=""Background"" Value=""#4D3A2A""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";
            try
            {
                var dict = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(xaml);
                Resources.MergedDictionaries.Add(dict);
            }
            catch { }
        }

        private UIElement BuildLayout()
        {
            var root = new DockPanel { Margin = new Thickness(14) };

            // Header
            var header = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSub,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 10)
            };
            var hGrid = new Grid();
            hGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var nameStack = new StackPanel();
            var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
            _nameBox = new TextBox
            {
                Width = 170,
                Background = BgTrack,
                Foreground = FgPrimary,
                CaretBrush = FgPrimary,
                BorderBrush = BorderSub,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 4, 7, 4),
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                MaxLength = 28
            };
            _nameBox.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) CommitRename(); };
            var renameBtn = MakeButton("Rename", CommitRename, compact: true);
            renameBtn.Margin = new Thickness(6, 0, 0, 0);
            nameRow.Children.Add(_nameBox);
            nameRow.Children.Add(renameBtn);

            _activityText = new TextBlock { Foreground = FgMuted, Margin = new Thickness(0, 5, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            _ageText = new TextBlock { Foreground = FgMuted, FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0) };
            nameStack.Children.Add(nameRow);
            nameStack.Children.Add(_activityText);
            nameStack.Children.Add(_ageText);
            Grid.SetColumn(nameStack, 0);
            hGrid.Children.Add(nameStack);

            var badgeBorder = new Border
            {
                Background = Br(56, 44, 34),
                BorderBrush = Accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 4, 10, 4),
                VerticalAlignment = VerticalAlignment.Top
            };
            _stateBadge = new TextBlock { Foreground = Accent, FontSize = 11.5, FontWeight = FontWeights.SemiBold };
            badgeBorder.Child = _stateBadge;
            Grid.SetColumn(badgeBorder, 1);
            hGrid.Children.Add(badgeBorder);
            header.Child = hGrid;
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // Tabs
            var tabs = new TabControl
            {
                Background = Brushes.Transparent,
                BorderBrush = BorderSub,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 10, 0, 0)
            };
            tabs.Items.Add(MakeTab("Status", BuildStatusTab()));
            tabs.Items.Add(MakeTab("Personality", BuildPersonalityTab()));
            tabs.Items.Add(MakeTab("Diary", BuildDiaryTab()));
            tabs.Items.Add(MakeTab("Settings", BuildSettingsTab()));
            root.Children.Add(tabs);

            return root;
        }

        private static TabItem MakeTab(string title, UIElement content)
        {
            return new TabItem
            {
                Header = new TextBlock
                {
                    Text = title,
                    Foreground = Br(215, 220, 232),
                    FontWeight = FontWeights.SemiBold,
                    Padding = new Thickness(6, 3, 6, 3)
                },
                Background = BgCard,
                BorderBrush = BorderSub,
                Content = content
            };
        }

        private UIElement BuildStatusTab()
        {
            var scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var stack = new StackPanel();

            var spCard = MakeCard("Örümcek Türü (Spider Species)");
            var spStack = (StackPanel)spCard.Child;
            _speciesCombo = new ComboBox
            {
                Background = BgTrack,
                Foreground = Br(20, 22, 28),
                BorderBrush = BorderSub,
                Padding = new Thickness(8, 5, 8, 5),
                FontSize = 13
            };
            foreach (var sp in SpiderSpecies.All)
                _speciesCombo.Items.Add(new ComboBoxItem { Content = sp.Name, Tag = sp.Id });
            _speciesCombo.SelectionChanged += (s, e) =>
            {
                if (_suppressChecks) return;
                if (_speciesCombo.SelectedItem is ComboBoxItem item && item.Tag is string id)
                    _world.SetSpecies(id);
            };
            _speciesDescText = new TextBlock
            {
                Foreground = FgMuted,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            };
            spStack.Children.Add(_speciesCombo);
            spStack.Children.Add(_speciesDescText);
            stack.Children.Add(spCard);

            var needsCard = MakeCard("Internal State");
            var needsStack = (StackPanel)needsCard.Child;
            needsStack.Children.Add(MakeBar("Energy", Br(92, 198, 132)));
            needsStack.Children.Add(MakeBar("Satiety", Br(234, 162, 76)));
            needsStack.Children.Add(MakeBar("Curiosity", Br(102, 174, 240)));
            needsStack.Children.Add(MakeBar("Comfort", Br(175, 136, 238)));
            needsStack.Children.Add(MakeBar("WebIntegrity", Br(210, 222, 238), "Web Integrity"));
            needsStack.Children.Add(MakeBar("Trust", Br(240, 118, 152)));
            _webSummaryText = new TextBlock { Foreground = FgMuted, FontSize = 12, Margin = new Thickness(0, 6, 0, 0) };
            needsStack.Children.Add(_webSummaryText);
            stack.Children.Add(needsCard);

            var actCard = MakeCard("Interact");
            var actStack = (StackPanel)actCard.Child;
            var wrap = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            wrap.Children.Add(MakeActionButton("Feed a Fly", () => _world.FeedNearSpider()));
            wrap.Children.Add(MakeActionButton("Pet", () => _world.PetFromUi()));
            wrap.Children.Add(MakeActionButton("Call to Nest", () => _world.CallHome()));
            wrap.Children.Add(MakeActionButton("Spin / Attach New Web", () => _world.TriggerBuildWeb()));
            wrap.Children.Add(MakeActionButton("Explore", () => _world.TriggerExplore()));
            wrap.Children.Add(MakeActionButton("Sleep", () => _world.TriggerSleep()));
            actStack.Children.Add(wrap);
            var tip = new TextBlock
            {
                Text = "Tip: Click the spider to pet, drag to carry, right-click for quick menu. Swipe or drag across any web to wobble, tear, or shred it!",
                Foreground = FgMuted,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            actStack.Children.Add(tip);
            stack.Children.Add(actCard);

            scroller.Content = stack;
            return scroller;
        }

        private UIElement BuildPersonalityTab()
        {
            var scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var stack = new StackPanel();

            var tCard = MakeCard("Personality & Learned Preferences");
            _traitsPanel = (StackPanel)tCard.Child;
            stack.Children.Add(tCard);

            var sCard = MakeCard("Life Statistics");
            _statsPanel = (StackPanel)sCard.Child;
            stack.Children.Add(sCard);

            scroller.Content = stack;
            return scroller;
        }

        private UIElement BuildDiaryTab()
        {
            var dock = new DockPanel();
            var hint = new TextBlock
            {
                Text = "Recent autonomous decisions & events (auto-saved):",
                Foreground = FgMuted,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 8)
            };
            DockPanel.SetDock(hint, Dock.Top);
            dock.Children.Add(hint);

            _historyList = new ListBox
            {
                Background = BgCard,
                Foreground = FgPrimary,
                BorderBrush = BorderSub,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4)
            };
            dock.Children.Add(_historyList);
            return dock;
        }

        private UIElement BuildSettingsTab()
        {
            var scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var stack = new StackPanel();

            var opts = MakeCard("Desktop Behavior");
            var os = (StackPanel)opts.Child;
            _chkTop = MakeCheck("Always on top of other windows");
            _chkWebs = MakeCheck("Show spider webs on desktop");
            _chkInteract = MakeCheck("Allow mouse interaction (click to pet, drag to carry)");
            _chkTearWebs = MakeCheck("Allow tearing & shredding webs with cursor");
            _chkLabel = MakeCheck("Show activity label when hovering over spider");
            _chkWild = MakeCheck("Occasional ambient flies for hunting");
            _chkStartup = MakeCheck("Start automatically with Windows");
            os.Children.Add(_chkTop);
            os.Children.Add(_chkWebs);
            os.Children.Add(_chkInteract);
            os.Children.Add(_chkTearWebs);
            os.Children.Add(_chkLabel);
            os.Children.Add(_chkWild);
            os.Children.Add(_chkStartup);
            stack.Children.Add(opts);

            var dataCard = MakeCard("Maintenance");
            var ds = (StackPanel)dataCard.Child;
            var savePath = new TextBlock
            {
                Text = $"Save file: {SaveStore.FilePath}",
                Foreground = FgMuted,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            ds.Children.Add(savePath);

            var row = new WrapPanel();
            row.Children.Add(MakeActionButton("Clear All Webs", () =>
            {
                if (MessageBox.Show(this, "Remove all current webs? Your spider will build a new nest later.",
                        "Clear Webs", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    _world.ClearWebs();
            }));
            row.Children.Add(MakeActionButton("Reset Spider", () =>
            {
                if (MessageBox.Show(this, "Start over with a brand-new spider and clear history/webs?",
                        "Reset Spider", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                    _world.ResetSpider();
            }));
            row.Children.Add(MakeActionButton("Exit Desktop Spider", () => _requestExit?.Invoke()));
            ds.Children.Add(row);
            stack.Children.Add(dataCard);

            scroller.Content = stack;
            return scroller;
        }

        private Border MakeCard(string title)
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = Accent,
                FontWeight = FontWeights.SemiBold,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 8)
            });
            return new Border
            {
                Background = BgCard,
                BorderBrush = BorderSub,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 12),
                Margin = new Thickness(0, 0, 0, 10),
                Child = stack
            };
        }

        private UIElement MakeBar(string key, Brush color, string displayLabel = null)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(95) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });

            var lbl = new TextBlock { Text = displayLabel ?? key, Foreground = FgPrimary, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };
            var track = new Border
            {
                Background = BgTrack,
                CornerRadius = new CornerRadius(5),
                Height = 10,
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = true
            };
            var fill = new Border
            {
                Background = color,
                CornerRadius = new CornerRadius(5),
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 0
            };
            track.Child = fill;
            track.SizeChanged += (s, e) => RefreshBars();

            var pct = new TextBlock
            {
                Foreground = FgMuted,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12
            };

            Grid.SetColumn(lbl, 0);
            Grid.SetColumn(track, 1);
            Grid.SetColumn(pct, 2);
            row.Children.Add(lbl);
            row.Children.Add(track);
            row.Children.Add(pct);

            _bars[key] = (fill, pct);
            return row;
        }

        private CheckBox MakeCheck(string text)
        {
            var cb = new CheckBox
            {
                Content = new TextBlock { Text = text, Foreground = FgPrimary, TextWrapping = TextWrapping.Wrap },
                Margin = new Thickness(0, 4, 0, 4),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            cb.Checked += OnSettingChanged;
            cb.Unchecked += OnSettingChanged;
            return cb;
        }

        private Button MakeActionButton(string text, Action onClick)
        {
            var btn = MakeButton(text, onClick, compact: false);
            btn.Margin = new Thickness(0, 0, 8, 8);
            return btn;
        }

        private static Button MakeButton(string text, Action onClick, bool compact)
        {
            var b = new Button
            {
                Content = text,
                Background = BgTrack,
                Foreground = FgPrimary,
                BorderBrush = BorderSub,
                BorderThickness = new Thickness(1),
                Padding = compact ? new Thickness(10, 4, 10, 4) : new Thickness(12, 6, 12, 6),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            b.Click += (s, e) => onClick();
            return b;
        }

        private void CommitRename()
        {
            _world.Rename(_nameBox.Text);
        }

        private void OnSettingChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressChecks) return;
            var st = _world.Settings;
            st.AlwaysOnTop = _chkTop.IsChecked == true;
            st.ShowWebs = _chkWebs.IsChecked == true;
            st.AllowInteraction = _chkInteract.IsChecked == true;
            st.CanTearWebs = _chkTearWebs.IsChecked == true;
            st.ShowActivityLabel = _chkLabel.IsChecked == true;
            st.WildInsects = _chkWild.IsChecked == true;
            st.StartWithWindows = _chkStartup.IsChecked == true;
            _world.ApplySettings();
        }

        public void RefreshUi()
        {
            var d = _world.Data;
            if (!_nameBox.IsKeyboardFocused && _nameBox.Text != d.Name)
                _nameBox.Text = d.Name;

            Title = $"Desktop Spider — {d.Name}";
            _activityText.Text = _world.Brain.Activity;
            _stateBadge.Text = _world.Brain.Current.ToString();

            var age = DateTime.Now - d.Born;
            string ageStr = age.TotalDays >= 1
                ? $"{(int)age.TotalDays}d {age.Hours}h old"
                : age.TotalHours >= 1 ? $"{(int)age.TotalHours}h {age.Minutes}m old" : $"{Math.Max(1, (int)age.TotalMinutes)}m old";
            _ageText.Text = $"Born {d.Born:yyyy-MM-dd HH:mm}  •  {ageStr}";

            RefreshBars();

            var nest = _world.NestWeb;
            int totalStrands = _world.Webs.Sum(w => w.BuiltCount);
            int totalDamaged = _world.Webs.Sum(w => w.DamagedCount);
            _webSummaryText.Text = nest == null
                ? "Nest: None yet (will scout a corner soon)"
                : $"Connected Webs: {_world.Webs.Count}  •  {totalStrands} strands built, {totalDamaged} torn";

            RefreshPersonalityAndStats();
            RefreshHistory();

            _suppressChecks = true;
            var curSp = SpiderSpecies.ById(d.Species);
            for (int i = 0; i < _speciesCombo.Items.Count; i++)
            {
                if (_speciesCombo.Items[i] is ComboBoxItem ci && (string)ci.Tag == curSp.Id)
                {
                    if (_speciesCombo.SelectedIndex != i) _speciesCombo.SelectedIndex = i;
                    break;
                }
            }
            _speciesDescText.Text = curSp.Subtitle;
            _chkTop.IsChecked = d.Settings.AlwaysOnTop;
            _chkWebs.IsChecked = d.Settings.ShowWebs;
            _chkInteract.IsChecked = d.Settings.AllowInteraction;
            _chkTearWebs.IsChecked = d.Settings.CanTearWebs;
            _chkLabel.IsChecked = d.Settings.ShowActivityLabel;
            _chkWild.IsChecked = d.Settings.WildInsects;
            _chkStartup.IsChecked = d.Settings.StartWithWindows;
            _suppressChecks = false;
        }

        private void RefreshBars()
        {
            var n = _world.Data.Needs;
            SetBar("Energy", n.Energy);
            SetBar("Satiety", 1.0 - n.Hunger);
            SetBar("Curiosity", n.Curiosity);
            SetBar("Comfort", n.Comfort);
            SetBar("WebIntegrity", n.WebIntegrity);
            SetBar("Trust", n.Trust);
        }

        private void SetBar(string key, double value)
        {
            if (!_bars.TryGetValue(key, out var item)) return;
            value = Math.Clamp(value, 0, 1);
            if (item.fill.Parent is FrameworkElement parent && parent.ActualWidth > 0)
                item.fill.Width = parent.ActualWidth * value;
            item.pct.Text = $"{value * 100:0}%";
        }

        private void RefreshPersonalityAndStats()
        {
            var p = _world.Data.Personality;
            var f = _world.Data.Preferences;
            var s = _world.Data.Stats;
            string[] corners = { "Top-Left", "Top-Right", "Bottom-Right", "Bottom-Left" };

            while (_traitsPanel.Children.Count > 1) _traitsPanel.Children.RemoveAt(1);
            AddKv(_traitsPanel, "Boldness", $"{p.Boldness:P0}");
            AddKv(_traitsPanel, "Inquisitiveness", $"{p.Inquisitive:P0}");
            AddKv(_traitsPanel, "Sociability", $"{p.Sociability:P0}");
            AddKv(_traitsPanel, "Tidiness", $"{p.Tidiness:P0}");
            AddKv(_traitsPanel, "Edge Climbing Love", $"{p.ClimbLove:P0}");
            AddKv(_traitsPanel, "Natural Pace", $"{p.SpeedFactor:0.00}x");
            AddKv(_traitsPanel, "Preferred Corner", corners[Math.Clamp(p.PreferredCorner, 0, 3)]);
            AddKv(_traitsPanel, "Likes Petting (learned)", $"{f.LikesPetting:P0}");
            AddKv(_traitsPanel, "Likes Handling (learned)", $"{f.LikesHandling:P0}");
            AddKv(_traitsPanel, "Cursor Tolerance (learned)", $"{f.CursorTolerance:P0}");
            AddKv(_traitsPanel, "Homebody Tendency", $"{f.HomeBody:P0}");

            while (_statsPanel.Children.Count > 1) _statsPanel.Children.RemoveAt(1);
            AddKv(_statsPanel, "Strands Spun", s.StrandsSpun.ToString());
            AddKv(_statsPanel, "Webs Completed", s.WebsBuilt.ToString());
            AddKv(_statsPanel, "Web Repairs", s.Repairs.ToString());
            AddKv(_statsPanel, "Flies Caught / Eaten", s.PreyCaught.ToString());
            AddKv(_statsPanel, "Times Fed by You", s.TimesFed.ToString());
            AddKv(_statsPanel, "Times Petted", s.TimesPetted.ToString());
            AddKv(_statsPanel, "Times Picked Up", s.TimesPickedUp.ToString());
            AddKv(_statsPanel, "Naps Taken", s.Naps.ToString());

            var topBeh = _world.Data.BehaviorSeconds.OrderByDescending(kv => kv.Value).Take(3)
                .Select(kv => $"{kv.Key} ({FormatDuration(kv.Value)})");
            AddKv(_statsPanel, "Top Activities", string.Join(", ", topBeh));
        }

        private static string FormatDuration(double sec)
        {
            if (sec < 60) return $"{sec:0}s";
            if (sec < 3600) return $"{sec / 60:0}m";
            return $"{sec / 3600:0.0}h";
        }

        private static void AddKv(StackPanel parent, string k, string v)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var tk = new TextBlock { Text = k, Foreground = FgMuted, FontSize = 12.5 };
            var tv = new TextBlock { Text = v, Foreground = FgPrimary, FontSize = 12.5, FontWeight = FontWeights.Medium };
            Grid.SetColumn(tk, 0); Grid.SetColumn(tv, 1);
            g.Children.Add(tk); g.Children.Add(tv);
            parent.Children.Add(g);
        }

        private int _lastHistoryCount = -1;
        private void RefreshHistory()
        {
            var hist = _world.Data.History;
            if (hist.Count == _lastHistoryCount) return;
            _lastHistoryCount = hist.Count;
            _historyList.Items.Clear();
            for (int i = hist.Count - 1; i >= 0; i--)
            {
                var h = hist[i];
                _historyList.Items.Add(new TextBlock
                {
                    Text = $"[{h.Time:HH:mm}] {h.Text}",
                    Foreground = FgPrimary,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(2, 2, 2, 2)
                });
            }
        }
    }
}
