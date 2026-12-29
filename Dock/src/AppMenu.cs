using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MacWin.Dock
{
    /// <summary>
    /// The Dock's own apps menu, instead of the Start menu: a search box, the most used apps, all of them,
    /// and settings / power at the bottom. It opens in the middle of the screen, above the Dock, with the "Apps" icon or the Windows key.
    /// The list and its icons are read in the background, so opening it is only showing a window.
    /// </summary>
    public class AppMenu : Window
    {
        const int Columns = 7;
        const double CellW = 88, CellH = 100, IconSide = 46, CardW = Columns * CellW + 36, CardH = 580, Shadow = 24, Lift = 10;

        static readonly Brush PlateGlass = Frozen(new LinearGradientBrush(Theme.Col("#F02A2A2E"), Theme.Col("#F5161618"), 90));
        static readonly Brush PlateSolid = Theme.Br("#FF1C1C1E");
        static readonly Brush Selected = Theme.Br("#2EFFFFFF");
        static Brush Frozen(Brush b) { b.Freeze(); return b; }

        class App
        {
            public string Id, Name, Plain;
            /// <summary>First letters of its words: "vsc" finds Visual Studio Code.</summary>
            public string Initials;
            public string[] Words;
            /// <summary>What it is for: "navegador" finds Chrome.</summary>
            public string[] About;
            public DockPin Info;
        }

        class Cell
        {
            public App App;
            public Border Root;
            public Image Img;
            public Action Run;
        }

        readonly DockSettings settings;
        readonly Func<double> dockTop;
        readonly Action pinsChanged;
        readonly Border card = new Border { Width = CardW, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Margin = new Thickness(Shadow) };
        // what moves and fades: the card with its shadow, as one picture
        readonly Grid stage = new Grid { Opacity = 0 };
        readonly TranslateTransform cardMove = new TranslateTransform();
        readonly TextBox box = new TextBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, FontSize = 15, VerticalContentAlignment = VerticalAlignment.Center };
        readonly TextBlock hint = new TextBlock { Text = "Buscar apps, ajustes y archivos", FontSize = 15, Foreground = Theme.TextFaint, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 0, 0) };
        readonly StackPanel body = new StackPanel();
        readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Padding = new Thickness(0) };

        readonly List<Cell> cells = new List<Cell>();
        Cell selected;
        List<App> apps = new List<App>();
        // what is found besides the apps: their tasks, and Windows' settings (null until they are read)
        List<MenuSearch.Item> tasks = new List<MenuSearch.Item>(), windows;
        readonly DispatcherTimer filesTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
        StackPanel filesPanel;
        /// <summary>The first of the last rows: files go before it.</summary>
        Cell tail;
        /// <summary>The selection was moved by hand: results that come later leave it alone.</summary>
        bool moved;
        readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        DateTime readAt = DateTime.MinValue;
        bool reading, holdOpen;
        double dpi = 1;
        Point lastMouse;

        public bool IsOpen { get; private set; }

        /// <param name="dockTop">Screen y (DIPs) of the top of the Dock at rest.</param>
        public AppMenu(DockSettings settings, Func<double> dockTop, Action pinsChanged)
        {
            this.settings = settings; this.dockTop = dockTop; this.pinsChanged = pinsChanged;
            Theme.ApplyWindowDefaults(this);
            Title = "Apps";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            UseLayoutRounding = true;
            Width = CardW + 2 * Shadow;
            Left = -10000; Top = -10000;
            foreach (UIElement e in new UIElement[] { this, card, body, scroll }) RenderOptions.SetClearTypeHint(e, ClearTypeHint.Enabled);

            stage.RenderTransform = cardMove;
            stage.Children.Add(card);
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = 0.4 };
            card.Child = Build();
            Content = stage;

            SourceInitialized += (s, e) =>
            {
                Native.AddExStyle(new WindowInteropHelper(this).Handle, Native.WS_EX_TOOLWINDOW);
                dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            };
            Deactivated += (s, e) => { if (!holdOpen) CloseMenu(); };
            box.TextChanged += (s, e) => { hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Fill(); };
            PreviewKeyDown += OnKey;
            filesTimer.Tick += (s, e) => { filesTimer.Stop(); FindFiles(); };
        }

        // =================================================================== layout

        UIElement Build()
        {
            var search = new DockPanel();
            var glass = Theme.Glyph(Theme.G_Search, 14, Theme.TextDim);
            search.Children.Add(glass);
            var field = new Grid { Margin = new Thickness(6, 0, 0, 0) };
            field.Children.Add(box);
            field.Children.Add(hint);
            search.Children.Add(field);
            var searchBox = new Border { Height = 38, CornerRadius = new CornerRadius(10), Background = Theme.Br("#1AFFFFFF"), Padding = new Thickness(12, 0, 8, 0), Margin = new Thickness(18, 16, 18, 8), Child = search };

            // the rounded box around it is the field: the text box itself goes without a frame
            var bare = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            bare.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            box.Template = new ControlTemplate(typeof(TextBox)) { VisualTree = bare };

            scroll.Content = body;
            body.Margin = new Thickness(17, 0, 0, 8);

            var foot = new DockPanel { LastChildFill = false, Margin = new Thickness(18, 6, 12, 8) };
            var who = new TextBlock { Text = Demo ? "Usuario" : Environment.UserName, Foreground = Theme.TextDim, VerticalAlignment = VerticalAlignment.Center };
            foot.Children.Add(who);
            var power = FootButton(Theme.G_Power, "Energía", null);
            power.MouseLeftButtonUp += (s, e) => { PowerMenu(power); e.Handled = true; };
            var conf = FootButton(Theme.G_Settings, "Configuración de Windows", () => Start("ms-settings:"));
            DockPanel.SetDock(power, System.Windows.Controls.Dock.Right);
            DockPanel.SetDock(conf, System.Windows.Controls.Dock.Right);
            foot.Children.Add(power);
            foot.Children.Add(conf);
            var footBox = new Border { BorderBrush = Theme.Br("#14FFFFFF"), BorderThickness = new Thickness(0, 1, 0, 0), Child = foot };

            var g = new DockPanel();
            DockPanel.SetDock(searchBox, System.Windows.Controls.Dock.Top);
            DockPanel.SetDock(footBox, System.Windows.Controls.Dock.Bottom);
            g.Children.Add(searchBox);
            g.Children.Add(footBox);
            g.Children.Add(scroll);
            return g;
        }

        Border FootButton(string glyph, string tip, Action a)
        {
            var b = new Border { Width = 34, Height = 32, CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip, Child = Theme.Glyph(glyph, 15) };
            b.MouseEnter += (s, e) => b.Background = Theme.Br("#1FFFFFFF");
            b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            if (a != null) b.MouseLeftButtonUp += (s, e) => { CloseMenu(); a(); e.Handled = true; };
            return b;
        }

        void PowerMenu(FrameworkElement at)
        {
            var m = new ContextMenu();
            Item(m, "Bloquear", () => Native.LockWorkStation());
            Item(m, "Suspender", () => Native.SetSuspendState(false, false, false));
            Item(m, "Cerrar sesión", () => Shutdown("/l"));
            m.Items.Add(new Separator());
            Item(m, "Reiniciar", () => Shutdown("/r /t 0"));
            // /hybrid: the same shutdown as the Start menu's (fast startup). Without /f, apps can still ask to save.
            Item(m, "Apagar", () => Shutdown("/s /hybrid /t 0"));
            OpenContext(m, at);
        }

        static void Shutdown(string args)
        {
            try { Process.Start(new ProcessStartInfo("shutdown.exe", args) { UseShellExecute = false, CreateNoWindow = true }); } catch { }
        }

        /// <summary>An option of a menu: closes the apps menu and does it.</summary>
        void Item(ContextMenu m, string text, Action a, bool keepOpen = false)
        {
            var mi = new MenuItem { Header = text };
            mi.Click += (s, e) => { if (!keepOpen) CloseMenu(); a(); };
            m.Items.Add(mi);
        }

        void OpenContext(ContextMenu m, FrameworkElement at)
        {
            holdOpen = true;
            m.Closed += (s, e) => { holdOpen = false; if (IsOpen && !IsActive) CloseMenu(); else if (IsOpen) box.Focus(); };
            m.PlacementTarget = at;
            m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            m.IsOpen = true;
        }

        // =================================================================== opening and closing

        public void Toggle() { if (IsOpen) CloseMenu(); else Open(); }

        int run;
        string filledFor;

        /// <summary>What the tiles depend on: if it is the same, the ones already made are used.</summary>
        string Look() => string.Join("|", settings.IconShape, settings.IconTile, settings.IconFill, settings.Pins.Count);

        public void Open(string query = "")
        {
            if (IsOpen) return;
            IsOpen = true;
            run++;
            card.Background = settings.Translucent ? PlateGlass : PlateSolid;
            card.BorderBrush = Theme.Br(settings.Translucent ? "#38FFFFFF" : "#3A3A3C");
            Place();
            Native.GetCursorPos(out var pt);
            lastMouse = new Point(pt.X, pt.Y);

            if (box.Text != query) box.Text = query; else if (filledFor != Look()) Fill();
            scroll.ScrollToTop();
            Show();
            if (!DockApp.ShotMode) Native.Activate(new WindowInteropHelper(this).Handle);
            box.Focus();
            Keyboard.Focus(box);
            // the animation starts once everything is laid out and drawn, so its first frames aren't lost
            int mine = run;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { if (mine == run) Animate(1, 0, 150, null); }));
            // something installed or removed since the last time shows up a moment later
            if ((DateTime.Now - readAt).TotalSeconds > 30)
            {
                var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                later.Tick += (s, e) => { later.Stop(); Read(); };
                later.Start();
            }
        }

        /// <summary>In the middle of the screen, a little above the Dock.</summary>
        void Place()
        {
            double top = dockTop();
            card.Height = Math.Round(Math.Min(CardH, top - Lift - 12));
            Height = card.Height + 2 * Shadow;
            Left = Math.Round((SystemParameters.PrimaryScreenWidth - Width) / 2);
            Top = Math.Round(top - Lift - card.Height - Shadow);
        }

        /// <summary>Fades and slides the menu. Meanwhile it is one picture: its icons and shadow aren't drawn again in each frame.</summary>
        void Animate(double opacity, double y, int ms, Action done)
        {
            int mine = run;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            stage.CacheMode = new BitmapCache(dpi) { EnableClearType = true, SnapsToDevicePixels = true };
            var fade = new DoubleAnimation(opacity, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease };
            fade.Completed += (s, e) => { if (mine != run) return; stage.CacheMode = null; done?.Invoke(); };
            stage.BeginAnimation(OpacityProperty, fade);
            cardMove.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
        }

        public void CloseMenu()
        {
            if (!IsOpen) return;
            IsOpen = false;
            int mine = ++run;
            // Windows keeps the last picture of a hidden window and shows it when it comes back:
            // it is hidden only once it has been drawn empty, or the next opening would flash
            Animate(0, 12, 90, () => Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
            {
                if (mine != run) return;
                Hide();
                // ready for the next time
                if (box.Text.Length > 0) box.Text = ""; else Fill();
            })));
        }

        /// <summary>Makes the window and its tiles before they are needed, so that the first opening is as quick as the rest.</summary>
        void Prepare()
        {
            if (IsOpen || DockApp.ShotMode) return;
            new WindowInteropHelper(this).EnsureHandle();
            cardMove.Y = 12;
            Place();
            Fill();
            stage.Measure(new Size(Width, Height));
            stage.Arrange(new Rect(0, 0, Width, Height));
        }

        // =================================================================== the list of apps

        /// <summary>Reads the installed apps and their icons in the background.</summary>
        public void Read()
        {
            if (reading) return;
            reading = true;
            var have = new HashSet<string>(icons.Keys, StringComparer.OrdinalIgnoreCase);
            int px = Math.Max(96, (int)(IconSide * dpi * 2));
            var t = new Thread(() =>
            {
                try
                {
                    var list = TaskbarPins.StartApps()
                        .Where(a => !AppCatalog.IsNoise(a.Name, a.AppId) && (!Demo || DemoApps.Contains(a.Name)))
                        .GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                        .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                        .Select(a =>
                        {
                            string plain = MenuSearch.PlainText(a.Name);
                            var words = MenuSearch.Words(plain);
                            return new App { Id = a.AppId, Name = a.Name, Plain = plain, Words = words, Initials = string.Concat(words.Select(w => w[0])), About = MenuSearch.About(plain, a.Path), Info = a };
                        })
                        .ToList();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (list.Count == 0) return;
                        bool same = list.Select(a => a.Id).SequenceEqual(apps.Select(a => a.Id));
                        apps = list;
                        readAt = DateTime.Now;
                        if (same) return;
                        if (IsOpen) Fill(); else Prepare();
                    }));
                    var inside = Demo ? new List<MenuSearch.Item>() : MenuSearch.ReadTasks(list.Select(a => new KeyValuePair<string, string>(a.Id, a.Name)));
                    var conf = windows ?? MenuSearch.ReadSettings();   // these don't change while the Dock is open
                    Dispatcher.BeginInvoke(new Action(() => { tasks = inside; if (conf.Count > 0) windows = conf; }));
                    if (!Demo) new Thread(MenuSearch.ReadFiles) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
                    foreach (var a in list.Where(a => !have.Contains(a.Id)))
                    {
                        var img = (Minecraft.IsLauncherOrGame(a.Info.Path) ? Minecraft.Icon() : null) ?? ShellImages.Get(@"shell:AppsFolder\" + a.Id, px);
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                        {
                            icons[a.Id] = img;
                            foreach (var c in cells) if (c.App?.Id == a.Id) c.Img.Source = Picture(c.App);
                        }));
                    }
                }
                catch (Exception e) { DockApps.LogError("Menú de apps: " + e); }
                finally { Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => reading = false)); }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
            t.SetApartmentState(ApartmentState.STA);   // the shell's objects need it
            t.Start();
        }

        /// <summary>The icon in the Dock's style; an app pinned with its own picture shows it here too.</summary>
        ImageSource Picture(App a)
        {
            var own = PinOf(a)?.Icon;
            ImageSource raw = own != null ? DockApps.Picture(own) : null;
            if (raw == null && !icons.TryGetValue(a.Id, out raw)) return null;   // still loading
            return DockIcons.Make(raw, a.Name, settings.IconShape, settings.IconTile, (int)Math.Round(IconSide * dpi * (DockApp.ShotMode ? 2 : 1)), settings.IconFill);
        }

        /// <summary>The Dock's pin of this app, if it is in the Dock.</summary>
        DockPin PinOf(App a)
        {
            var mine = ToPin(a);
            return settings.Pins.FirstOrDefault(p =>
                p.AppId != null && string.Equals(p.AppId, a.Id, StringComparison.OrdinalIgnoreCase) ||
                p.Path != null && string.Equals(p.Path, mine.Path, StringComparison.OrdinalIgnoreCase) && (p.Args ?? "") == (mine.Args ?? ""));
        }

        static DockPin ToPin(App a)
        {
            var i = a.Info;
            bool program = i.Path != null && File.Exists(i.Path);
            // for a plain program its id is only its path, or one Windows made up: its windows don't carry it
            bool realId = !a.Id.Contains("\\") && !a.Id.StartsWith("Microsoft.AutoGenerated", StringComparison.OrdinalIgnoreCase);
            if (!program) return new DockPin { Name = a.Name, AppId = a.Id };
            return new DockPin { Name = a.Name, Path = i.Path, Args = string.IsNullOrEmpty(i.Args) ? null : i.Args, AppId = realId ? a.Id : null };
        }

        // =================================================================== what is shown

        void Fill()
        {
            filledFor = Look();
            body.Children.Clear();
            cells.Clear();
            selected = null;
            moved = false;
            filesPanel = null;
            filesTimer.Stop();
            string q = MenuSearch.PlainText(box.Text.Trim());
            if (q.Length == 0)
            {
                var top = Frequent();
                if (top.Count > 0) Section("Más usadas", top);
                Section("Todas las apps", apps);
            }
            else
            {
                string text = box.Text.Trim();
                var asked = MenuSearch.Asked(q);
                var found = apps.Select(a => new { a, s = Score(a, q, asked) }).Where(x => x.s > 0)
                    .OrderByDescending(x => x.s).ThenByDescending(x => Usage.Of(x.a.Id)).ThenBy(x => x.a.Name.Length).ToList();
                if (found.Count == 0)   // perhaps a slip: "exel", "sptify"
                    found = apps.Select(a => new { a, s = asked.All(t => a.Words.Any(w => MenuSearch.Near(t, w))) ? 30 : 0 }).Where(x => x.s > 0)
                        .OrderByDescending(x => Usage.Of(x.a.Id)).Take(Columns).ToList();
                // the ones only related with the search, a couple of rows at most
                int named = found.Count(x => x.s >= ByName);
                var show = found.Take(Math.Max(named, 2 * Columns)).Select(x => x.a).ToList();
                var inside = MenuSearch.Best(tasks.Where(t => q.Length >= 3), q, asked, 5, out _);
                var conf = MenuSearch.Best(windows ?? new List<MenuSearch.Item>(), q, asked, 5, out int confTop);

                // "bluetooth" is a setting before anything an app may have to do with it
                bool confFirst = named == 0 && confTop >= 100;
                if (confFirst) Rows("Configuración", conf);
                if (show.Count > 0) Section("Apps", show);
                Rows("En tus apps", inside);
                if (!confFirst) Rows("Configuración", conf);
                body.Children.Add(filesPanel = new StackPanel());
                tail = Row("Buscar archivos con «" + text + "»", null, Theme.G_Folder, () => SearchFiles(text), body);
                Row("Buscar «" + text + "» en Google", null, Theme.G_Search, () => Start("https://www.google.com/search?q=" + Uri.EscapeDataString(text)), body);
                if (!Demo) filesTimer.Start();
            }
            if (cells.Count > 0) Select(cells[0], false);
            scroll.ScrollToTop();
        }

        /// <summary>Looks for the files in the background and adds them when they come, if the search is still the same.</summary>
        void FindFiles()
        {
            var panel = filesPanel;
            string plain = MenuSearch.PlainText(box.Text.Trim());
            int px = (int)Math.Round(RowIcon * dpi * (DockApp.ShotMode ? 2 : 1));
            var t = new Thread(() =>
            {
                var files = MenuSearch.Files(plain, MenuSearch.Asked(plain), 6).Select(f => new { path = f, img = ShellImages.ForFile(f, px) }).ToList();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (files.Count == 0 || panel == null || panel != filesPanel) return;
                    bool nothing = !moved && selected == tail;
                    panel.Children.Add(Heading("Archivos"));
                    int at = cells.IndexOf(tail);
                    foreach (var f in files)
                    {
                        var c = Row(Path.GetFileName(f.path), Path.GetFileName(Path.GetDirectoryName(f.path)), null, () => Start(f.path), panel, at++);
                        c.Img.Source = f.img;
                        c.Root.ToolTip = f.path;
                        c.Root.MouseRightButtonUp += (s, e) =>
                        {
                            Select(c, false);
                            var m = new ContextMenu();
                            Item(m, "Abrir", c.Run);
                            Item(m, "Mostrar en la carpeta", () => { try { Process.Start("explorer.exe", "/select,\"" + f.path + "\""); } catch { } });
                            OpenContext(m, c.Root);
                            e.Handled = true;
                        };
                    }
                    if (nothing) Select(cells[0], false);
                }));
            }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        /// <summary>The most opened apps that aren't already in the Dock.</summary>
        List<App> Frequent()
        {
            if (Demo) return DemoTop.Select(n => apps.FirstOrDefault(a => a.Name == n)).Where(a => a != null).ToList();
            Usage.Load();
            return apps.Select(a => new { a, n = Usage.Of(a.Id) }).Where(x => x.n > 0).OrderByDescending(x => x.n)
                .Select(x => x.a).Where(a => PinOf(a) == null).Take(Columns).ToList();
        }

        void Section(string title, List<App> list)
        {
            body.Children.Add(Heading(title));
            var wrap = new WrapPanel { Width = Columns * CellW, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var a in list) wrap.Children.Add(Tile(a).Root);
            body.Children.Add(wrap);
        }

        Cell Tile(App a)
        {
            var c = new Cell { App = a, Run = () => Launch(a) };
            c.Img = new Image { Width = IconSide, Height = IconSide, Source = Picture(a), Stretch = Stretch.Uniform };
            var text = new TextBlock { Text = a.Name, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center, LineHeight = 15, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, MaxHeight = 30, Margin = new Thickness(3, 6, 3, 0) };
            var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            sp.Children.Add(c.Img);
            sp.Children.Add(text);
            c.Root = new Border { Width = CellW, Height = CellH, CornerRadius = new CornerRadius(12), Background = Brushes.Transparent, Child = sp, ToolTip = a.Name };
            ToolTipService.SetInitialShowDelay(c.Root, 900);
            Wire(c);
            c.Root.MouseRightButtonUp += (s, e) => { Select(c, false); AppContext(c); e.Handled = true; };
            return c;
        }

        static TextBlock Heading(string text) => new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextDim, Margin = new Thickness(8, 8, 0, 6) };

        void Rows(string title, List<MenuSearch.Item> list)
        {
            if (list.Count == 0) return;
            body.Children.Add(Heading(title));
            foreach (var i in list)
            {
                var app = i.OwnerId == null ? null : apps.FirstOrDefault(a => a.Id == i.OwnerId);
                var c = Row(i.Title, i.Owner, app != null ? null : string.IsNullOrEmpty(i.Glyph) ? Theme.G_Settings : i.Glyph, i.Run, body);
                if (app == null) continue;
                c.App = app;
                c.Img.Source = Picture(app);
            }
        }

        const double RowIcon = 22;

        /// <summary>A result in one line: a symbol, or the picture of the cell if there is none, what it is, and where at the end.</summary>
        Cell Row(string text, string where, string glyph, Action open, Panel into, int at = -1)
        {
            var c = new Cell { Run = () => { CloseMenu(); open(); } };
            c.Img = new Image { Width = RowIcon, Height = RowIcon, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(c.Img, BitmapScalingMode.HighQuality);
            var line = new DockPanel { Margin = new Thickness(10, 0, 12, 0) };
            line.Children.Add(new Border { Width = 24, Child = glyph == null ? c.Img : (UIElement)Theme.Glyph(glyph, 16, Theme.TextDim) });
            if (!string.IsNullOrEmpty(where))
            {
                var end = new TextBlock { Text = where, FontSize = 12, Foreground = Theme.TextDim, Margin = new Thickness(14, 0, 0, 0), MaxWidth = 200, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                DockPanel.SetDock(end, System.Windows.Controls.Dock.Right);
                line.Children.Add(end);
            }
            line.Children.Add(new TextBlock { Text = text, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            c.Root = new Border { Width = Columns * CellW, Height = 36, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Child = line };
            Wire(c, at);
            into.Children.Add(c.Root);
            return c;
        }

        void Wire(Cell c, int at = -1)
        {
            cells.Insert(at < 0 ? cells.Count : at, c);
            // only when the mouse really moves: scrolling with the keys under a still mouse must not change the selection
            c.Root.MouseMove += (s, e) =>
            {
                Native.GetCursorPos(out var pt);
                var p = new Point(pt.X, pt.Y);
                if (p == lastMouse) return;
                lastMouse = p;
                moved = true;
                Select(c, false);
            };
            c.Root.MouseLeftButtonUp += (s, e) => { c.Run(); e.Handled = true; };
        }

        void Select(Cell c, bool bring)
        {
            if (selected != null) selected.Root.Background = Brushes.Transparent;
            selected = c;
            if (c == null) return;
            c.Root.Background = Selected;
            if (!bring) return;
            // the first row shows its title too
            if (Spot(c).Y <= Spot(cells[0]).Y + 1) scroll.ScrollToTop(); else c.Root.BringIntoView();
        }

        // =================================================================== search

        /// <summary>From this score on, the app was found by its name.</summary>
        const int ByName = 60;

        /// <summary>How well an app fits what was typed: its start, a word's start, its initials, inside it, or what it is for. 0 = no.</summary>
        static int Score(App a, string q, string[] asked)
        {
            if (a.Plain == q) return 100;
            if (a.Plain.StartsWith(q, StringComparison.Ordinal)) return 90;
            // every word typed starts some word of the name, in any order
            if (MenuSearch.AllIn(asked, a.Words)) return 80;
            if (q.Length >= 2 && a.Initials.StartsWith(q, StringComparison.Ordinal)) return 70;
            if (a.Plain.IndexOf(q, StringComparison.Ordinal) >= 0) return ByName;
            if (q.Length >= 3 && MenuSearch.AllIn(asked, a.Words.Concat(a.About))) return 40;
            return 0;
        }

        static void SearchFiles(string text)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Start("search-ms:query=" + Uri.EscapeDataString(text) + "&crumb=location:" + Uri.EscapeDataString(home));
        }

        // =================================================================== keyboard

        void OnKey(object s, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Escape: if (box.Text.Length > 0) box.Text = ""; else CloseMenu(); break;
                case Key.Enter: selected?.Run(); break;
                case Key.Down: Go(0, 1); break;
                case Key.Up: Go(0, -1); break;
                case Key.Right: case Key.Tab when (Keyboard.Modifiers & ModifierKeys.Shift) == 0: Go(1, 0); break;
                case Key.Left: case Key.Tab: Go(-1, 0); break;
                default: return;
            }
            e.Handled = true;
        }

        Point Spot(Cell c) => c.Root.TranslatePoint(new Point(0, 0), body);

        void Go(int dx, int dy)
        {
            if (selected == null || cells.Count == 0) return;
            moved = true;
            int i = cells.IndexOf(selected);
            if (dx != 0) { Select(cells[Math.Max(0, Math.Min(cells.Count - 1, i + dx))], true); return; }
            // up or down: the nearest one in the next row, also from one group to the other
            var at = Spot(selected);
            var rows = cells.Select(c => new { c, p = Spot(c) }).Where(x => dy > 0 ? x.p.Y > at.Y + 1 : x.p.Y < at.Y - 1).ToList();
            if (rows.Count == 0) return;
            double y = dy > 0 ? rows.Min(x => x.p.Y) : rows.Max(x => x.p.Y);
            Select(rows.Where(x => Math.Abs(x.p.Y - y) < 1).OrderBy(x => Math.Abs(x.p.X - at.X)).First().c, true);
        }

        // =================================================================== opening apps

        static bool Start(string file, string verb = null)
        {
            try
            {
                var psi = new ProcessStartInfo(file) { UseShellExecute = true };
                if (verb != null) psi.Verb = verb;
                Process.Start(psi);
                return true;
            }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { return true; }   // the user said no to the admin prompt
            catch (Exception e) { DockApps.LogError("No se pudo abrir " + file + ": " + e.Message); return false; }
        }

        void Launch(App a, bool admin = false)
        {
            CloseMenu();
            Usage.Add(a.Id);
            if (admin) { Start(a.Info.Path, "runas"); return; }
            // through Explorer, so the app opens exactly like from the Start menu
            AppCatalog.Launch(new AppEntry { Name = a.Name, ShellPath = a.Id });
        }

        void AppContext(Cell c)
        {
            var a = c.App;
            bool program = a.Info.Path != null && File.Exists(a.Info.Path);
            var m = new ContextMenu();
            Item(m, "Abrir", () => Launch(a));
            if (program && a.Info.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) Item(m, "Ejecutar como administrador", () => Launch(a, true));
            m.Items.Add(new Separator());
            var pin = PinOf(a);
            if (pin != null) Item(m, "Quitar del Dock", () => { settings.Pins.Remove(pin); pinsChanged(); }, true);
            else Item(m, "Añadir al Dock", () => { settings.Pins.Add(ToPin(a)); pinsChanged(); }, true);
            if (program) Item(m, "Mostrar en la carpeta", () => { try { Process.Start("explorer.exe", "/select,\"" + a.Info.Path + "\""); } catch { } });
            m.Items.Add(new Separator());
            Item(m, "Desinstalar…", () => Start("ms-settings:appsfeatures"));
            OpenContext(m, c.Root);
        }

        // =================================================================== test mode: Dock.exe --menu-shot file.png [search] [--demo]

        /// <summary>--demo: for the pictures of the README, only well known apps, no user name and no background.</summary>
        static readonly bool Demo = DockApp.ShotMode && Environment.GetCommandLineArgs().Contains("--demo");
        static readonly string[] DemoTop = { "Google Chrome", "Visual Studio Code", "Spotify", "Terminal", "Word", "Obsidian", "Calculadora" };
        static readonly string[] DemoApps = DemoTop.Concat(new[] {
            "Administrador de tareas", "Bloc de notas", "Calendario", "Claude", "Configuración", "Docker Desktop", "Excel", "Explorador de archivos", "Fotos",
            "Git Bash", "GitHub Desktop", "Herramienta Recortes", "Microsoft Store", "Notas", "OBS Studio", "Paint", "PowerPoint", "Recordatorios", "Reloj",
            "Reproductor multimedia", "Seguridad de Windows", "Steam", "VLC media player" }).ToArray();

        public void Shot(string file, string query)
        {
            Read();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            int waited = 0;
            t.Tick += (s, e) =>
            {
                if ((reading || apps.Count == 0) && ++waited < 60) return;
                t.Stop();
                ShowActivated = false;
                holdOpen = true;
                Open(query ?? "");
                Left = -6000;
                var t2 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                t2.Tick += (s2, e2) =>
                {
                    t2.Stop();
                    double w = ActualWidth, h = ActualHeight;
                    var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(w * 2), (int)(h * 2), 192, 192, PixelFormats.Pbgra32);
                    var dv = new DrawingVisual();
                    using (var dc = dv.RenderOpen())
                    {
                        if (!Demo) dc.DrawRectangle(new LinearGradientBrush(Theme.Col("#8796AB"), Theme.Col("#B7C3D3"), 90), null, new Rect(0, 0, w, h));
                        dc.DrawRectangle(new VisualBrush(card), null, new Rect(Shadow, Shadow, card.ActualWidth, card.ActualHeight));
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

        // =================================================================== how often each app is opened

        /// <summary>
        /// Windows' own count of what is opened (UserAssist, the one behind the Start menu's list) plus what is opened
        /// from here. Read on this PC and kept in %APPDATA%\Dock\menu.json; it never leaves it.
        /// </summary>
        static class Usage
        {
            static Dictionary<string, int> own;
            static readonly Dictionary<string, double> total = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            static string FileName => Path.Combine(DockSettings.Dir, "menu.json");

            public static double Of(string id) => total.TryGetValue(id, out double n) ? n : 0;

            public static void Load()
            {
                if (own == null)
                {
                    try { if (File.Exists(FileName)) own = new JavaScriptSerializer().Deserialize<Dictionary<string, int>>(File.ReadAllText(FileName)); } catch { }
                    own = own ?? new Dictionary<string, int>();
                }
                total.Clear();
                foreach (var p in own) total[p.Key] = p.Value;
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count"))
                        foreach (var name in k?.GetValueNames() ?? new string[0])
                        {
                            if (!(k.GetValue(name) is byte[] d) || d.Length < 68) continue;
                            int runs = BitConverter.ToInt32(d, 4);
                            long when = BitConverter.ToInt64(d, 60);
                            if (runs <= 0 || when <= 0) continue;
                            double days = (DateTime.UtcNow - DateTime.FromFileTimeUtc(when)).TotalDays;
                            // what hasn't been opened for a while goes down
                            string id = Rot13(name);
                            total[id] = Of(id) + runs * (days < 7 ? 1 : days < 30 ? 0.5 : 0.1);
                        }
                }
                catch { }
            }

            public static void Add(string id)
            {
                if (own == null) Load();
                own[id] = (own.TryGetValue(id, out int n) ? n : 0) + 1;
                try { Directory.CreateDirectory(DockSettings.Dir); File.WriteAllText(FileName, new JavaScriptSerializer().Serialize(own)); } catch { }
            }

            static string Rot13(string s) => new string(s.Select(ch =>
                ch >= 'a' && ch <= 'z' ? (char)('a' + (ch - 'a' + 13) % 26) : ch >= 'A' && ch <= 'Z' ? (char)('A' + (ch - 'A' + 13) % 26) : ch).ToArray());
        }
    }
}
