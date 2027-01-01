using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Shapes = System.Windows.Shapes;

namespace MacWin.Dock
{
    /// <summary>
    /// The Dock: a dark plate at the bottom centre with pinned and open apps.
    ///  - The icons grow under the mouse (can be turned off) and show the app's name above.
    ///  - A dot under an app means it has windows open.
    ///  - Click: open the app, bring it to the front, go through its windows or minimize it.
    ///    Middle click or Shift+click: a new window. Right click: its windows and options.
    ///  - Drag an icon to reorder it, or up and out of the Dock to remove it.
    ///    Drop programs, shortcuts or folders on it to add them. The trash lives in Archivos.
    ///  - At its right end, the system area like the Windows taskbar's (music, timer, Claude, tray icons,
    ///    network / volume / battery, time): see <see cref="SystemPanel"/>.
    /// </summary>
    public class DockWindow : Window
    {
        const double MinSize = 32, MaxSize = 96;
        // floating: a gap under the Dock and every corner round; otherwise it sits on the screen's edge
        double Bottom => settings.Floating ? 6 : 0;
        // everything follows the icon size the user picked
        double Base => settings.IconSize;
        double Magnified => Base * settings.MagnifyScale;
        // same margin above and below the icons; the dot sits in the bottom one
        double Pad => Math.Round(Math.Max(8, Base * 0.22));
        // space on each side of an icon
        double Gap => Math.Round(Math.Max(3, Base * 0.09));
        // the plate's side margin: with an icon's own Gap it equals the margin above and below
        double RowPad => Math.Max(2, Pad - Gap);
        double PlateH => Base + 2 * Pad;
        /// <summary>Screen pixels of an icon at its biggest (magnified), so it is sharp at every size.</summary>
        int IconPx => (int)Math.Ceiling(Base * settings.IconScale * (settings.Magnify ? settings.MagnifyScale : 1) * (DockApp.ShotMode ? 2 : dpi));   // the test picture is taken at 2x
        int lastPx;

        /// <summary>The icons drawn again when their size on screen changes (not the whole Dock: a drag keeps going).</summary>
        void SharpenIcons()
        {
            if (IconPx == lastPx) return;
            lastPx = IconPx;
            foreach (var c in cells)
                if (c.Kind == "app") c.Img.Source = DockIcons.Make(c.Source, c.Name, settings.IconShape, settings.TileNow, lastPx, settings.IconFill);
        }

        double WinH => Math.Ceiling(Base * (settings.MagnifyScale + 1.1) + 70);   // room above for magnified icons and the name
        // translucent: the desktop shows through, like macOS; opaque: a solid plate
        static readonly Brush PlateGlass = ThemeMode.Gradient("#A62A2A2E", "#B3161618", "#B8FAFAFC", "#C4EDEDF2");
        static readonly Brush PlateSolid = Theme.Br("#FF1C1C1E");
        static readonly Brush BorderGlass = Theme.Br("#38FFFFFF");
        static readonly Brush BorderSolid = Theme.Br("#3A3A3C");

        readonly DockSettings settings = DockSettings.Load();
        readonly Grid root = new Grid();
        readonly Grid area = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
        readonly Border plate = new Border { VerticalAlignment = VerticalAlignment.Bottom };
        readonly StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 0, 8, 0) };
        // expanded: the apps stay in the middle and the system area goes here, at the right end
        readonly StackPanel tail = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        readonly ColumnDefinition sideL = new ColumnDefinition(), sideR = new ColumnDefinition();
        readonly TranslateTransform slide = new TranslateTransform();
        readonly Canvas overlay = new Canvas { IsHitTestVisible = false };
        readonly Border tip = new Border { Background = Theme.Br("#F2000000"), BorderBrush = Theme.Br("#26FFFFFF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 4, 10, 5), Opacity = 0 };
        readonly TextBlock tipText = new TextBlock { FontSize = 12, Foreground = Theme.Br("#FFFFFF") };

        class Cell
        {
            public string Kind;            // app, launcher, sep, status
            public DockItem Item;
            public FrameworkElement Root;
            public Border Icon;
            public Image Img;
            public StackPanel Dots;        // one dot per open window, up to three
            public string Name;
            public ImageSource Source;     // the Windows icon, to draw it again at another size
            public readonly TranslateTransform Move = new TranslateTransform(), Jump = new TranslateTransform();
        }

        readonly List<Cell> cells = new List<Cell>();
        readonly DockPreview preview = new DockPreview();
        readonly SystemPanel panel;
        readonly AppMenu menu;
        WinKey winKey;
        readonly Cell statusCell;
        Cell previewFor;
        double previewWait, previewAway;
        List<DockItem> items = new List<DockItem>();
        readonly List<string> runningOrder = new List<string>();
        string shape = "";
        double dpi = 1;
        IntPtr hwnd;
        bool menuOpen, shown = true, frozen;
        Cell hovered;

        public DockWindow()
        {
            if (DockApp.ShotMode && DockApp.ShotOpaque) settings.Translucent = false;
            if (DockApp.ShotMode && DockApp.ShotEdge) settings.Floating = false;
            if (DockApp.ShotMode && DockApp.ShotExpanded) settings.Expanded = true;
            Theme.ApplyWindowDefaults(this);
            // icons and plate on whole pixels: a picture half a pixel off is drawn blurred
            UseLayoutRounding = true;
            Title = "Dock";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Left = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            panel = new SystemPanel(DockApp.ShotMode);
            panel.DockTop = () => SystemParameters.PrimaryScreenHeight - Bottom - PlateH;
            statusCell = new Cell { Kind = "status", Root = panel.Bar };
            menu = new AppMenu(settings, panel.DockTop, () => { settings.Save(); SyncTaskbar(); shape = ""; Refresh(); });
            // the Dock never takes the focus, so a click on it doesn't close the menu by itself (its own icon toggles it)
            PreviewMouseDown += (s, e) => { if (menu.IsOpen && !cells.Any(c => c.Kind == "launcher" && c.Root.IsMouseOver)) menu.CloseMenu(); };
            ApplySize();

            area.ColumnDefinitions.Add(sideL);
            area.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            area.ColumnDefinitions.Add(sideR);
            Grid.SetColumnSpan(plate, 3);
            Grid.SetColumn(row, 1);
            Grid.SetColumn(tail, 2);
            // the apps are centred on the screen while they fit beside the system area
            tail.SizeChanged += (s, e) => { if (settings.Expanded) sideR.MinWidth = TailWidth; };
            area.Children.Add(plate);
            area.Children.Add(row);
            area.Children.Add(tail);
            area.RenderTransform = slide;
            area.Background = Brushes.Transparent;
            area.MouseMove += (s, e) =>
            {
                // over the system area the apps stay at rest
                if (drag == null) { if (statusCell.Root.IsMouseOver) Unmagnify(); else Magnify(e.GetPosition(root).X); }
                PlaceTip();
            };
            area.MouseLeave += (s, e) => { if (drag == null) Unmagnify(); HideTip(); };
            // Ctrl + wheel: bigger or smaller
            area.MouseWheel += (s, e) => { if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) { Resize(Base + (e.Delta > 0 ? 4 : -4), true); e.Handled = true; } };
            area.AllowDrop = true;
            area.DragOver += OnDragOver;
            area.Drop += OnDrop;
            plate.MouseRightButtonUp += (s, e) => { DockMenu(); e.Handled = true; };
            root.Children.Add(area);
            tip.Child = tipText;
            overlay.Children.Add(tip);
            root.Children.Add(overlay);
            Content = root;

            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                Native.AddExStyle(hwnd, Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
                dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
                SharpenIcons();
                HwndSource.FromHwnd(hwnd).AddHook(WndProc);
                if (DockApp.ShotMode) return;
                ApplySettings();
            };

            if (DockApp.ShotMode && DockApp.ShotTile != null) settings.IconTile = DockApp.ShotTile;
            Refresh();
            if (DockApp.ShotMode) return;
            ThemeMode.Changed += () => { if (settings.IconTile == "auto" || settings.IconTile == DockIcons.Fitted) Redraw(); };   // the icons follow Windows' mode too
            new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Background, (s, e) => { Refresh(); KeepStrip(); }, Dispatcher);
            trackTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(TrackFast), DispatcherPriority.Normal, (s, e) => Track(), Dispatcher);
            new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (s, e) => Watch(), Dispatcher);
            previewTimer.Tick += (s, e) => PreviewTick();   // it only runs with the mouse on an icon or the previews up
            preview.Done += ClosePreview;
            Closed += (s, e) => { preview.Close(); panel.Close(); menu.Close(); };
            SyncTaskbar();
            // the menu's list of apps, once the Dock is up
            var warm = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(4) };
            warm.Tick += (s, e) => { warm.Stop(); if (settings.OwnMenu) menu.Read(); };
            warm.Start();
        }

        /// <summary>Pins the Dock's apps to the Windows taskbar too (in the background).</summary>
        public void SyncTaskbar()
        {
            if (DockApp.ShotMode || !settings.SyncTaskbar) return;
            TaskbarPins.SyncLater(settings.Pins, () => Dispatcher.Invoke(() => settings.TaskbarCopied.ToList()),
                ids => Dispatcher.Invoke(() => { settings.TaskbarCopied = ids; settings.Save(); }));
        }

        // =================================================================== the list of icons

        void Refresh()
        {
            if (drag != null) return;
            items = DockApps.Build(settings.Pins, DockApps.Windows(), runningOrder);
            string now = string.Join("|", items.Select(i => i.Key + (i.Running ? "*" : "")));
            if (now == shape && cells.Count > 0)
            {
                // same icons: only hand them the fresh window lists
                var byKey = new Dictionary<string, DockItem>();
                foreach (var i in items) byKey[i.Key] = i;
                foreach (var c in cells) if (c.Item != null && byKey.TryGetValue(c.Item.Key, out var it)) { c.Item = it; UpdateDots(c); }
                // a window opened, closed or changed its title while its previews are up
                if (preview.IsVisible && previewFor?.Item != null) preview.Update(previewFor.Item);
                return;
            }
            shape = now;
            Rebuild();
        }

        void Rebuild()
        {
            row.Children.Clear();
            tail.Children.Clear();
            cells.Clear();
            Add(MakeCell("launcher", DockIcons.Launcher(settings.TileNow), "Apps", null));
            foreach (var i in items.Where(i => i.Pin != null)) Add(MakeCell("app", i.Icon, i.Name, i));
            var open = items.Where(i => i.Pin == null).ToList();
            if (open.Count > 0) { Add(Separator()); foreach (var i in open) Add(MakeCell("app", i.Icon, i.Name, i)); }
            // the system area, like the right end of the Windows taskbar
            if (settings.Expanded) { cells.Add(statusCell); tail.Children.Add(statusCell.Root); }
            else { Add(Separator()); Add(statusCell); }
            if (hovered != null) { hovered = null; HideTip(); }
            lastPx = IconPx;
        }

        void Add(Cell c) { cells.Add(c); row.Children.Add(c.Root); }

        /// <summary>A thin line between groups. Like in macOS, dragging it up or down changes the size of the Dock.</summary>
        Cell Separator()
        {
            var line = new Border { Width = 1, Background = Theme.Br("#40FFFFFF"), HorizontalAlignment = HorizontalAlignment.Center };
            var b = new Border { Width = 15, Background = Brushes.Transparent, Child = line, Cursor = Cursors.SizeNS, VerticalAlignment = VerticalAlignment.Bottom };
            var c = new Cell { Kind = "sep", Root = b };
            SizeSeparator(c);
            double startSize = 0, startY = 0;
            bool sizing = false;
            double ScreenY() { Native.GetCursorPos(out var pt); return pt.Y / dpi; }
            b.MouseEnter += (s, e) => { hovered = null; ShowTipAt(b, "Arrastra para cambiar el tamaño"); };
            b.MouseLeave += (s, e) => { if (!sizing) HideTip(); };
            b.MouseLeftButtonDown += (s, e) => { sizing = true; startSize = Base; startY = ScreenY(); Unmagnify(); b.CaptureMouse(); e.Handled = true; };
            b.MouseMove += (s, e) => { if (sizing) { Resize(startSize + (startY - ScreenY()), false); ShowTipAt(b, Math.Round(Base) + " px"); } };
            b.MouseLeftButtonUp += (s, e) => { if (!sizing) return; sizing = false; b.ReleaseMouseCapture(); settings.Save(); HideTip(); e.Handled = true; };
            b.LostMouseCapture += (s, e) => { if (sizing) { sizing = false; settings.Save(); } };
            return c;
        }

        void SizeSeparator(Cell c)
        {
            double h = Math.Round(Base * 0.8);
            c.Root.Height = h;
            c.Root.Margin = new Thickness(0, 0, 0, (PlateH - h) / 2);
        }

        /// <summary>Plate, window and reserved strip for the current size.</summary>
        void ApplySize()
        {
            plate.Height = PlateH;
            row.Margin = new Thickness(RowPad, 0, RowPad, 0);
            double radius = Math.Round(Base * 0.42);
            bool wide = settings.Expanded;
            double side = wide && settings.Floating ? Bottom : 0;
            area.Margin = new Thickness(side, 0, side, Bottom);
            area.HorizontalAlignment = wide ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
            sideL.Width = sideR.Width = wide ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
            sideR.MinWidth = wide ? TailWidth : 0;
            tail.Margin = new Thickness(0, 0, wide ? RowPad : 0, 0);
            plate.CornerRadius = settings.Floating ? new CornerRadius(radius) : wide ? new CornerRadius(0) : new CornerRadius(radius, radius, 0, 0);
            plate.BorderThickness = settings.Floating ? new Thickness(1) : wide ? new Thickness(0, 1, 0, 0) : new Thickness(1, 1, 1, 0);
            plate.Background = settings.Translucent ? PlateGlass : PlateSolid;
            plate.BorderBrush = settings.Translucent ? BorderGlass : BorderSolid;
            panel.SetLook(settings.Translucent);
            SizeStatus();
            Height = WinH;
            Top = SystemParameters.PrimaryScreenHeight - WinH;
            if (appBar) PlaceAppBar();
            if (!shown) { slide.BeginAnimation(TranslateTransform.YProperty, null); slide.Y = PlateH + Bottom + 8; }
        }

        /// <summary>New icon size: everything is resized in place (no rebuild, so a drag keeps going).</summary>
        void Resize(double size, bool save)
        {
            size = Math.Round(Math.Max(MinSize, Math.Min(MaxSize, size)));
            if (Math.Abs(size - settings.IconSize) < 0.5) return;
            settings.IconSize = size;
            ApplySize();
            foreach (var c in cells)
            {
                if (c.Kind == "sep") { SizeSeparator(c); continue; }
                if (c.Kind == "status") continue;
                c.Icon.BeginAnimation(WidthProperty, null);
                c.Icon.BeginAnimation(HeightProperty, null);
                c.Icon.Width = c.Icon.Height = Base;
                PlaceInCell(c);
            }
            SharpenIcons();
            if (save) settings.Save();
        }

        Cell MakeCell(string kind, ImageSource img, string name, DockItem item)
        {
            var c = new Cell { Kind = kind, Item = item, Name = name };
            c.Img = new Image { Source = kind == "launcher" ? img : DockIcons.Make(img, name, settings.IconShape, settings.TileNow, IconPx, settings.IconFill), Stretch = Stretch.Uniform };
            c.Source = img;
            RenderOptions.SetBitmapScalingMode(c.Img, BitmapScalingMode.HighQuality);
            // macOS icons sit on a soft shadow
            if (settings.IconShape != "original" || kind == "launcher")
                c.Img.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 6, ShadowDepth = 1.5, Direction = 270, Opacity = 0.35, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance };
            c.Icon = new Border { Width = Base, Height = Base, Child = c.Img, RenderTransform = c.Jump };
            c.Dots = new StackPanel { Orientation = Orientation.Horizontal, Height = 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
            UpdateDots(c);
            // the icon stands on the bottom margin (so it grows upwards) and the dot sits inside that margin
            c.Icon.VerticalAlignment = VerticalAlignment.Bottom;
            var sp = new Grid { Background = Brushes.Transparent, RenderTransform = c.Move, VerticalAlignment = VerticalAlignment.Bottom };
            sp.Children.Add(c.Icon);
            sp.Children.Add(c.Dots);
            c.Root = sp;
            PlaceInCell(c);

            sp.MouseEnter += (s, e) => { hovered = c; if (!preview.IsVisible) ShowTip(c.Name); if (!DockApp.ShotMode) previewTimer.Start(); };
            sp.MouseLeave += (s, e) => { if (hovered == c && drag == null) { hovered = null; HideTip(); } };
            sp.MouseLeftButtonDown += (s, e) => { press = c; pressAt = e.GetPosition(root); sp.CaptureMouse(); e.Handled = true; };
            sp.MouseMove += (s, e) => DragMove_(c, e);
            sp.MouseLeftButtonUp += (s, e) =>
            {
                sp.ReleaseMouseCapture();
                if (drag == c) { EndDrag(e.GetPosition(root)); e.Handled = true; return; }
                if (press == c) { press = null; Click(c, (Keyboard.Modifiers & ModifierKeys.Shift) != 0); }
                e.Handled = true;
            };
            sp.MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle && c.Item != null) { DockApps.LaunchNew(c.Item); Bounce(c); e.Handled = true; } };
            sp.MouseRightButtonUp += (s, e) => { ItemMenu(c); e.Handled = true; };
            return c;
        }

        /// <summary>The system area: as tall as the icons, standing on the same bottom margin.</summary>
        void SizeStatus()
        {
            if (statusCell == null) return;
            panel.SetBarHeight(Base);
            statusCell.Root.Margin = new Thickness(Math.Max(0, Gap - 3), 0, Math.Max(0, Gap - 3), Pad);
        }

        void PlaceInCell(Cell c)
        {
            if (c.Kind == "status") { SizeStatus(); return; }
            c.Root.Margin = new Thickness(Gap, 0, Gap, 0);
            c.Icon.Margin = new Thickness(0, 0, 0, Pad);
            // the picture inside its square: "Tamaño de los iconos" in the settings
            c.Icon.Padding = new Thickness(Math.Round(Base * (1 - settings.IconScale) / 2));
            c.Dots.Margin = new Thickness(0, 0, 0, Math.Max(1, (Pad - 4) / 2));
        }

        /// <summary>One dot per open window (up to three), so two Excel windows show two dots.</summary>
        static void UpdateDots(Cell c)
        {
            int n = Math.Min(3, c.Item?.Windows.Count ?? 0);
            if (c.Dots.Children.Count == n) return;
            c.Dots.Children.Clear();
            for (int i = 0; i < n; i++)
                c.Dots.Children.Add(new Shapes.Ellipse { Width = 4, Height = 4, Margin = new Thickness(i == 0 ? 0 : 3, 0, 0, 0), Fill = Theme.Br("#E6FFFFFF") });
        }

        // =================================================================== magnification (like macOS)

        void Magnify(double x)
        {
            if (!settings.Magnify || menuOpen) return;
            // work on the positions the icons have at rest, so the effect doesn't feed on itself
            bool wide = settings.Expanded;   // then the system area isn't in the row
            double total = 2 * RowPad + cells.Sum(c => c.Kind == "sep" ? 15 : c.Kind == "status" ? (wide ? 0 : StatusWidth) : Base + 2 * Gap);
            double left = ActualWidth / 2 - total / 2 + RowPad;
            // many apps: the system area pushes them to the left
            if (wide) left = Math.Min(left, ActualWidth - area.Margin.Right - TailWidth - total + RowPad);
            foreach (var c in cells)
            {
                if (c.Kind == "sep") { left += 15; continue; }
                if (c.Kind == "status") { left += StatusWidth; continue; }
                double center = left + Gap + Base / 2;
                left += Base + 2 * Gap;
                double f = Math.Max(0, 1 - Math.Abs(x - center) / (Base * 2.6));
                f = f * f * (3 - 2 * f);
                double size = Base + (Magnified - Base) * f;
                c.Icon.BeginAnimation(WidthProperty, null);
                c.Icon.BeginAnimation(HeightProperty, null);
                c.Icon.Width = c.Icon.Height = size;
            }
        }

        double StatusWidth => statusCell.Root.ActualWidth + statusCell.Root.Margin.Left + statusCell.Root.Margin.Right;

        double TailWidth => tail.ActualWidth + RowPad;

        void Unmagnify()
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            foreach (var c in cells.Where(c => c.Icon != null && Math.Abs(c.Icon.Width - Base) > 0.5))
            {
                c.Icon.BeginAnimation(WidthProperty, new DoubleAnimation(Base, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                c.Icon.BeginAnimation(HeightProperty, new DoubleAnimation(Base, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            }
        }

        // =================================================================== the name above the icon

        void ShowTip(string text)
        {
            if (string.IsNullOrEmpty(text) || menuOpen) { HideTip(); return; }
            tipText.Text = text;
            tip.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
            PlaceTip();
        }

        /// <summary>A text above any element (the separator while resizing).</summary>
        void ShowTipAt(FrameworkElement el, string text)
        {
            tipText.Text = text;
            tip.BeginAnimation(OpacityProperty, null);
            tip.Opacity = 1;
            tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            UpdateLayout();
            var p = el.TranslatePoint(new Point(el.ActualWidth / 2, 0), root);
            Canvas.SetLeft(tip, p.X - tip.DesiredSize.Width / 2);
            Canvas.SetTop(tip, p.Y - tip.DesiredSize.Height - 10);
        }

        void HideTip() => tip.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(100)));

        void PlaceTip()
        {
            var c = hovered;
            if (c == null || c.Icon == null) return;
            tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var p = c.Icon.TranslatePoint(new Point(c.Icon.ActualWidth / 2, 0), root);
            Canvas.SetLeft(tip, p.X - tip.DesiredSize.Width / 2);
            Canvas.SetTop(tip, p.Y - tip.DesiredSize.Height - 10);
        }

        // =================================================================== window previews (like the Windows taskbar)

        /// <summary>
        /// Resting on a running app shows its windows' previews; moving to another app switches at once;
        /// leaving both the icon and the previews hides them.
        /// </summary>
        readonly DispatcherTimer previewTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(50) };

        void PreviewTick()
        {
            if (hovered == null && !preview.IsVisible) { previewTimer.Stop(); previewFor = null; previewWait = previewAway = 0; return; }
            if (menuOpen || drag != null || press != null || !shown || frozen) { ClosePreview(); previewWait = 0; return; }
            var c = hovered != null && hovered.Kind == "app" && hovered.Item != null && hovered.Item.Running ? hovered : null;
            Native.GetCursorPos(out var pt);
            if (c != null)
            {
                previewAway = 0;
                if (c == previewFor) return;
                // the first time after a short rest; from one app to the next, straight away
                previewWait += 50;
                if (!preview.IsVisible && previewWait < 400) return;
                previewWait = 0;
                OpenPreview(c);
                return;
            }
            previewWait = 0;
            if (!preview.IsVisible) return;
            if (preview.Contains(pt, dpi) || (hovered != null && hovered == previewFor)) { previewAway = 0; return; }
            previewAway += 50;
            if (previewAway >= 300) ClosePreview();
        }

        void OpenPreview(Cell c)
        {
            previewFor = c;
            HideTip();
            var p = c.Root.PointToScreen(new Point(c.Root.ActualWidth / 2, 0));
            double x = p.X / dpi;
            double top = SystemParameters.PrimaryScreenHeight - Bottom - Pad - (settings.Magnify ? Magnified : Base) - 12;
            preview.ShowFor(c.Item, x, top);
        }

        void ClosePreview()
        {
            previewFor = null;
            previewAway = 0;
            preview.HidePreview();
        }

        // =================================================================== clicks

        void Click(Cell c, bool newWindow)
        {
            ClosePreview();
            if (c.Kind == "launcher")
            {
                if (settings.OwnMenu) ToggleMenu(); else Native.SendKeys(Native.VK_LWIN);   // ours, or the Start menu
                return;
            }
            var it = c.Item;
            if (it == null) return;
            if (!it.Running || newWindow) { DockApps.LaunchNew(it); Bounce(c); return; }

            var fg = Native.GetForegroundWindow();
            int i = it.Windows.FindIndex(w => w.Handle == fg);
            if (i < 0) Native.Activate(it.Windows[0].Handle);                             // bring it to the front
            else if (it.Windows.Count > 1) Native.Activate(it.Windows[(i + 1) % it.Windows.Count].Handle);   // next window
            else Native.ShowWindow(fg, Native.SW_MINIMIZE);                               // already in front: minimize
        }

        void ToggleMenu()
        {
            if (!menu.IsOpen) { ClosePreview(); HideTip(); panel.ClosePanel(); SetShown(true); }
            menu.Toggle();
        }

        static void OpenFolder(string path)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", path) { UseShellExecute = true }); } catch { }
        }

        /// <summary>The icon jumps twice while the app opens.</summary>
        void Bounce(Cell c)
        {
            if (!settings.Animations) return;
            var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(900) };
            var up = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            var down = new QuadraticEase { EasingMode = EasingMode.EaseIn };
            a.KeyFrames.Add(new EasingDoubleKeyFrame(-18, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220)), up));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(440)), down));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(-10, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(660)), up));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(900)), down));
            c.Jump.BeginAnimation(TranslateTransform.YProperty, a);
        }

        // =================================================================== dragging icons

        Cell press, drag;
        Point pressAt;

        void DragMove_(Cell c, MouseEventArgs e)
        {
            if (press != c || e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(root);
            if (drag == null)
            {
                if (c.Kind != "app" || c.Item?.Pin == null) return;          // only pinned apps move
                if (Math.Abs(p.X - pressAt.X) < 6 && Math.Abs(p.Y - pressAt.Y) < 6) return;
                drag = c;
                Unmagnify();
            }
            c.Move.X = p.X - pressAt.X;
            c.Move.Y = Math.Min(0, p.Y - pressAt.Y);
            bool remove = p.Y - pressAt.Y < -60;
            c.Root.Opacity = remove ? 0.5 : 1;
            ShowTip(remove ? "Quitar del Dock" : c.Name);
            PlaceTip();
        }

        void EndDrag(Point p)
        {
            var c = drag;
            drag = null; press = null;
            c.Move.X = c.Move.Y = 0;
            c.Root.Opacity = 1;
            var pin = c.Item.Pin;
            if (p.Y - pressAt.Y < -60) settings.Pins.Remove(pin);
            else
            {
                // new place: count the pinned icons whose centre is left of the drop point
                var pinned = cells.Where(x => x.Kind == "app" && x.Item?.Pin != null && x != c).ToList();
                int index = pinned.Count(x => x.Root.TranslatePoint(new Point(x.Root.ActualWidth / 2, 0), root).X < p.X);
                settings.Pins.Remove(pin);
                settings.Pins.Insert(Math.Min(index, settings.Pins.Count), pin);
            }
            settings.Save();
            SyncTaskbar();
            shape = "";
            Refresh();
        }

        // =================================================================== dropping files

        Cell CellAt(Point p) => cells.FirstOrDefault(c => c.Kind != "sep" && c.Root.IsMouseOver);

        void OnDragOver(object s, DragEventArgs e)
        {
            e.Effects = DragDropEffects.None;
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
                e.Effects = files.Any(f => DockApps.FromFile(f) != null) ? DragDropEffects.Link : DragDropEffects.None;
            e.Handled = true;
        }

        void OnDrop(object s, DragEventArgs e)
        {
            if (!(e.Data.GetData(DataFormats.FileDrop) is string[] files)) return;
            var p = e.GetPosition(root);
            var pinned = cells.Where(x => x.Kind == "app" && x.Item?.Pin != null).ToList();
            int index = pinned.Count(x => x.Root.TranslatePoint(new Point(x.Root.ActualWidth / 2, 0), root).X < p.X);
            foreach (var f in files)
            {
                var pin = DockApps.FromFile(f);
                if (pin == null || settings.Pins.Any(x => DockApps.Same(x, pin))) continue;
                settings.Pins.Insert(Math.Min(index++, settings.Pins.Count), pin);
            }
            settings.Save();
            SyncTaskbar();
            shape = "";
            Refresh();
            e.Handled = true;
        }

        // =================================================================== menus

        void ItemMenu(Cell c)
        {
            if (c.Kind == "sep") return;
            var m = new ContextMenu();
            if (c.Kind == "launcher") { DockMenu(); return; }

            var it = c.Item;
            foreach (var w in it.Windows)
            {
                var win = w;
                AddMenu(m, w.Title.Length > 60 ? w.Title.Substring(0, 57) + "…" : w.Title, () => Native.Activate(win.Handle));
            }
            if (it.Windows.Count > 0) m.Items.Add(new Separator());
            AddMenu(m, it.Running ? "Nueva ventana" : "Abrir", () => { DockApps.LaunchNew(it); Bounce(c); });
            var keep = AddMenu(m, "Mantener en el Dock", () =>
            {
                if (it.Pin != null) settings.Pins.Remove(it.Pin);
                else settings.Pins.Add(DockApps.PinFor(it));
                settings.Save();
                SyncTaskbar();
                shape = "";
                Refresh();
            });
            keep.IsCheckable = true; keep.IsChecked = it.Pin != null;
            if (it.Pin?.Path != null && File.Exists(it.Pin.Path))
                AddMenu(m, "Mostrar en la carpeta", () => OpenFolder("/select,\"" + it.Pin.Path + "\""));
            if (it.Pin != null)
            {
                AddMenu(m, "Cambiar icono…", () => ChooseIcon(it.Pin));
                if (it.Pin.Icon != null) AddMenu(m, "Icono original", () => { it.Pin.Icon = null; settings.Save(); shape = ""; Refresh(); });
            }
            if (it.Running)
            {
                m.Items.Add(new Separator());
                AddMenu(m, it.Windows.Count > 1 ? "Cerrar " + it.Windows.Count + " ventanas" : "Cerrar", () => { foreach (var w in it.Windows) DockApps.Close(w); });
                AddMenu(m, "Finalizar tarea", () => { DockApps.EndTask(it); shape = ""; Refresh(); });
            }
            OpenMenu(m, c);
        }

        /// <summary>Picks an .ico or .png for a pin and keeps a copy in %APPDATA%\Dock\iconos (so it stays if the original moves).</summary>
        void ChooseIcon(DockPin pin)
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Elegir icono", Filter = "Iconos e imágenes (*.ico;*.png)|*.ico;*.png" };
            if (d.ShowDialog() != true) return;
            try
            {
                string dir = Path.Combine(DockSettings.Dir, "iconos");
                Directory.CreateDirectory(dir);
                string copy = Path.Combine(dir, Guid.NewGuid().ToString("N").Substring(0, 8) + Path.GetExtension(d.FileName));
                File.Copy(d.FileName, copy, true);
                pin.Icon = copy;
                settings.Save();
                shape = "";
                Refresh();
            }
            catch { }
        }

        void DockMenu()
        {
            var m = new ContextMenu();
            // when to hide: three choices, only one on
            Mode(m, "Fijo (las ventanas se ajustan)", !settings.AutoHide && !settings.SmartHide, false, false);
            Mode(m, "Ocultar si una ventana lo tapa", settings.SmartHide, false, true);
            Mode(m, "Ocultar siempre", settings.AutoHide, true, false);
            m.Items.Add(new Separator());
            Check(m, "Ocupar todo el ancho", settings.Expanded, v => { settings.Expanded = v; ApplyWidth(); });
            m.Items.Add(new Separator());
            Check(m, "Ampliación", settings.Magnify, v => settings.Magnify = v);
            Check(m, "Saltos al abrir una app", settings.Animations, v => settings.Animations = v);
            m.Items.Add(new Separator());
            Check(m, "Translúcido", settings.Translucent, v => settings.Translucent = v);
            Check(m, "Flotante", settings.Floating, v => settings.Floating = v);
            m.Items.Add(new Separator());
            AddMenu(m, "Ajustes del Dock…", OpenSettings);
            m.Items.Add(new Separator());
            AddMenu(m, "Salir del Dock", () => Application.Current.Shutdown());
            OpenMenu(m, null);
        }

        void Mode(ContextMenu m, string header, bool on, bool autoHide, bool smartHide)
        {
            var mi = AddMenu(m, header, () => { settings.AutoHide = autoHide; settings.SmartHide = smartHide; settings.Save(); ApplySettings(); });
            mi.IsCheckable = true; mi.IsChecked = on;
        }

        void Check(ContextMenu m, string header, bool value, Action<bool> set)
        {
            var mi = AddMenu(m, header, () => { set(!value); settings.Save(); ApplySettings(); Relayout(); });
            mi.IsCheckable = true; mi.IsChecked = value;
        }

        void OpenMenu(ContextMenu m, Cell anchor)
        {
            HideTip();
            Unmagnify();
            menuOpen = true;
            m.Closed += (s, e) => menuOpen = false;
            m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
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

        // =================================================================== the settings window

        DockSettingsWindow settingsWin;

        void OpenSettings()
        {
            if (settingsWin != null) { settingsWin.Activate(); return; }
            settingsWin = new DockSettingsWindow(settings, this);
            settingsWin.Closed += (s, e) => { settingsWin = null; settings.Save(); };
            SetShown(true);
            settingsWin.Show();
        }

        /// <summary>Size of the Dock (its icons' places), 32 to 96 px.</summary>
        public void SetDockSize(double px) => Resize(px, false);

        /// <summary>Icon size inside its place, magnification, or anything else that only needs a new layout.</summary>
        public void Relayout()
        {
            SharpenIcons();
            ApplySize();
            foreach (var c in cells) if (c.Kind != "sep") PlaceInCell(c);
        }

        /// <summary>Compact or from side to side: the system area changes place.</summary>
        public void ApplyWidth()
        {
            Relayout();
            Redraw();
        }

        /// <summary>Shape or tile of the icons changed: draw them again.</summary>
        public void Redraw()
        {
            shape = "";
            Refresh();
        }

        /// <summary>Hiding, animations or the taskbar changed.</summary>
        public void ApplyBehaviour() => ApplySettings();

        // =================================================================== settings: taskbar, reserved space, hiding

        bool taskbarHidden, appBar;

        void ApplySettings()
        {
            if (settings.HideTaskbar && !taskbarHidden) { WinTaskbar.Hide(); taskbarHidden = true; }
            else if (!settings.HideTaskbar && taskbarHidden) { WinTaskbar.Show(); taskbarHidden = false; }
            bool key = settings.OwnMenu && settings.MenuWithWinKey;
            if (key && winKey == null) winKey = new WinKey(() => Dispatcher.BeginInvoke(new Action(ToggleMenu)));
            else if (!key && winKey != null) { winKey.Dispose(); winKey = null; }
            // only "always visible" keeps a strip of the screen; in the other modes windows use all of it
            if (settings.AutoHide || settings.SmartHide) RemoveAppBar(); else RegisterAppBar();
            // hiding is up to Track, once the mouse has left
            if (!settings.AutoHide && !settings.SmartHide) SetShown(true);
        }

        /// <summary>Puts everything back as it was (on exit).</summary>
        public void Restore()
        {
            winKey?.Dispose();
            winKey = null;
            RemoveAppBar();
            if (taskbarHidden) { WinTaskbar.Show(); taskbarHidden = false; }
        }

        uint appBarMsg;

        /// <summary>Without auto-hide the Dock keeps its strip of the screen, so maximized windows stop above it.</summary>
        void RegisterAppBar()
        {
            if (hwnd == IntPtr.Zero) return;
            if (!appBar)
            {
                appBarMsg = Native.RegisterWindowMessage("MacDockAppBar");
                var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = hwnd, uCallbackMessage = appBarMsg };
                Native.SHAppBarMessage(Native.ABM_NEW, ref d);
                appBar = true;
            }
            PlaceAppBar();
        }

        void PlaceAppBar()
        {
            var mon = Native.PrimaryMonitor().rcMonitor;
            var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = hwnd, uEdge = Native.ABE_BOTTOM };
            d.rc = new RECT(mon.Left, mon.Bottom - (int)Math.Round((PlateH + Bottom + 4) * dpi), mon.Right, mon.Bottom);
            Native.SHAppBarMessage(Native.ABM_QUERYPOS, ref d);
            d.rc.Top = d.rc.Bottom - (int)Math.Round((PlateH + Bottom + 4) * dpi);
            Native.SHAppBarMessage(Native.ABM_SETPOS, ref d);
            reservedTop = d.rc.Top;
        }

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool WorkArea(int action, int param, ref RECT r, int flags);
        const int SPI_SETWORKAREA = 0x2F, SPI_GETWORKAREA = 0x30, SPIF_SENDCHANGE = 2;
        int reservedTop, stripLost;
        bool stripForced;

        /// <summary>
        /// Windows sometimes accepts the reserved strip and doesn't apply it: windows then go behind the Dock.
        /// If it is missing twice in a row, ask for it again; if that doesn't do it, set the work area ourselves.
        /// </summary>
        void KeepStrip()
        {
            if (!appBar || FullScreen.Active) { stripLost = 0; return; }
            var r = new RECT();
            if (!WorkArea(SPI_GETWORKAREA, 0, ref r, 0) || r.Bottom <= reservedTop + 1) { stripLost = 0; return; }
            stripLost++;
            if (stripLost == 2)
            {
                RemoveAppBar();
                RegisterAppBar();
                Log("franja perdida (delante: " + Native.ClassName(Native.GetForegroundWindow()) + "): pedida otra vez");
            }
            else if (stripLost >= 3)
            {
                stripLost = 0;
                r.Bottom = reservedTop;
                stripForced = WorkArea(SPI_SETWORKAREA, 0, ref r, SPIF_SENDCHANGE);
                Log("franja perdida: puesta a mano");
            }
        }

        void RemoveAppBar()
        {
            if (!appBar || hwnd == IntPtr.Zero) return;
            var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = hwnd };
            Native.SHAppBarMessage(Native.ABM_REMOVE, ref d);
            appBar = false;
            if (!stripForced) return;
            // set by hand: give it back by hand too
            stripForced = false;
            var r = new RECT();
            if (!WorkArea(SPI_GETWORKAREA, 0, ref r, 0) || r.Bottom != reservedTop) return;
            r.Bottom = Native.PrimaryMonitor().rcMonitor.Bottom;
            WorkArea(SPI_SETWORKAREA, 0, ref r, SPIF_SENDCHANGE);
        }

        static readonly uint TaskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");

        IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            const int WM_SETTINGCHANGE = 0x1A;
            if (msg == WM_SETTINGCHANGE) ThemeMode.Refresh();   // Windows went light or dark
            else if (appBar && msg == appBarMsg && (uint)w == Native.ABN_POSCHANGED) PlaceAppBar();
            else if (msg == TaskbarCreated && !DockApp.ShotMode)
            {
                // Explorer restarted: its taskbar is back and our reserved space is gone
                appBar = false;
                taskbarHidden = false;
                ApplySettings();
            }
            return IntPtr.Zero;
        }

        int slideRun;

        void SetShown(bool show)
        {
            if (shown == show) return;
            shown = show;
            panel.BarShown = show;
            if (!show) { HideTip(); Unmagnify(); if (panel.Busy) panel.ClosePanel(); }
            double hiddenY = PlateH + Bottom + 8, to = show ? 0 : hiddenY;
            int run = ++slideRun;
            if (!settings.Slide)
            {
                area.CacheMode = null;
                slide.BeginAnimation(TranslateTransform.YProperty, null);
                slide.Y = to;
                return;
            }
            // turning back halfway starts from where it is, and takes less for a shorter way
            double part = Math.Min(1, Math.Abs(slide.Y - to) / hiddenY);
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds((show ? 300 : 260) * Math.Max(0.4, part)))
            {
                EasingFunction = show ? (IEasingFunction)new QuarticEase { EasingMode = EasingMode.EaseOut } : new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            // while it moves it is one picture: the icons' shadows aren't drawn again in every frame
            area.CacheMode = new BitmapCache(dpi) { EnableClearType = true, SnapsToDevicePixels = true };
            a.Completed += (s, e) => { if (run == slideRun) area.CacheMode = null; };
            slide.BeginAnimation(TranslateTransform.YProperty, a);
        }

        readonly HideLogic hiding = new HideLogic();
        readonly System.Diagnostics.Stopwatch trackClock = System.Diagnostics.Stopwatch.StartNew();
        bool covering;
        double coverAge = 1000;
        const int TrackFast = 33, TrackSlow = 100;
        DispatcherTimer trackTimer;

        /// <summary>How often to look: often only when the Dock may be about to move.</summary>
        void TrackEvery(int ms)
        {
            if (trackTimer != null && trackTimer.Interval.TotalMilliseconds != ms) trackTimer.Interval = TimeSpan.FromMilliseconds(ms);
        }

        /// <summary>Hides the Dock and brings it back: <see cref="HideLogic"/> decides, this tells it what is going on.</summary>
        void Track()
        {
            if (frozen) return;
            TrackEvery(TrackSlow);
            double ms = Math.Min(200, trackClock.Elapsed.TotalMilliseconds);
            trackClock.Restart();
            if (FullScreen.Active)
            {
                if (shown) { SetShown(false); panel.ClosePanel(); menu.CloseMenu(); }
                hiding.Reset();
                return;
            }
            bool canHide = settings.AutoHide || settings.SmartHide;
            if (!canHide || settingsWin != null || panel.Busy || menu.IsOpen) { SetShown(true); hiding.Reset(); return; }
            if (!Native.GetCursorPos(out var pt)) return;
            // looking at the windows costs more than looking at the mouse: less often
            if (!settings.AutoHide && (coverAge += ms) >= 180) { coverAge = 0; covering = Covered(); }
            double x = pt.X / dpi, fromBottom = SystemParameters.PrimaryScreenHeight - pt.Y / dpi;
            // near the bottom edge, or up with something that will hide it
            if (Math.Abs(fromBottom) < 200 || (shown && (settings.AutoHide || covering))) TrackEvery(TrackFast);
            SetShown(hiding.Step(shown, ms, new HideLogic.Input
            {
                Always = settings.AutoHide,
                Covering = covering,
                Hold = menuOpen || drag != null || press != null || preview.IsVisible,
                Pressed = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0,
                OnScreen = x >= 0 && x <= SystemParameters.PrimaryScreenWidth && fromBottom >= -1 && fromBottom <= SystemParameters.PrimaryScreenHeight,
                FromBottom = fromBottom,
                FromCentre = Math.Abs(x - ActualWidth / 2),
                HalfWidth = area.ActualWidth / 2,
                Height = PlateH + Bottom,
            }));
        }

        /// <summary>
        /// Is any window in the Dock's way? Not only the active one: with a small window in front of a
        /// maximized one, the Dock would still be over the big one.
        /// </summary>
        bool Covered()
        {
            var found = Native.GetForegroundWindow();
            if (!Covers(found))
            {
                found = IntPtr.Zero;
                Native.EnumWindows((h, l) => { if (!Covers(h)) return true; found = h; return false; }, IntPtr.Zero);
            }
            LogCovered(found, found != IntPtr.Zero);
            return found != IntPtr.Zero;
        }

        /// <summary>Is this window maximized or over the Dock's place? The desktop, minimized windows and our own don't count.</summary>
        bool Covers(IntPtr h)
        {
            if (h == IntPtr.Zero || h == hwnd || Native.IsIconic(h)) return false;
            // only real app windows (the ones the Dock shows with a dot): not the desktop, overlays,
            // invisible helper windows, menus or windows without a title
            if (!DockApps.IsAppWindow(h, out _) || (Native.ExStyle(h) & Native.WS_EX_TRANSPARENT) != 0) return false;
            var r = Native.VisibleBounds(h);
            // a window on another monitor doesn't cover the Dock
            var mon = Native.PrimaryMonitor().rcMonitor;
            if (r.Right <= mon.Left || r.Left >= mon.Right || r.Bottom <= mon.Top || r.Top >= mon.Bottom) return false;
            if (Native.IsZoomed(h)) return true;
            // the Dock's rectangle at rest, in screen pixels
            double w = area.ActualWidth, sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
            double left = (sw - w) / 2 * dpi, right = (sw + w) / 2 * dpi, top = (sh - Bottom - PlateH) * dpi, bottom = sh * dpi;
            return r.Left < right && r.Right > left && r.Top < bottom && r.Bottom > top;
        }

        IntPtr lastLogged;

        /// <summary>Notes which window made the Dock hide (in %APPDATA%\Dock\ocultar.log), to find out odd cases.</summary>
        void LogCovered(IntPtr fg, bool covered)
        {
            if (!covered) { lastLogged = IntPtr.Zero; return; }
            if (fg == lastLogged) return;
            lastLogged = fg;
            var r = Native.VisibleBounds(fg);
            Log(Native.ClassName(fg) + "  \"" + Native.WindowText(fg) + "\"  " +
                System.IO.Path.GetFileName(Native.WindowProcessPath(fg) ?? "?") + "  " + r + (Native.IsZoomed(fg) ? "  maximizada" : ""));
        }

        static void Log(string text)
        {
            try
            {
                string file = System.IO.Path.Combine(DockSettings.Dir, "ocultar.log");
                var lines = File.Exists(file) ? File.ReadAllLines(file).ToList() : new List<string>();
                lines.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + text);
                File.WriteAllLines(file, lines.Skip(Math.Max(0, lines.Count - 40)));
            }
            catch { }
        }

        /// <summary>Every 2 s: stay on top, and keep the Windows taskbar hidden if it came back.</summary>
        void Watch()
        {
            if (hwnd != IntPtr.Zero && !FullScreen.Active)
                Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOACTIVATE);
            if (settings.HideTaskbar && WinTaskbar.Visible) WinTaskbar.Hide();
        }

        // =================================================================== test mode: Dock.exe --shot file.png

        /// <summary>Dock.exe --panel-shot file.png tab: a picture of the system panel open on a tab.</summary>
        public void ShotPanel(string file, string what)
        {
            frozen = true;
            panel.Shot(file, what);
        }

        /// <summary>Dock.exe --menu-shot file.png [search]: a picture of the apps menu.</summary>
        public void ShotMenu(string file, string query)
        {
            frozen = true;
            menu.Shot(file, query);
        }

        public void ShotSettings(string file)
        {
            frozen = true;
            var w = new DockSettingsWindow(settings, this) { ShowActivated = false, Topmost = false, Left = -4000 };
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Show();
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                var el = (FrameworkElement)w.Content;
                w.UpdateLayout();
                var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(el.ActualWidth * 2) + 80, (int)(el.ActualHeight * 2) + 80, 192, 192, PixelFormats.Pbgra32);
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle(new LinearGradientBrush(Theme.Col("#8796AB"), Theme.Col("#B7C3D3"), 90), null, new Rect(0, 0, el.ActualWidth + 40, el.ActualHeight + 40));
                    dc.DrawRectangle(new VisualBrush(el), null, new Rect(0, 0, el.ActualWidth + 40, el.ActualHeight + 40));
                }
                bmp.Render(dv);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using (var f = File.Create(file)) enc.Save(f);
                Application.Current.Shutdown();
            };
            t.Start();
        }

        public void Shot(string file)
        {
            frozen = true;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                // a little magnification over the second app, and its name, to see both
                var target = cells.Where(c => c.Kind == "app").Skip(1).FirstOrDefault() ?? cells.FirstOrDefault(c => c.Kind == "app");
                if (target != null)
                {
                    var p = target.Root.TranslatePoint(new Point(target.Root.ActualWidth / 2, 0), root);
                    Magnify(p.X);
                    hovered = target;
                    tipText.Text = target.Name;
                    tip.Opacity = 1;
                }
                UpdateLayout();
                PlaceTip();
                UpdateLayout();
                double pad = 30, w = area.ActualWidth + 2 * pad, h = WinH;
                // render the whole window, then keep the part around the Dock over a plain background
                var full = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(root.ActualWidth * 2), (int)(h * 2), 192, 192, PixelFormats.Pbgra32);
                full.Render(root);
                var off = area.TranslatePoint(new Point(0, 0), root);
                int cx = (int)Math.Max(0, (off.X - pad) * 2), cw = (int)Math.Min(full.PixelWidth - cx, w * 2);
                var part = new System.Windows.Media.Imaging.CroppedBitmap(full, new Int32Rect(cx, 0, cw, full.PixelHeight));
                var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(cw, full.PixelHeight, 192, 192, PixelFormats.Pbgra32);
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle(new LinearGradientBrush(Theme.Col("#8796AB"), Theme.Col("#B7C3D3"), 90), null, new Rect(0, 0, cw / 2.0, h));
                    dc.DrawImage(part, new Rect(0, 0, cw / 2.0, h));
                }
                bmp.Render(dv);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using (var f = File.Create(file)) enc.Save(f);
                Application.Current.Shutdown();
            };
            t.Start();
        }
    }
}
