using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Shapes = System.Windows.Shapes;
using WDock = System.Windows.Controls.Dock;

namespace MacWin.Dock
{
    /// <summary>
    /// The system area of the Dock, like the right end of the Windows taskbar (what used to be the notch):
    ///  - In the Dock (<see cref="Bar"/>): what's playing, the timer, Claude usage, the tray icons, network /
    ///    volume / battery and the time. Each part opens its tab in the panel; clicking it again closes it.
    ///  - The panel: a card above the Dock with tabs (Música, Controles, Calendario, Iconos, Claude,
    ///    Temporizador, Bandeja). Click a tab or use the wheel to move between them; drag a tab to reorder.
    ///    A click anywhere else closes it.
    ///  - Notices (battery, new song, Claude alerts, timer done) come up as a small card above the area.
    /// </summary>
    public class SystemPanel : Window
    {
        enum Mode { Hidden, Notice, Open }

        const double WinW = 420, WinH = 480, NoticeH = 36, Lift = 10;
        // margins around the content; each window's content height is added to it
        const double OpenChrome = 24;
        static readonly CultureInfo es = new CultureInfo("es-ES");

        // the main text: white on the dark plate, almost black on the light one
        static readonly Brush White = Theme.Br("#FFFFFF");
        static readonly Brush Dim = Theme.Br("#8E8E93");
        static readonly Brush Faint = Theme.Br("#5A5A5E");
        static readonly Brush HoverBg = Theme.Br("#1FFFFFFF");
        static readonly Brush Pill = Theme.Br("#24FFFFFF");
        static readonly Brush ClaudeColor = Theme.Br("#E8835F"), Warn = Theme.Br("#FF9F0A"), Bad = Theme.Br("#FF453A"), Good = Theme.Br("#32D74B");

        // Segoe Fluent Icons
        static string G(int code) => char.ConvertFromUtf32(code);
        static readonly string IcMusic = G(0xE8D6), IcTimer = G(0xE916), IcTray = G(0xE7B8), IcSettings = G(0xE713), IcClose = G(0xE711),
                               IcDelete = G(0xE74D), IcUpload = G(0xE898), IcBolt = G(0xE945),
                               IcControls = G(0xE9E9), IcCalendar = G(0xE787), IcApps = G(0xE8A9),
                               IcWifi = G(0xE701), IcEthernet = G(0xE839), IcOffline = G(0xF384), IcBluetooth = G(0xE702), IcAirplane = G(0xE709), IcAccess = G(0xE776),
                               IcSaver = G(0xEBB5), IcCaptions = G(0xED1E), IcSun = G(0xE706), IcMoon = G(0xE708), IcVolume = G(0xE767), IcMute = G(0xE74F),
                               IcVol0 = G(0xE992), IcVol1 = G(0xE993), IcVol2 = G(0xE994), IcVol3 = G(0xE995), IcChevronUp = G(0xE70E),
                               IcChevronR = G(0xE76C), IcChevronL = G(0xE76B), IcPlay = G(0xE768), IcPlus = G(0xE710), IcMinus = G(0xE738);

        static readonly Brush Accent = Theme.Br("#0A84FF"), TileOff = Theme.Br("#2EFFFFFF");
        // the same plate as the Dock: translucent with a fine light edge, or solid
        static readonly Brush PlateGlass = ThemeMode.Gradient("#E62A2A2E", "#F0161618", "#F0FAFAFC", "#F5F0F0F3");
        static readonly Brush PlateSolid = Theme.Br("#FF1C1C1E");
        static readonly Brush BorderGlass = Theme.Br("#38FFFFFF");
        static readonly Brush BorderSolid = Theme.Br("#3A3A3C");

        readonly PanelSettings settings = PanelSettings.Load();
        readonly MediaService media;
        readonly BatteryService battery;
        readonly ClaudeUsage claude;
        readonly QuickSettings quick;
        readonly TrayHost tray;
        bool shotMode;

        readonly Border card = new Border { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, BorderThickness = new Thickness(1), Opacity = 0, Width = 300, Height = 100 };
        readonly TranslateTransform cardMove = new TranslateTransform();
        readonly Grid noticeLayer = new Grid(), openLayer = new Grid();

        Mode mode = Mode.Hidden;
        bool open;                  // the panel is open
        string tab = "music";
        bool modal;                 // a dialog or menu of ours is open: don't close
        double dpi = 1;
        DateTime pausedAt = DateTime.MinValue;

        /// <summary>Screen y (in DIPs) of the top of the Dock at rest: the panel stands a little above it.</summary>
        public Func<double> DockTop = () => SystemParameters.PrimaryScreenHeight - 60;
        /// <summary>The panel is open, or a menu or dialog of it: the Dock must stay up.</summary>
        /// <summary>In use: the Dock must stay. A notice doesn't count: it shows on its own, without bringing the Dock up.</summary>
        public bool Busy => open || modal;

        public SystemPanel(bool shot)
        {
            shotMode = shot;
            Theme.ApplyWindowDefaults(this);
            Title = "Dock: sistema";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Width = WinW; Height = WinH;
            Left = -10000; Top = -10000;
            // sharp text: every element on whole pixels
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextHintingMode(this, TextHintingMode.Fixed);
            // the text always sits on the dark plate, so ClearType can be forced in this transparent window
            foreach (UIElement e in new UIElement[] { this, card, noticeLayer, openLayer, barHost })
                RenderOptions.SetClearTypeHint(e, ClearTypeHint.Enabled);

            var layers = new Grid();
            layers.Children.Add(noticeLayer);
            layers.Children.Add(openLayer);
            card.Child = layers;
            card.RenderTransform = cardMove;
            card.CornerRadius = new CornerRadius(18);
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Direction = 270, Opacity = 0.35 };
            card.AllowDrop = true;
            card.DragEnter += OnDragEnter;
            card.DragOver += (s, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            card.Drop += OnDrop;
            var root = new Grid { Margin = new Thickness(0, 0, 0, 14) };   // room for the shadow
            root.Children.Add(card);
            Content = root;
            foreach (var l in new[] { noticeLayer, openLayer }) l.Visibility = Visibility.Collapsed;
            SetLook(true);

            media = new MediaService(Dispatcher);
            battery = new BatteryService(Dispatcher);
            claude = new ClaudeUsage(Dispatcher);
            quick = new QuickSettings(Dispatcher);
            if (!shot) tray = new TrayHost(Dispatcher);

            BuildBar();
            BuildOpen();

            media.Changed += () => { if (!media.IsPlaying) pausedAt = DateTime.Now; RefreshMedia(); RefreshBar(); };
            media.TrackChanged += () => { if (!open && !FullScreen.Active) ShowTrackNotice(); };
            battery.PowerChanged += plugged => ShowBatteryNotice(plugged ? "Cargando" : "Con batería");
            battery.Low += pct => ShowBatteryNotice("Batería baja");
            battery.Changed += () => RefreshBar();
            claude.Changed += () => { RefreshClaude(); RefreshBar(); CheckClaudeAlerts(); };
            quick.Changed += () =>
            {
                if (open && tab == "controls") RefreshControls(false);
                string net = (quick.NetworkIsWifi ? "w:" : "e:") + quick.Network;
                if (net != lastNetwork) { lastNetwork = net; RefreshBar(); }
            };
            if (tray != null) tray.Changed += () => { RefreshApps(); if (open && tab == "apps") Update(); };

            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                Native.AddExStyle(h, Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
                dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            };

            trackTimer.Tick += (s, e) => Track();   // it only runs while the panel is open
            new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (s, e) => Tick(), Dispatcher);

            quick.ReadVolume();
            RefreshAll();
            Dispatcher.BeginInvoke(new Action(async () => { await media.StartAsync(); RefreshAll(); }));
        }

        void RefreshAll() { RefreshMedia(); RefreshClaude(); RefreshShelf(); RefreshBattery(); RefreshTimerPage(); RefreshControls(true); RefreshCalendar(); RefreshApps(); RefreshBar(); }

        /// <summary>Translucent like the Dock, or the solid plate.</summary>
        public void SetLook(bool translucent)
        {
            card.Background = translucent ? PlateGlass : PlateSolid;
            card.BorderBrush = translucent ? BorderGlass : BorderSolid;
        }

        // =================================================================== the card: open, notice, hidden

        /// <summary>Opens the panel on a tab, above that tab's part of the Dock.</summary>
        public void Open(string tabName)
        {
            bool was = open;
            // another part: its own window comes up in its place
            if (was && tab != tabName) cardShown = false;
            tab = tabName;
            open = true;
            if (!was) wasDown = true;   // the click that opens it isn't one outside
            if (!shotMode) trackTimer.Start();
            noticeOn = false;
            if (!was)
            {
                RefreshMedia(); RefreshShelf(); RefreshBattery(); RefreshClaude(); RefreshTimerPage();
                RefreshControls(true); RefreshCalendar(); RefreshApps();
                claude.RefreshIfOld();
            }
            noticeLayer.Visibility = Visibility.Collapsed;
            openLayer.Visibility = Visibility.Visible;
            SelectTab(tab, 0);
            Place(SegmentFor(tab) ?? barHost);
            ShowCard(PageWidth(tab), OpenHeight(tab));
            mode = Mode.Open;
            MarkSegments();
        }

        public void ClosePanel()
        {
            if (!open && mode != Mode.Notice) return;
            open = false;
            noticeOn = false;
            mode = Mode.Hidden;
            HideCard();
            MarkSegments();
        }

        /// <summary>Kept for the pages: the open panel follows the size of its tab.</summary>
        void Update() { if (open) SizeCard(PageWidth(tab), OpenHeight(tab)); }

        /// <summary>Puts the window so that the card stands above the given part of the Dock.</summary>
        void Place(FrameworkElement anchor)
        {
            double sw = SystemParameters.PrimaryScreenWidth, cx = sw - WinW / 2;
            try
            {
                if (anchor != null && PresentationSource.FromVisual(anchor) != null)
                {
                    var p = anchor.PointToScreen(new Point(anchor.ActualWidth / 2, 0));
                    cx = p.X / VisualTreeHelper.GetDpi(anchor).DpiScaleX;
                }
            }
            catch { }
            double cw = open ? PageWidth(tab) : noticeW;
            Left = Math.Round(Math.Max(-(WinW - cw) / 2 + 6, Math.Min(sw - WinW + (WinW - cw) / 2 - 6, cx - WinW / 2)));
            Top = Math.Round(DockTop() - Lift - WinH + 14);
        }

        bool cardShown;

        void ShowCard(double w, double h)
        {
            if (!IsVisible) Show();
            if (!cardShown)
            {
                cardShown = true;
                card.BeginAnimation(WidthProperty, null); card.BeginAnimation(HeightProperty, null);
                card.Width = Math.Round(w); card.Height = Math.Round(h);
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(140)));
                cardMove.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                return;
            }
            card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(100)));
            SizeCard(w, h);
        }

        void SizeCard(double w, double h)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var d = TimeSpan.FromMilliseconds(240);
            card.BeginAnimation(WidthProperty, new DoubleAnimation(Math.Round(w), d) { EasingFunction = ease });
            card.BeginAnimation(HeightProperty, new DoubleAnimation(Math.Round(h), d) { EasingFunction = ease });
        }

        void HideCard()
        {
            cardShown = false;
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120));
            a.Completed += (s, e) => { if (!cardShown) { Hide(); noticeLayer.Visibility = openLayer.Visibility = Visibility.Collapsed; } };
            card.BeginAnimation(OpacityProperty, a);
            cardMove.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, TimeSpan.FromMilliseconds(120)));
        }

        /// <summary>Is the point (screen pixels) on the card or on the Dock's system area?</summary>
        bool Inside(POINT pt)
        {
            foreach (var el in new FrameworkElement[] { card, barHost })
            {
                try
                {
                    if (PresentationSource.FromVisual(el) == null || !el.IsVisible) continue;
                    var a = el.PointToScreen(new Point(0, 0));
                    var b = el.PointToScreen(new Point(el.ActualWidth, el.ActualHeight));
                    if (pt.X >= a.X - 4 && pt.X <= b.X + 4 && pt.Y >= a.Y - 4 && pt.Y <= b.Y + 4) return true;
                }
                catch { }
            }
            return false;
        }

        bool wasDown;
        readonly DispatcherTimer trackTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(50) };
        /// <summary>The Dock is on screen: while it is hidden, its little bars don't move.</summary>
        public bool BarShown = true;

        /// <summary>A click anywhere else closes the panel (our window never takes the focus, so watch the mouse).</summary>
        void Track()
        {
            if (!open) { trackTimer.Stop(); return; }
            if (frozen) return;
            bool down = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0 || (Native.GetAsyncKeyState(0x02) & 0x8000) != 0;
            if (open && down && !wasDown && !modal && !dragging && !sliding && Native.GetCursorPos(out var pt) && !Inside(pt)) ClosePanel();
            if (open && (Native.GetAsyncKeyState(0x1B) & 0x8000) != 0 && !modal) ClosePanel();   // Esc
            wasDown = down;
        }

        bool lastMusicInBar, lastFull;
        int volumeTicks;

        void Tick()
        {
            if (mode == Mode.Notice && DateTime.Now >= noticeUntil) { noticeOn = false; mode = Mode.Hidden; HideCard(); }
            // music finished / paused for a while: the Dock's part goes
            bool m = MusicInBar, f = FullScreen.Active;
            if (m != lastMusicInBar) { lastMusicInBar = m; RefreshBar(); }
            if (f != lastFull) { lastFull = f; if (f) ClosePanel(); }
            TickTimer();
            TickClock();
            // the volume keys: keep the speaker icon in step (every second)
            if (++volumeTicks % 4 == 0 && settings.ShowNetwork) { quick.ReadVolume(); UpdateVolumeGlyph(); }
            if (mode == Mode.Open && tab == "music") TickProgress();
            if (MusicInBar && BarShown) TickEqualizer();
            if (mode == Mode.Open && tab == "controls" && ++controlsTicks % 8 == 0) RefreshControls(controlsTicks % 24 == 0);   // volume keys, Wi‑Fi...
            if (mode == Mode.Open && tab == "calendar" && DateTime.Now.Minute != calendarMinute) RefreshCalendar();
        }

        int controlsTicks;

        /// <summary>Panel height for a tab.</summary>
        double OpenHeight(string t)
        {
            switch (t)
            {
                case "controls": return OpenChrome + 140 + BrightnessHeight();   // 140: everything but the brightness sliders
                case "calendar": return OpenChrome + 238;
                case "apps": return OpenChrome + AppsHeight();
                default: return OpenChrome + 74;
            }
        }

        // =================================================================== the system area in the Dock

        /// <summary>The part that lives in the Dock, at its right end.</summary>
        public FrameworkElement Bar => barHost;

        readonly Border barHost = new Border { Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Bottom };
        readonly StackPanel barRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Stretch };
        readonly List<Shapes.Rectangle> bars = new List<Shapes.Rectangle>();
        readonly List<Border> segments = new List<Border>();
        readonly Random rnd = new Random();
        TextBlock barTimer, barClock, barDate, barVolume;
        string clockText;
        string lastNetwork;

        bool MusicInBar => media.HasSession && (media.IsPlaying || (DateTime.Now - pausedAt).TotalSeconds < 8);
        bool ClaudeInBar => settings.ShowClaude && (claude.Session != null || claude.Error != null);

        void BuildBar()
        {
            barHost.Child = barRow;
            barHost.MouseRightButtonUp += (s, e) => { ShowMenu(null); e.Handled = true; };
            // files dropped on it go to the Bandeja (not to the Dock as apps)
            barHost.AllowDrop = true;
            barHost.DragEnter += (s, e) => { if (!dragging && e.Data.GetDataPresent(DataFormats.FileDrop)) { if (!open || tab != "shelf") Open("shelf"); e.Effects = DragDropEffects.Copy; } e.Handled = true; };
            barHost.DragOver += (s, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            barHost.Drop += OnDrop;
            ThemeMode.Changed += RefreshBar;   // the sun or the moon
        }

        /// <summary>The Dock's size changed: the area is as tall as its icons.</summary>
        public void SetBarHeight(double h) => barHost.Height = h;

        /// <summary>One clickable part of the area: hover like the Windows taskbar, click opens its tab (again: closes it).</summary>
        Border Segment(string openTab, string tip, params UIElement[] parts) =>
            Part(openTab, tip, () => { if (open && tab == openTab) ClosePanel(); else Open(openTab); }, parts);

        /// <summary>A part of the area with its own action on click.</summary>
        Border Part(string openTab, string tip, Action click, params UIElement[] parts)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var p in parts) sp.Children.Add(p);
            var b = new Border { Child = sp, Background = Brushes.Transparent, CornerRadius = new CornerRadius(7), Padding = new Thickness(5, 0, 5, 0), Margin = new Thickness(0, 3, 0, 3), Cursor = Cursors.Hand, Tag = openTab, ToolTip = tip };
            b.MouseEnter += (s, e) => { if (!(open && tab == openTab)) b.Background = HoverBg; };
            b.MouseLeave += (s, e) => MarkSegments();
            b.MouseLeftButtonDown += (s, e) => e.Handled = true;
            b.MouseLeftButtonUp += (s, e) => { click(); e.Handled = true; };
            segments.Add(b);
            return b;
        }

        Border SegmentFor(string t) => segments.FirstOrDefault(s => (string)s.Tag == t);

        /// <summary>The part whose tab is open looks pressed; the others plain (or hovered).</summary>
        void MarkSegments()
        {
            foreach (var s in segments)
                s.Background = open && (string)s.Tag == tab ? Pill : s.IsMouseOver ? HoverBg : Brushes.Transparent;
        }

        /// <summary>Keeps the time in the Dock and in the open panel's header up to date.</summary>
        void TickClock()
        {
            var now = DateTime.Now;
            string t = now.ToString("HH:mm", es);
            if (t == clockText) return;
            clockText = t;
            if (barClock != null) barClock.Text = t;
            if (barDate != null) barDate.Text = now.ToString("dd/MM/yyyy", es);
        }

        string VolumeGlyph() => !quick.HasVolume ? IcMute : quick.Muted || quick.Volume <= 0.001 ? IcMute : quick.Volume < 0.34 ? IcVol1 : quick.Volume < 0.67 ? IcVol2 : IcVol3;

        void UpdateVolumeGlyph()
        {
            if (barVolume == null) return;
            barVolume.Text = VolumeGlyph();
            if (barVolume.Parent is FrameworkElement p && p.Parent is Border seg) seg.ToolTip = NetworkTip();
        }

        string NetworkTip()
        {
            var parts = new List<string>();
            parts.Add(quick.Network == null ? "Sin conexión" : quick.NetworkIsWifi ? "Wi‑Fi: " + quick.Network : quick.Network);
            if (quick.HasVolume) parts.Add("Volumen: " + (quick.Muted ? "silenciado" : Math.Round(quick.Volume * 100) + " %"));
            if (battery.HasBattery) parts.Add("Batería: " + battery.Percent + " %" + (battery.Charging ? " (cargando)" : ""));
            return string.Join("\n", parts);
        }

        /// <summary>
        /// Builds the area again, in the order of the Windows taskbar's right end: what's playing, the timer,
        /// Claude, the tray icons (^), the Bandeja if it has files, light / dark, network / volume / battery, and the time.
        /// </summary>
        void RefreshBar()
        {
            barRow.Children.Clear();
            segments.Clear();
            bars.Clear();
            barTimer = null; barClock = null; barDate = null; barVolume = null;

            if (MusicInBar)
            {
                var art = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), Background = media.Art != null ? (Brush)new ImageBrush(media.Art) { Stretch = Stretch.UniformToFill } : Theme.Br("#2EFFFFFF"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) };
                if (media.Art == null) art.Child = new TextBlock { Text = IcMusic, FontFamily = Theme.IconFont, FontSize = 10, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var eq = new StackPanel { Orientation = Orientation.Horizontal, Height = 14, VerticalAlignment = VerticalAlignment.Center };
                var c = new SolidColorBrush(ThemeMode.Readable(media.ArtColor)); c.Freeze();
                for (int i = 0; i < 3; i++)
                {
                    var r = new Shapes.Rectangle { Width = 2.4, Height = 13, RadiusX = 1.2, RadiusY = 1.2, Margin = new Thickness(0.8, 0, 0.8, 0), Fill = c, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 0.25) };
                    bars.Add(r);
                    eq.Children.Add(r);
                }
                string line = media.Title + (string.IsNullOrEmpty(media.Artist) ? "" : " · " + media.Artist);
                barRow.Children.Add(Segment("music", line, art, eq));
            }

            if (timerEnd != null)
            {
                barTimer = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Warn, VerticalAlignment = VerticalAlignment.Center };
                barRow.Children.Add(Segment("timer", "Temporizador", new TextBlock { Text = IcTimer, FontFamily = Theme.IconFont, FontSize = 13, Foreground = Warn, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, barTimer));
                TickTimer();
            }

            if (ClaudeInBar)
            {
                if (claude.Session != null)
                {
                    double pct = claude.Session.Percent;
                    string tip = "Claude: " + Math.Round(pct) + " % del límite de 5 horas" + (claude.Weekly != null ? "\nSemana: " + Math.Round(claude.Weekly.Percent) + " %" : "");
                    // the ring with the Claude mark inside, then the percent
                    var ring = (Grid)Ring(pct, 19, 2.4, null);
                    ring.Children.Add(Sparkle(8, new Thickness(0)));
                    barRow.Children.Add(Segment("claude", tip, ring,
                        new TextBlock { Text = Math.Round(pct) + "%", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0) }));
                }
                else
                    barRow.Children.Add(Segment("claude", claude.Error ?? "Claude", Sparkle(13, new Thickness(0, 0, 4, 0)), new TextBlock { Text = "–", FontSize = 12, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center }));
            }

            // the tray icons (also the hidden ones) open in the Iconos tab, like the ^ of the taskbar
            barRow.Children.Add(Segment("apps", "Mostrar iconos ocultos", Glyph(IcChevronUp, 10, White)));

            if (settings.Shelf.Count > 0)
                barRow.Children.Add(Segment("shelf", "Bandeja: " + settings.Shelf.Count + (settings.Shelf.Count == 1 ? " archivo" : " archivos"), Glyph(IcTray, 12, White)));

            // one click: all of Windows goes light or dark
            if (settings.ShowTheme)
                barRow.Children.Add(Part("theme", ThemeMode.Light ? "Cambiar al modo oscuro" : "Cambiar al modo claro", ThemeMode.ToggleWindows, Glyph(ThemeMode.Light ? IcSun : IcMoon, 13, White)));

            if (settings.ShowNetwork)
            {
                bool online = quick.Network != null;
                var icons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                icons.Children.Add(Glyph(!online ? IcOffline : quick.NetworkIsWifi ? IcWifi : IcEthernet, 13, online ? White : Bad));
                barVolume = Glyph(VolumeGlyph(), 13, White);
                barVolume.Margin = new Thickness(6, 0, 0, 0);
                barVolume.Width = 15;
                icons.Children.Add(barVolume);
                if (battery.HasBattery)
                {
                    var b = BatteryIcon(battery.Percent, battery.Charging, 0.75);
                    b.Margin = new Thickness(6, 0, 0, 0);
                    icons.Children.Add(b);
                }
                var seg = Segment("controls", NetworkTip(), icons);
                // the wheel on it moves the volume, like on the taskbar's speaker
                seg.MouseWheel += (s, e) =>
                {
                    quick.ReadVolume();
                    double v = Math.Max(0, Math.Min(1, (quick.Muted ? 0 : quick.Volume) + (e.Delta > 0 ? 0.02 : -0.02)));
                    quick.SetVolume(v);
                    UpdateVolumeGlyph();
                    if (open && tab == "controls") RefreshControls(false);
                    e.Handled = true;
                };
                barRow.Children.Add(seg);
            }

            if (settings.ShowClock)
            {
                var now = DateTime.Now;
                barClock = new TextBlock { Text = now.ToString("HH:mm", es), FontSize = 11.5, Foreground = White, HorizontalAlignment = HorizontalAlignment.Right };
                barDate = new TextBlock { Text = now.ToString("dd/MM/yyyy", es), FontSize = 10.5, Foreground = Theme.Br("#C8C8CC"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, -1, 0, 0) };
                var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                lines.Children.Add(barClock);
                lines.Children.Add(barDate);
                var seg = Segment("calendar", es.TextInfo.ToTitleCase(now.ToString("dddd, d 'de' MMMM 'de' yyyy", es)), lines);
                barRow.Children.Add(seg);
            }
            MarkSegments();
        }

        void TickEqualizer()
        {
            foreach (var b in bars)
            {
                double target = media.IsPlaying ? 0.25 + rnd.NextDouble() * 0.75 : 0.2;
                var a = new DoubleAnimation(target, TimeSpan.FromMilliseconds(240)) { EasingFunction = new SineEase() };
                Timeline.SetDesiredFrameRate(a, 15);   // enough for bars this small; each frame draws the Dock again
                ((ScaleTransform)b.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, a);
            }
        }

        // =================================================================== notices (a small card above the area)

        double noticeW;
        bool noticeOn;
        DateTime noticeUntil;

        void ShowNotice(UIElement left, UIElement right, double width, double seconds)
        {
            if (open || shotMode || FullScreen.Active) return;   // the open panel already shows everything
            noticeLayer.Children.Clear();
            if (left is FrameworkElement fl) { fl.HorizontalAlignment = HorizontalAlignment.Left; fl.VerticalAlignment = VerticalAlignment.Center; fl.Margin = new Thickness(14, 0, 0, 0); }
            if (right is FrameworkElement fr) { fr.HorizontalAlignment = HorizontalAlignment.Right; fr.VerticalAlignment = VerticalAlignment.Center; fr.Margin = new Thickness(0, 0, 14, 0); }
            if (left != null) noticeLayer.Children.Add(left);
            if (right != null) noticeLayer.Children.Add(right);
            noticeW = width;
            noticeOn = true;
            noticeUntil = DateTime.Now.AddSeconds(seconds);
            openLayer.Visibility = Visibility.Collapsed;
            noticeLayer.Visibility = Visibility.Visible;
            mode = Mode.Notice;
            Place(barHost);
            ShowCard(noticeW, NoticeH);
        }

        // ---- test mode: Dock.exe --panel-shot file.png music|controls|calendar|apps|claude|timer|shelf|battery ----
        bool frozen;

        public void Shot(string file, string what)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                frozen = true;
                Left = 0; Top = 0;
                switch (what)
                {
                    case "battery": shotMode = false; ShowBatteryNotice("Cargando"); noticeUntil = DateTime.Now.AddMinutes(1); break;
                    case "bartimer": StartTimer(TimeSpan.FromMinutes(25)); break;
                    case "music": case "claude": case "timer": case "shelf": case "controls": case "calendar": case "apps": Open(what); break;
                    default: Open("music"); break;
                }
                Left = 0; Top = 0;
                var t2 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };
                t2.Tick += (s2, e2) =>
                {
                    t2.Stop();
                    double pad = 24;
                    int w = (int)Math.Ceiling(card.ActualWidth + 2 * pad), h = (int)Math.Ceiling(card.ActualHeight + 2 * pad);
                    var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(Math.Max(1, w * 2), Math.Max(1, h * 2), 192, 192, PixelFormats.Pbgra32);
                    var dv = new DrawingVisual();
                    using (var dc = dv.RenderOpen())
                    {
                        dc.DrawRectangle(new LinearGradientBrush(Theme.Col("#8796AB"), Theme.Col("#B7C3D3"), 90), null, new Rect(0, 0, w, h));
                        dc.DrawRectangle(new VisualBrush(card), null, new Rect(pad, pad, card.ActualWidth, card.ActualHeight));
                    }
                    bmp.Render(dv);
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                    using (var f = File.Create(file)) enc.Save(f);
                    Application.Current.Shutdown();
                };
                t2.Start();
            };
            t.Start();
        }

        // =================================================================== shared pieces

        static TextBlock Glyph(string g, double size, Brush fg) => new TextBlock { Text = g, FontFamily = Theme.IconFont, FontSize = size, Foreground = fg, VerticalAlignment = VerticalAlignment.Center };
        static TextBlock Text(string t, double size, Brush fg, bool bold = false) => new TextBlock { Text = t, FontSize = size, Foreground = fg, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

        static FrameworkElement LevelBar(double level, Brush fill, double width)
        {
            var g = new Grid { Width = width, Height = 5 };
            g.Children.Add(new Border { CornerRadius = new CornerRadius(2.5), Background = Theme.Br("#3DFFFFFF") });
            g.Children.Add(new Border { CornerRadius = new CornerRadius(2.5), Background = fill, HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(level > 0 ? 5 : 0, width * Math.Max(0, Math.Min(1, level))) });
            return g;
        }

        void ShowBatteryNotice(string label)
        {
            if (!battery.HasBattery) return;
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            right.Children.Add(Text(battery.Percent + "%", 12, White, true));
            right.Children.Add(new Border { Width = 7 });
            right.Children.Add(BatteryIcon(battery.Percent, battery.Charging, 1.05));
            ShowNotice(Text(label, 12, battery.Charging ? Good : battery.Percent <= 20 ? Bad : White, true), right, 220, 3);
        }

        void ShowTrackNotice()
        {
            var art = new Border { Width = 19, Height = 19, CornerRadius = new CornerRadius(5), Background = media.Art != null ? (Brush)new ImageBrush(media.Art) { Stretch = Stretch.UniformToFill } : Theme.Br("#2EFFFFFF") };
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(art);
            string line = media.Title + (string.IsNullOrEmpty(media.Artist) ? "" : " · " + media.Artist);
            var t = Text(line, 11.5, White, true); t.MaxWidth = 230; t.Margin = new Thickness(9, 0, 0, 0);
            left.Children.Add(t);
            ShowNotice(left, null, 290, 3);
        }

        // =================================================================== the windows (one per part of the area)

        readonly Dictionary<string, FrameworkElement> pages = new Dictionary<string, FrameworkElement>();
        readonly Grid pageHost = new Grid { ClipToBounds = true };
        readonly StackPanel batteryBox = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };

        void BuildOpen()
        {
            pages["music"] = BuildMusicPage();
            pages["controls"] = BuildControlsPage();
            pages["calendar"] = BuildCalendarPage();
            pages["apps"] = BuildAppsPage();
            pages["claude"] = BuildClaudePage();
            pages["timer"] = BuildTimerPage();
            pages["shelf"] = BuildShelfPage();
            foreach (var p in pages.Values) { p.Visibility = Visibility.Collapsed; pageHost.Children.Add(p); }
            pageHost.Margin = new Thickness(12, 12, 12, 12);
            openLayer.Children.Add(pageHost);
        }

        /// <summary>Each window is as wide as what it shows.</summary>
        static double PageWidth(string t)
        {
            switch (t)
            {
                case "controls": return 340;
                case "calendar": return 270;
                case "apps": return 8 * 32 + 26;
                case "claude": return 300;
                case "timer": return 270;
                default: return 300;
            }
        }

        /// <summary>Shows one window's content.</summary>
        void SelectTab(string name, int direction)
        {
            tab = name;
            foreach (var kv in pages) kv.Value.Visibility = kv.Key == name ? Visibility.Visible : Visibility.Collapsed;
            if (name == "claude") claude.RefreshIfOld();
            if (name == "controls") RefreshControls(true);
            if (name == "calendar") { calMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); RefreshCalendar(); }
            if (name == "apps") RefreshApps();
            if (mode == Mode.Open) SizeCard(PageWidth(name), OpenHeight(name));
            MarkSegments();
        }

        static Border IconButton(string glyph, double size, string tip, Action click)
        {
            var b = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Child = new TextBlock { Text = glyph, FontFamily = Theme.IconFont, FontSize = size, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, Cursor = Cursors.Hand };
            b.MouseEnter += (s, e) => b.Background = HoverBg;
            b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonUp += (s, e) => { click(); e.Handled = true; };
            return b;
        }

        FrameworkElement BatteryIcon(int pct, bool charging, double scale = 1)
        {
            var g = new Grid { Width = 25 * scale, Height = 12 * scale, VerticalAlignment = VerticalAlignment.Center };
            var body = new Border { Width = 22 * scale, Height = 12 * scale, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3.2 * scale), BorderBrush = Dim, BorderThickness = new Thickness(1), Padding = new Thickness(1.5 * scale) };
            Brush fill = charging ? Good : pct <= 20 ? Bad : White;
            body.Child = new Border { CornerRadius = new CornerRadius(1.6 * scale), Background = fill, HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(1.5, (22 * scale - 5 * scale) * pct / 100.0) };
            g.Children.Add(body);
            g.Children.Add(new Border { Width = 2 * scale, Height = 4.5 * scale, CornerRadius = new CornerRadius(0, 1, 1, 0), Background = Dim, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center });
            if (charging)
                g.Children.Add(new TextBlock { Text = IcBolt, FontFamily = Theme.IconFont, FontSize = 9 * scale, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6.5 * scale, 0, 0, 0) });
            return g;
        }

        void RefreshBattery()
        {
            batteryBox.Children.Clear();
            if (!battery.HasBattery) return;
            batteryBox.Children.Add(new TextBlock { Text = battery.Percent + "%", FontSize = 11, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            batteryBox.Children.Add(BatteryIcon(battery.Percent, battery.Charging, 0.9));
        }

        // ---------------------------------------------------------------- Música

        readonly Border artBig = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(9), Background = Theme.Br("#1EFFFFFF"), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
        readonly TextBlock songTitle = Text("", 12, White, true), songArtist = Text("", 10.5, Dim);
        readonly TextBlock elapsed = Text("", 9, Faint), remaining = Text("", 9, Faint);
        readonly Grid progress = new Grid { Height = 10, Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(6, 0, 6, 0) };
        readonly Border progressFill = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        Shapes.Path playPausePath;
        readonly Grid mediaContent = new Grid();
        readonly StackPanel nothingPlaying = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

        // art | title/artist | controls, and a thin progress line underneath
        FrameworkElement BuildMusicPage()
        {
            var page = new Grid();
            artBig.MouseLeftButtonUp += (s, e) => media.OpenSourceApp();
            mediaContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mediaContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition());
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.Children.Add(artBig);
            var info = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(songTitle);
            songArtist.Margin = new Thickness(0, 1, 0, 0);
            info.Children.Add(songArtist);
            Grid.SetColumn(info, 1); top.Children.Add(info);

            var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            controls.Children.Add(MediaButton("M16,0 L9,6 L16,12 Z M9,0 L2,6 L9,12 Z M0,0 h2 v12 h-2 z", 11, 26, () => media.Previous(), out _));
            controls.Children.Add(MediaButton("M0,0 L10,6 L0,12 Z", 12, 28, () => media.PlayPause(), out playPausePath));
            controls.Children.Add(MediaButton("M0,0 L7,6 L0,12 Z M7,0 L14,6 L7,12 Z M14,0 h2 v12 h-2 z", 11, 26, () => media.Next(), out _));
            Grid.SetColumn(controls, 2); top.Children.Add(controls);
            mediaContent.Children.Add(top);

            var prog = new Grid { Margin = new Thickness(0, 9, 0, 0) };
            prog.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            prog.ColumnDefinitions.Add(new ColumnDefinition());
            prog.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            elapsed.MinWidth = 26; remaining.MinWidth = 30; remaining.TextAlignment = TextAlignment.Right;
            prog.Children.Add(elapsed);
            progress.Children.Add(new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = Theme.Br("#333336"), VerticalAlignment = VerticalAlignment.Center });
            progress.Children.Add(progressFill);
            progress.MouseLeftButtonUp += (s, e) => { if (progress.ActualWidth > 0) media.Seek(e.GetPosition(progress).X / progress.ActualWidth); };
            Grid.SetColumn(progress, 1); prog.Children.Add(progress);
            Grid.SetColumn(remaining, 2); prog.Children.Add(remaining);
            Grid.SetRow(prog, 1); mediaContent.Children.Add(prog);

            nothingPlaying.Children.Add(new TextBlock { Text = IcMusic, FontFamily = Theme.IconFont, FontSize = 12, Foreground = Faint, VerticalAlignment = VerticalAlignment.Center });
            nothingPlaying.Children.Add(new TextBlock { Text = "No suena nada", FontSize = 11, Foreground = Faint, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            page.Children.Add(mediaContent);
            page.Children.Add(nothingPlaying);
            return page;
        }

        Border MediaButton(string geo, double height, double size, Action click, out Shapes.Path path)
        {
            path = new Shapes.Path { Data = Geometry.Parse(geo), Fill = White, Height = height * 0.75, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = Brushes.Transparent, Child = path, Cursor = Cursors.Hand };
            b.MouseEnter += (s, e) => b.Background = HoverBg;
            b.MouseLeave += (s, e) => { b.Background = Brushes.Transparent; b.RenderTransform = null; };
            b.MouseLeftButtonDown += (s, e) => { b.RenderTransformOrigin = new Point(0.5, 0.5); b.RenderTransform = new ScaleTransform(0.9, 0.9); };
            b.MouseLeftButtonUp += (s, e) => { b.RenderTransform = null; click(); e.Handled = true; };
            return b;
        }

        void RefreshMedia()
        {
            bool has = media.HasSession;
            mediaContent.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            nothingPlaying.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            if (!has) return;
            artBig.Background = media.Art != null ? (Brush)new ImageBrush(media.Art) { Stretch = Stretch.UniformToFill } : Theme.Br("#1EFFFFFF");
            artBig.Child = media.Art == null ? new TextBlock { Text = IcMusic, FontFamily = Theme.IconFont, FontSize = 16, Foreground = Faint, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : null;
            songTitle.Text = media.Title;
            songArtist.Text = media.Artist ?? "";
            playPausePath.Data = Geometry.Parse(media.IsPlaying ? "M0,0 h3.6 v12 h-3.6 z M6.4,0 h3.6 v12 h-3.6 z" : "M0,0 L10,6 L0,12 Z");
            TickProgress();
        }

        void TickProgress()
        {
            var d = media.Duration;
            bool show = media.HasSession && d.TotalSeconds > 1;
            progress.Visibility = elapsed.Visibility = remaining.Visibility = show ? Visibility.Visible : Visibility.Hidden;
            if (!show) return;
            var p = media.Position;
            progressFill.Width = Math.Max(4, progress.ActualWidth * (p.TotalSeconds / d.TotalSeconds));
            elapsed.Text = Time(p);
            remaining.Text = "-" + Time(d - p);
        }

        static string Time(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

        // ---------------------------------------------------------------- Controles (the Windows quick settings)

        class Tile { public Border Root, Circle; public TextBlock Icon; public string Name, State; public bool More; }
        class Slide { public Grid Track; public Border Fill, Knob; public TextBlock Icon; public double Value; }

        Tile wifiTile, btTile, planeTile, accessTile, saverTile, captionsTile;
        Slide volSlide;
        readonly StackPanel brightBox = new StackPanel();
        readonly List<(QuickSettings.Screen Screen, Slide Slide)> brightSlides = new List<(QuickSettings.Screen, Slide)>();
        string brightLayout;
        readonly StackPanel controlsBattery = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock audioName = new TextBlock { FontSize = 9.5, Foreground = Faint, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 190, VerticalAlignment = VerticalAlignment.Center };
        bool sliding;

        FrameworkElement BuildControlsPage()
        {
            var page = new StackPanel();

            var tiles = new UniformGrid { Columns = 6, Rows = 1 };
            wifiTile = MakeTile(IcWifi, "Wi‑Fi", "Wi‑Fi", () => quick.ToggleWifi(), () => QuickSettings.OpenSettings("network-wifi"));
            btTile = MakeTile(IcBluetooth, "Bluetooth", "Bluetooth", () => quick.ToggleBluetooth(), () => QuickSettings.OpenSettings("bluetooth"));
            planeTile = MakeTile(IcAirplane, "Avión", "Modo avión", () => { quick.ToggleAirplane(); DelayedRefresh(); }, () => QuickSettings.OpenSettings("network-airplanemode"));
            accessTile = MakeTile(IcAccess, "Acceso", "Accesibilidad", () => QuickSettings.OpenSettings("easeofaccess"), null);
            saverTile = MakeTile(IcSaver, "Ahorro", "Ahorro de energía", () => QuickSettings.OpenSettings("batterysaver"), null);
            captionsTile = MakeTile(IcCaptions, "Subtítulos", "Subtítulos en directo", () => { quick.ToggleLiveCaptions(); DelayedRefresh(); }, null);
            foreach (var t in new[] { wifiTile, btTile, planeTile, accessTile, saverTile, captionsTile }) tiles.Children.Add(t.Root);
            page.Children.Add(tiles);
            controlsStatus.Margin = new Thickness(6, 4, 6, 0);
            page.Children.Add(controlsStatus);

            page.Children.Add(brightBox);   // one slider per screen, see ShowBrightness
            var volRow = MakeSlider(IcVolume, () => { quick.ToggleMute(); RefreshControls(false); }, v => { quick.SetVolume(v); volSlide.Icon.Text = v <= 0 ? IcMute : IcVolume; }, out volSlide);
            volRow.Margin = new Thickness(4, 8, 4, 0);
            page.Children.Add(volRow);

            var foot = new DockPanel { Margin = new Thickness(6, 12, 2, 0), LastChildFill = true };
            controlsBattery.MouseLeftButtonUp += (s, e) => { QuickSettings.OpenSettings("batterysaver"); e.Handled = true; };
            DockPanel.SetDock(controlsBattery, WDock.Left);
            foot.Children.Add(controlsBattery);
            var gear = IconButton(IcSettings, 11, "Configuración", () => QuickSettings.OpenSettings(""));
            DockPanel.SetDock(gear, WDock.Right);
            foot.Children.Add(gear);
            // the audio device: click to choose another (speakers, headphones, microphone)
            var audioPick = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            audioPick.Children.Add(audioName);
            audioPick.Children.Add(new TextBlock { Text = "", FontFamily = Theme.IconFont, FontSize = 7, Foreground = Faint, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 1, 0, 0) });
            var audioHost = new Border { Child = audioPick, Background = Brushes.Transparent, Cursor = Cursors.Hand, CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 2),
                                         Margin = new Thickness(8, 0, 8, 0), HorizontalAlignment = HorizontalAlignment.Center };
            audioHost.MouseEnter += (s, e) => audioHost.Background = Pill;
            audioHost.MouseLeave += (s, e) => audioHost.Background = Brushes.Transparent;
            audioHost.MouseLeftButtonUp += (s, e) => { ShowAudioMenu(audioHost); e.Handled = true; };
            audioHost.MouseRightButtonUp += (s, e) => { ShowAudioMenu(audioHost); e.Handled = true; };
            foot.Children.Add(audioHost);
            page.Children.Add(foot);
            return page;
        }

        /// <summary>The speakers / headphones to use, and the microphone in a submenu.</summary>
        void ShowAudioMenu(FrameworkElement anchor)
        {
            var m = new ContextMenu();
            var outs = QuickSettings.AudioDevices(true);
            if (outs.Count == 0) AddMenu(m, "No hay salidas de audio", () => { }).IsEnabled = false;
            foreach (var d in outs)
            {
                var mi = AddMenu(m, d.Name, () => { QuickSettings.SetDefaultAudioDevice(d.Id); RefreshControls(false); });
                mi.IsCheckable = true; mi.IsChecked = d.IsDefault;
            }
            var ins = QuickSettings.AudioDevices(false);
            if (ins.Count > 0)
            {
                m.Items.Add(new Separator());
                var mic = new MenuItem { Header = "Micrófono" };
                foreach (var d in ins)
                {
                    var mi = AddMenu(mic, d.Name, () => QuickSettings.SetDefaultAudioDevice(d.Id));
                    mi.IsCheckable = true; mi.IsChecked = d.IsDefault;
                }
                m.Items.Add(mic);
            }
            m.Items.Add(new Separator());
            AddMenu(m, "Configuración de sonido", () => QuickSettings.OpenSettings("sound"));
            OpenMenu(m, anchor);
        }

        /// <summary>Live captions and radios take a moment to change: look again shortly after.</summary>
        void DelayedRefresh()
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            t.Tick += (s, e) => { t.Stop(); RefreshControls(false); };
            t.Start();
        }

        // under the round buttons: the full name and state of the one under the mouse,
        // and otherwise the network and the Bluetooth device
        readonly TextBlock controlsStatus = new TextBlock { FontSize = 10, Foreground = Dim, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Height = 15 };
        Tile hoveredTile;

        /// <summary>A quick-settings button: a round icon (on = blue) with a short name under it.</summary>
        Tile MakeTile(string glyph, string shortName, string fullName, Action toggle, Action more)
        {
            var t = new Tile { Name = fullName };
            t.Icon = new TextBlock { Text = glyph, FontFamily = Theme.IconFont, FontSize = 14, Foreground = White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            t.Circle = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Background = TileOff, Child = t.Icon, HorizontalAlignment = HorizontalAlignment.Center };
            var sp = new StackPanel { Background = Brushes.Transparent };
            sp.Children.Add(t.Circle);
            sp.Children.Add(new TextBlock { Text = shortName, FontSize = 9.5, Foreground = White, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 0) });
            t.Root = new Border { Child = sp, Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(1, 0, 1, 0) };
            t.Root.MouseEnter += (s, e) => { t.Circle.Opacity = 0.8; hoveredTile = t; ShowControlsStatus(); };
            t.Root.MouseLeave += (s, e) => { t.Circle.Opacity = 1; if (hoveredTile == t) hoveredTile = null; ShowControlsStatus(); };
            t.Root.MouseLeftButtonDown += (s, e) => { t.Circle.RenderTransformOrigin = new Point(0.5, 0.5); t.Circle.RenderTransform = new ScaleTransform(0.92, 0.92); };
            t.Root.MouseLeftButtonUp += (s, e) => { t.Circle.RenderTransform = null; toggle(); e.Handled = true; };
            // right click: its page in Configuración (networks, devices)
            if (more != null)
            {
                t.More = true;
                t.Root.MouseRightButtonUp += (s, e) => { more(); e.Handled = true; };
            }
            return t;
        }

        static void SetTile(Tile t, bool on, string state, bool available = true)
        {
            t.Circle.Background = on ? Accent : TileOff;
            t.Icon.Foreground = on ? Brushes.White : White;
            t.State = state;
            t.Root.Opacity = available ? 1 : 0.4;
            t.Root.IsHitTestVisible = available;
        }

        void ShowControlsStatus()
        {
            var t = hoveredTile;
            if (t != null)
            {
                controlsStatus.Text = t.Name + (string.IsNullOrEmpty(t.State) ? "" : ": " + t.State) + (t.More ? "  ·  clic derecho: opciones" : "");
                controlsStatus.Foreground = White;
                return;
            }
            var parts = new List<string>();
            if (quick.Network != null) parts.Add(quick.Network);
            if (quick.BluetoothOn && quick.BluetoothDevice != null) parts.Add(quick.BluetoothDevice);
            controlsStatus.Text = string.Join("  ·  ", parts);
            controlsStatus.Foreground = Dim;
        }

        /// <summary>Icon, then a rounded track you can click or drag, then the value.</summary>
        FrameworkElement MakeSlider(string glyph, Action iconClick, Action<double> changed, out Slide sl)
        {
            var s = sl = new Slide();
            var row = new DockPanel();
            s.Icon = new TextBlock { Text = glyph, FontFamily = Theme.IconFont, FontSize = 13, Foreground = White, Width = 22, VerticalAlignment = VerticalAlignment.Center };
            var iconHost = new Border { Background = Brushes.Transparent, Child = s.Icon, Cursor = iconClick != null ? Cursors.Hand : null };
            if (iconClick != null) iconHost.MouseLeftButtonUp += (o, e) => { iconClick(); e.Handled = true; };
            DockPanel.SetDock(iconHost, WDock.Left);
            row.Children.Add(iconHost);

            s.Track = new Grid { Height = 20, Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(4, 0, 4, 0) };
            s.Track.Children.Add(new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Background = Theme.Br("#3DFFFFFF"), VerticalAlignment = VerticalAlignment.Center });
            s.Fill = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Background = White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            s.Knob = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                                  Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 0, Opacity = 0.5 } };
            s.Track.Children.Add(s.Fill);
            s.Track.Children.Add(s.Knob);
            s.Track.SizeChanged += (o, e) => PlaceSlider(s);

            void Take(MouseEventArgs e)
            {
                double w = s.Track.ActualWidth - 14;
                if (w <= 0) return;
                s.Value = Math.Max(0, Math.Min(1, (e.GetPosition(s.Track).X - 7) / w));
                PlaceSlider(s);
                changed(s.Value);
            }
            s.Track.MouseLeftButtonDown += (o, e) => { sliding = true; s.Track.CaptureMouse(); Take(e); e.Handled = true; };
            s.Track.MouseMove += (o, e) => { if (sliding && s.Track.IsMouseCaptured) Take(e); };
            s.Track.MouseLeftButtonUp += (o, e) => { sliding = false; s.Track.ReleaseMouseCapture(); e.Handled = true; };
            s.Track.LostMouseCapture += (o, e) => sliding = false;
            // the wheel moves the slider in steps of 2 % (instead of changing tab)
            s.Track.MouseWheel += (o, e) => { s.Value = Math.Max(0, Math.Min(1, s.Value + (e.Delta > 0 ? 0.02 : -0.02))); PlaceSlider(s); changed(s.Value); e.Handled = true; };
            row.Children.Add(s.Track);
            return row;
        }

        /// <summary>How tall the brightness sliders are (one per screen, taller with their names).</summary>
        double BrightnessHeight()
        {
            brightBox.Measure(new Size(PageWidth("controls"), double.PositiveInfinity));
            return Math.Ceiling(brightBox.DesiredSize.Height);
        }

        /// <summary>A brightness slider for each screen (laptop and monitors), with its name when there are several.
        /// The rows are only rebuilt when the screens change.</summary>
        void ShowBrightness()
        {
            var screens = quick.Screens;
            string layout = string.Join("|", screens.Select(x => x.Key + "=" + x.Name));
            if (layout != brightLayout && !sliding)
            {
                brightLayout = layout;
                brightBox.Children.Clear();
                brightSlides.Clear();
                bool named = screens.Count > 1;
                foreach (var screen in screens)
                {
                    var sc = screen;
                    var row = MakeSlider(IcSun, null, v => quick.SetBrightness(sc.Key, v), out var sl);
                    row.ToolTip = sc.Name;
                    if (named)
                    {
                        var box = new StackPanel { Margin = new Thickness(4, 6, 4, 0) };
                        box.Children.Add(new TextBlock { Text = sc.Name, FontSize = 9.5, Foreground = Faint, Margin = new Thickness(26, 0, 4, -2), TextTrimming = TextTrimming.CharacterEllipsis });
                        box.Children.Add(row);
                        brightBox.Children.Add(box);
                    }
                    else
                    {
                        row.Margin = new Thickness(4, 8, 4, 0);
                        brightBox.Children.Add(row);
                    }
                    brightSlides.Add((sc, sl));
                }
                Update();   // the panel grows or shrinks with the sliders
            }
            if (sliding) return;
            foreach (var (sc, sl) in brightSlides)
            {
                var now = screens.FirstOrDefault(x => x.Key == sc.Key);
                if (now == null) continue;
                sl.Value = now.Value;
                PlaceSlider(sl);
            }
        }

        static void PlaceSlider(Slide s)
        {
            double w = Math.Max(0, s.Track.ActualWidth - 14);
            s.Knob.Margin = new Thickness(w * s.Value, 0, 0, 0);
            s.Fill.Width = w * s.Value + 7;
        }

        /// <summary>Reads everything again. full: also the slow things (brightness, Bluetooth device).</summary>
        void RefreshControls(bool full)
        {
            if (wifiTile == null) return;
            if (full) { quick.ReadBrightness(); quick.RefreshBluetoothDevice(); }
            quick.ReadVolume();

            string wifiSub = !quick.HasWifi ? (quick.Network ?? "Sin conexión")
                           : !quick.WifiOn ? "Desactivado"
                           : quick.NetworkIsWifi ? quick.Network : "Disponible";
            SetTile(wifiTile, quick.WifiOn, wifiSub, quick.HasWifi);
            SetTile(btTile, quick.BluetoothOn, !quick.HasBluetooth ? "No disponible" : !quick.BluetoothOn ? "Desactivado" : quick.BluetoothDevice ?? "Activado", quick.HasBluetooth);
            SetTile(planeTile, quick.AirplaneOn, quick.AirplaneOn ? "Activado" : null);
            SetTile(accessTile, false, null);
            SetTile(saverTile, quick.EnergySaverOn, quick.EnergySaverOn ? "Activado" : null);
            SetTile(captionsTile, quick.LiveCaptionsOn, quick.LiveCaptionsOn ? "Activados" : null, quick.HasLiveCaptions);
            ShowControlsStatus();

            ShowBrightness();
            volSlide.Track.Parent.SetValue(OpacityProperty, quick.HasVolume ? 1.0 : 0.4);
            if (!sliding) { volSlide.Value = quick.Muted ? 0 : quick.Volume; PlaceSlider(volSlide); }
            volSlide.Icon.Text = quick.Muted || quick.Volume <= 0 ? IcMute : IcVolume;
            audioName.Text = quick.AudioDevice ?? "";
            audioName.ToolTip = quick.AudioDevice;

            controlsBattery.Children.Clear();
            if (battery.HasBattery)
            {
                controlsBattery.Children.Add(BatteryIcon(battery.Percent, battery.Charging, 0.85));
                controlsBattery.Children.Add(new TextBlock { Text = battery.Percent + " %", FontSize = 10.5, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
            }
        }

        // ---------------------------------------------------------------- Calendario

        readonly StackPanel calendarPage = new StackPanel();
        DateTime calMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        int calendarMinute = -1;
        int focusMinutes = 30;

        FrameworkElement BuildCalendarPage() => calendarPage;

        void RefreshCalendar()
        {
            calendarPage.Children.Clear();
            var now = DateTime.Now;
            calendarMinute = now.Minute;

            // today, and the time
            var top = new DockPanel { Margin = new Thickness(4, 0, 4, 0) };
            var clock = Text(now.ToString("HH:mm", es), 12.5, Dim, true);
            DockPanel.SetDock(clock, WDock.Right);
            top.Children.Add(clock);
            top.Children.Add(Text(now.ToString("dddd, d 'de' MMMM", es), 12.5, White, true));
            calendarPage.Children.Add(top);

            // month and arrows
            var head = new DockPanel { Margin = new Thickness(4, 8, 0, 2) };
            var arrows = new StackPanel { Orientation = Orientation.Horizontal };
            arrows.Children.Add(IconButton(IcChevronL, 9, "Mes anterior", () => { calMonth = calMonth.AddMonths(-1); RefreshCalendar(); }));
            arrows.Children.Add(IconButton(IcChevronR, 9, "Mes siguiente", () => { calMonth = calMonth.AddMonths(1); RefreshCalendar(); }));
            DockPanel.SetDock(arrows, WDock.Right);
            head.Children.Add(arrows);
            var month = Text(calMonth.ToString("MMMM 'de' yyyy", es), 11, White, true);
            bool otherMonth = calMonth.Year != now.Year || calMonth.Month != now.Month;
            if (otherMonth) { month.Cursor = Cursors.Hand; month.ToolTip = "Volver a hoy"; month.MouseLeftButtonUp += (s, e) => { calMonth = new DateTime(now.Year, now.Month, 1); RefreshCalendar(); e.Handled = true; }; }
            head.Children.Add(month);
            calendarPage.Children.Add(head);

            var names = new UniformGrid { Columns = 7, Rows = 1 };
            foreach (var d in new[] { "L", "M", "X", "J", "V", "S", "D" })
                names.Children.Add(new TextBlock { Text = d, FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = Faint, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 3) });
            calendarPage.Children.Add(names);
            var grid = new UniformGrid { Columns = 7, Rows = 6, Background = Brushes.Transparent };
            int lead = ((int)calMonth.DayOfWeek + 6) % 7;     // Monday first
            var day = calMonth.AddDays(-lead);
            for (int i = 0; i < 42; i++, day = day.AddDays(1))
            {
                bool inMonth = day.Month == calMonth.Month, today = day.Date == now.Date;
                var cell = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = today ? Accent : Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 1, 0, 1),
                                        Child = new TextBlock { Text = day.Day.ToString(), FontSize = 10.5, FontWeight = today ? FontWeights.SemiBold : FontWeights.Normal,
                                                                Foreground = today ? Brushes.White : inMonth ? White : Faint, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                grid.Children.Add(cell);
            }
            // the wheel over the days changes month (elsewhere it changes tab)
            grid.MouseWheel += (s, e) => { calMonth = calMonth.AddMonths(e.Delta < 0 ? 1 : -1); RefreshCalendar(); e.Handled = true; };
            calendarPage.Children.Add(grid);

            // focus session: a timer of the chosen length
            var focus = new DockPanel { Margin = new Thickness(2, 6, 2, 0) };
            var minus = IconButton(IcMinus, 9, "Menos", () => { focusMinutes = Math.Max(5, focusMinutes - (focusMinutes > 30 ? 15 : 5)); RefreshCalendar(); });
            var plus = IconButton(IcPlus, 9, "Más", () => { focusMinutes = Math.Min(240, focusMinutes + (focusMinutes >= 30 ? 15 : 5)); RefreshCalendar(); });
            var len = new TextBlock { Text = focusMinutes + " min", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = White, Width = 52, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(minus); left.Children.Add(len); left.Children.Add(plus);
            DockPanel.SetDock(left, WDock.Left);
            focus.Children.Add(left);
            var startLabel = new StackPanel { Orientation = Orientation.Horizontal };
            startLabel.Children.Add(Glyph(IcPlay, 9, White));
            startLabel.Children.Add(new TextBlock { Text = timerEnd != null ? "Concentrado…" : "Concentración", FontSize = 11, Foreground = White, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var start = new Border { Height = 24, Padding = new Thickness(10, 0, 11, 0), CornerRadius = new CornerRadius(12), Background = Pill, Cursor = Cursors.Hand, Child = startLabel, HorizontalAlignment = HorizontalAlignment.Right };
            start.MouseEnter += (s, e) => start.Background = Theme.Br("#3AFFFFFF");
            start.MouseLeave += (s, e) => start.Background = Pill;
            start.MouseLeftButtonUp += (s, e) => { StartTimer(TimeSpan.FromMinutes(focusMinutes)); Open("timer"); e.Handled = true; };
            focus.Children.Add(start);
            calendarPage.Children.Add(focus);
        }

        // ---------------------------------------------------------------- Iconos (notification area)

        const int AppsPerRow = 8;
        readonly StackPanel appsPage = new StackPanel();
        readonly WrapPanel appsGrid = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        readonly TextBlock appsTip = new TextBlock { FontSize = 10, Foreground = Dim, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 4, 8, 0), Height = 16 };
        int appsCount;

        FrameworkElement BuildAppsPage()
        {
            appsPage.Children.Add(appsGrid);
            appsPage.Children.Add(appsTip);
            return appsPage;
        }

        double AppsHeight()
        {
            int rows = Math.Max(1, (appsCount + AppsPerRow - 1) / AppsPerRow);
            return Math.Max(74, rows * 32 + 22);
        }

        void RefreshApps()
        {
            appsGrid.Children.Clear();
            var list = tray?.Icons ?? new List<TrayIcon>();
            appsCount = list.Count;
            appsTip.Text = "";
            if (list.Count == 0)
            {
                appsGrid.Children.Add(new TextBlock { Text = tray == null ? "Sin iconos" : "Esperando a los iconos de las apps…", FontSize = 11, Foreground = Faint, Margin = new Thickness(0, 22, 0, 0) });
                return;
            }
            foreach (var ic in list)
            {
                var icon = ic;
                var b = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Cursor = Cursors.Hand,
                                     Child = new Image { Source = icon.Icon, Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                RenderOptions.SetBitmapScalingMode(b.Child, BitmapScalingMode.HighQuality);
                string tip = (icon.Tip ?? "").Replace("\r", "").Replace('\n', ' ');
                b.MouseEnter += (s, e) => { b.Background = HoverBg; appsTip.Text = tip; };
                b.MouseLeave += (s, e) => { b.Background = Brushes.Transparent; appsTip.Text = ""; };
                bool second = false;   // the second click of a double click: send only the double click
                b.MouseLeftButtonDown += (s, e) => { second = e.ClickCount == 2; if (second) TrayHost.Click(icon, false, true); e.Handled = true; };
                b.MouseLeftButtonUp += (s, e) => { if (!second) TrayHost.Click(icon, false, false); e.Handled = true; };
                b.MouseRightButtonUp += (s, e) => { TrayHost.Click(icon, true, false); e.Handled = true; };
                appsGrid.Children.Add(b);
            }
        }

        // ---------------------------------------------------------------- Claude

        readonly Grid claudePage = new Grid { Background = Brushes.Transparent };

        FrameworkElement BuildClaudePage()
        {
            claudePage.Cursor = Cursors.Hand;

            claudePage.MouseLeftButtonUp += (s, e) => claude.Refresh();
            return claudePage;
        }

        void RefreshClaude()
        {
            claudePage.Children.Clear();
            if (!settings.ShowClaude)
            {
                claudePage.Children.Add(new TextBlock { Text = "El uso de Claude está oculto (Ajustes).", FontSize = 11.5, Foreground = Faint, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                return;
            }
            if (claude.Session == null && claude.Weekly == null)
            {
                claudePage.Children.Add(new TextBlock { Text = claude.Error ?? "Cargando…", FontSize = 11.5, Foreground = Faint, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
                return;
            }
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (claude.Session != null) row.Children.Add(UsageBlock(claude.Session, "5 horas"));
            if (claude.Weekly != null) { if (row.Children.Count > 0) row.Children.Add(new Border { Width = 26 }); row.Children.Add(UsageBlock(claude.Weekly, "Semana")); }
            claudePage.Children.Add(row);
        }

        FrameworkElement UsageBlock(ClaudeUsage.Window w, string label)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ring = Ring(w.Percent, 46, 4.5, Math.Round(w.Percent) + "%");
            sp.Children.Add(ring);
            var texts = new StackPanel { Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock { Text = label, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = White });
            string reset = ClaudeUsage.ResetText(w.ResetsAt).Replace("Se reinicia ", "");
            if (reset.Length > 0)
            {
                texts.Children.Add(new TextBlock { Text = "Se reinicia", FontSize = 9.5, Foreground = Faint, Margin = new Thickness(0, 2, 0, 0) });
                texts.Children.Add(new TextBlock { Text = reset, FontSize = 9.5, Foreground = Dim });
            }
            sp.Children.Add(texts);
            return sp;
        }

        static Brush LevelBrush(double pct) => pct >= 90 ? Bad : pct >= 75 ? Warn : ClaudeColor;

        /// <summary>Usage ring; with a label it is drawn in the middle.</summary>
        static FrameworkElement Ring(double pct, double size, double thick, string label)
        {
            var g = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(new Shapes.Ellipse { Stroke = Theme.Br("#3AFFFFFF"), StrokeThickness = thick });
            double f = Math.Max(0, Math.Min(1, pct / 100.0));
            if (f > 0)
            {
                Geometry geo;
                double r = (size - thick) / 2, c = size / 2;
                if (f >= 0.999) geo = new EllipseGeometry(new Point(c, c), r, r);
                else
                {
                    double a = f * 2 * Math.PI;
                    var sg = new StreamGeometry();
                    using (var ctx = sg.Open())
                    {
                        ctx.BeginFigure(new Point(c, c - r), false, false);
                        ctx.ArcTo(new Point(c + r * Math.Sin(a), c - r * Math.Cos(a)), new Size(r, r), 0, f > 0.5, SweepDirection.Clockwise, true, false);
                    }
                    geo = sg;
                }
                g.Children.Add(new Shapes.Path { Data = geo, Stroke = LevelBrush(pct), StrokeThickness = thick, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            }
            if (label != null)
                g.Children.Add(new TextBlock { Text = label, FontSize = size * 0.24, FontWeight = FontWeights.SemiBold, Foreground = White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            return g;
        }

        /// <summary>Small orange eight-ray asterisk used as the Claude mark.</summary>
        static FrameworkElement Sparkle(double size, Thickness margin)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                double r = size / 2;
                for (int i = 0; i < 4; i++)
                {
                    double a = i * Math.PI / 4;
                    c.BeginFigure(new Point(r - r * 0.92 * Math.Cos(a), r - r * 0.92 * Math.Sin(a)), false, false);
                    c.LineTo(new Point(r + r * 0.92 * Math.Cos(a), r + r * 0.92 * Math.Sin(a)), true, false);
                }
            }
            g.Freeze();
            return new Shapes.Path { Data = g, Width = size, Height = size, Stroke = ClaudeColor, StrokeThickness = size * 0.17, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center, Margin = margin };
        }

        readonly Dictionary<string, int> claudeWarned = new Dictionary<string, int>();

        void CheckClaudeAlerts()
        {
            if (!settings.ShowClaude) return;
            void Check(string key, ClaudeUsage.Window w, string what, int[] steps)
            {
                if (w == null) return;
                int last = claudeWarned.TryGetValue(key, out var l) ? l : -1;
                int reached = steps.Where(s => w.Percent >= s).DefaultIfEmpty(0).Max();
                if (last == -1) { claudeWarned[key] = reached; return; }   // first reading: no alert
                if (reached > last)
                {
                    claudeWarned[key] = reached;
                    var left = new StackPanel { Orientation = Orientation.Horizontal };
                    left.Children.Add(Sparkle(14, new Thickness(0)));
                    left.Children.Add(new TextBlock { Text = Math.Round(w.Percent) + "% " + what, FontSize = 12, Foreground = White, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
                    ShowNotice(left, Ring(w.Percent, 17, 3.2, null), 260, 5);
                }
                else if (reached < last) claudeWarned[key] = reached;   // window reset
            }
            Check("5h", claude.Session, "del límite de 5 h", new[] { 75, 90, 100 });
            Check("7d", claude.Weekly, "del límite semanal", new[] { 80, 95, 100 });
        }

        // ---------------------------------------------------------------- Temporizador

        readonly Grid timerPage = new Grid();
        DateTime? timerEnd;
        TimeSpan timerTotal;
        TextBlock timerBig;
        FrameworkElement timerBar;

        FrameworkElement BuildTimerPage() => timerPage;

        void RefreshTimerPage()
        {
            timerPage.Children.Clear();
            timerBig = null; timerBar = null;
            if (timerEnd != null)
            {
                var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                timerBig = new TextBlock { FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Warn, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(timerBig);
                var cancel = IconButton(IcClose, 11, "Cancelar", () => { timerEnd = null; RefreshTimerPage(); RefreshBar(); Update(); });
                cancel.Margin = new Thickness(12, 0, 0, 0);
                row.Children.Add(cancel);
                sp.Children.Add(row);
                timerBar = new Grid { Width = 180, Height = 3, Margin = new Thickness(0, 8, 0, 0) };
                sp.Children.Add(timerBar);
                timerPage.Children.Add(sp);
                TickTimer();
                return;
            }
            var chips = new UniformGrid { Columns = 4, Rows = 2, VerticalAlignment = VerticalAlignment.Center };
            foreach (int m in new[] { 1, 5, 10, 15, 25, 45, 60 }) chips.Children.Add(Chip(m + "m", () => StartTimer(TimeSpan.FromMinutes(m))));
            chips.Children.Add(Chip("+", AskTimer));
            timerPage.Children.Add(chips);
        }

        Border Chip(string text, Action click)
        {
            var b = new Border { Height = 24, MinWidth = 34, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(2.5), CornerRadius = new CornerRadius(12), Background = Pill, Cursor = Cursors.Hand,
                                 Child = new TextBlock { Text = text, FontSize = 11, Foreground = White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            b.MouseEnter += (s, e) => b.Background = Theme.Br("#3AFFFFFF");
            b.MouseLeave += (s, e) => b.Background = Pill;
            b.MouseLeftButtonUp += (s, e) => { click(); e.Handled = true; };
            return b;
        }

        void AskTimer()
        {
            modal = true;
            try
            {
                string t = MacDialog.Prompt("Temporizador", "¿Cuántos minutos? (por ejemplo 45 o 1:30)", "20", "Empezar");
                if (t == null) return;
                t = t.Trim().Replace(',', '.');
                TimeSpan span;
                if (t.Contains(":") && TimeSpan.TryParseExact(t, new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out span)) { }
                else if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double min) && min > 0) span = TimeSpan.FromMinutes(min);
                else return;
                StartTimer(span);
            }
            finally { modal = false; }
        }

        void StartTimer(TimeSpan span)
        {
            timerTotal = span;
            timerEnd = DateTime.Now + span;
            RefreshTimerPage();
            RefreshBar();
            Update();
        }

        void TickTimer()
        {
            if (timerEnd == null) return;
            var left = timerEnd.Value - DateTime.Now;
            if (left <= TimeSpan.Zero)
            {
                timerEnd = null;
                RefreshTimerPage();
                RefreshBar();
                TimerDone();
                return;
            }
            string s = Time(TimeSpan.FromSeconds(Math.Ceiling(left.TotalSeconds)));
            if (barTimer != null) barTimer.Text = s;
            if (timerBig != null) timerBig.Text = s;
            if (timerBar is Grid g)
            {
                g.Children.Clear();
                g.Children.Add(LevelBar(1 - left.TotalSeconds / Math.Max(1, timerTotal.TotalSeconds), Warn, 180));
            }
        }

        void TimerDone()
        {
            try
            {
                string wav = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Alarm01.wav");
                if (File.Exists(wav)) new SoundPlayer(wav).Play(); else SystemSounds.Exclamation.Play();
            }
            catch { }
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(Glyph(IcTimer, 13, Warn));
            left.Children.Add(new TextBlock { Text = "Tiempo", FontSize = 12, Foreground = White, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            ShowNotice(left, Text(Time(timerTotal), 12, Dim), 200, 8);
            Update();
        }

        // ---------------------------------------------------------------- Bandeja (files)

        readonly Grid shelfPage = new Grid();
        readonly WrapPanel shelfItems = new WrapPanel();
        readonly Border shelfEmpty = new Border();
        Grid shelfList;
        bool dragging;

        FrameworkElement BuildShelfPage()
        {
            var hint = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            hint.Children.Add(new TextBlock { Text = IcUpload, FontFamily = Theme.IconFont, FontSize = 14, Foreground = Faint, HorizontalAlignment = HorizontalAlignment.Center });
            hint.Children.Add(new TextBlock { Text = "Arrastra archivos aquí", FontSize = 10.5, Foreground = Faint, Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
            shelfEmpty.Child = hint;
            shelfEmpty.CornerRadius = new CornerRadius(10);
            shelfEmpty.BorderThickness = new Thickness(1.2);
            shelfEmpty.BorderBrush = new VisualBrush { Visual = new Shapes.Rectangle { StrokeDashArray = new DoubleCollection { 4, 3 }, Stroke = Faint, StrokeThickness = 1.2, RadiusX = 10, RadiusY = 10, Width = 276, Height = 74 } };
            shelfPage.Children.Add(shelfEmpty);

            shelfList = new Grid();
            shelfList.ColumnDefinitions.Add(new ColumnDefinition());
            shelfList.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            shelfList.Children.Add(new ScrollViewer { Content = shelfItems, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            var clear = IconButton(IcDelete, 12, "Vaciar la bandeja", () => { settings.Shelf.Clear(); settings.Save(); RefreshShelf(); });
            clear.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(clear, 1);
            shelfList.Children.Add(clear);
            shelfPage.Children.Add(shelfList);
            return shelfPage;
        }

        void RefreshShelf()
        {
            settings.Shelf.RemoveAll(p => !File.Exists(p) && !Directory.Exists(p));
            shelfItems.Children.Clear();
            foreach (var p in settings.Shelf) shelfItems.Children.Add(ShelfItem(p));
            bool empty = settings.Shelf.Count == 0;
            shelfEmpty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            shelfList.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            if (empty != (segments.FirstOrDefault(x => (string)x.Tag == "shelf") == null)) RefreshBar();
        }

        FrameworkElement ShelfItem(string path)
        {
            var sp = new StackPanel { Width = 54, Margin = new Thickness(0, 0, 3, 3), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            ImageSource icon = null;
            try { icon = Directory.Exists(path) ? Art.Folder() : ShellImages.ForFile(path, 64); } catch { }
            sp.Children.Add(new Image { Source = icon, Width = 28, Height = 28, Margin = new Thickness(0, 1, 0, 2) });
            sp.Children.Add(new TextBlock { Text = Path.GetFileName(path.TrimEnd('\\')), FontSize = 9.5, Foreground = White, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });

            Point down = new Point(); bool pressed = false;
            sp.MouseLeftButtonDown += (s, e) => { down = e.GetPosition(sp); pressed = true; if (e.ClickCount == 2) OpenFile(path); };
            sp.MouseLeftButtonUp += (s, e) => pressed = false;
            sp.MouseMove += (s, e) =>
            {
                if (!pressed || e.LeftButton != MouseButtonState.Pressed) return;
                var p = e.GetPosition(sp);
                if (Math.Abs(p.X - down.X) < 4 && Math.Abs(p.Y - down.Y) < 4) return;
                pressed = false;
                dragging = true;
                try
                {
                    var data = new DataObject(DataFormats.FileDrop, new[] { path });
                    var result = DragDrop.DoDragDrop(sp, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
                    if (result == DragDropEffects.Move) { settings.Shelf.Remove(path); settings.Save(); RefreshShelf(); }
                }
                finally { dragging = false; }
            };
            sp.MouseRightButtonUp += (s, e) =>
            {
                var m = new ContextMenu();
                AddMenu(m, "Abrir", () => OpenFile(path));
                AddMenu(m, "Mostrar en la carpeta", () => { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch { } });
                AddMenu(m, "Quitar de la bandeja", () => { settings.Shelf.Remove(path); settings.Save(); RefreshShelf(); });
                OpenMenu(m, sp);
                e.Handled = true;
            };
            return sp;
        }

        static void OpenFile(string path)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
        }

        void OnDragEnter(object sender, DragEventArgs e)
        {
            if (dragging) return;   // our own item being dragged out
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            if (!open || tab != "shelf") Open("shelf");
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }

        void OnDrop(object sender, DragEventArgs e)
        {
            if (dragging || !(e.Data.GetData(DataFormats.FileDrop) is string[] files)) return;
            foreach (var f in files)
                if (!settings.Shelf.Contains(f, StringComparer.OrdinalIgnoreCase)) settings.Shelf.Add(f);
            settings.Save();
            RefreshShelf();
            e.Handled = true;
        }

        // =================================================================== settings menu

        void ShowMenu(FrameworkElement anchor)
        {
            var m = new ContextMenu();
            var cl = AddMenu(m, "Mostrar el uso de Claude", () => { settings.ShowClaude = !settings.ShowClaude; settings.Save(); RefreshClaude(); RefreshBar(); });
            cl.IsCheckable = true; cl.IsChecked = settings.ShowClaude;
            var nw = AddMenu(m, "Mostrar red, volumen y batería", () => { settings.ShowNetwork = !settings.ShowNetwork; settings.Save(); RefreshBar(); });
            nw.IsCheckable = true; nw.IsChecked = settings.ShowNetwork;
            var th = AddMenu(m, "Mostrar el botón de modo claro u oscuro", () => { settings.ShowTheme = !settings.ShowTheme; settings.Save(); RefreshBar(); });
            th.IsCheckable = true; th.IsChecked = settings.ShowTheme;
            var ck = AddMenu(m, "Mostrar la hora y la fecha", () => { settings.ShowClock = !settings.ShowClock; settings.Save(); RefreshBar(); });
            ck.IsCheckable = true; ck.IsChecked = settings.ShowClock;
            OpenMenu(m, anchor);
        }

        void OpenMenu(ContextMenu m, FrameworkElement anchor)
        {
            if (anchor != null) { m.PlacementTarget = anchor; m.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; }
            else m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            modal = true;
            m.Closed += (s, e) => modal = false;
            m.IsOpen = true;
            MenuWatch.Watch(m);
        }

        static MenuItem AddMenu(ItemsControl m, string header, Action a)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (s, e) => a();
            m.Items.Add(mi);
            return mi;
        }
    }
}
