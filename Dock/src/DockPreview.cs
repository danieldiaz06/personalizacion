using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace MacWin.Dock
{
    /// <summary>
    /// Previews of an app's open windows above its Dock icon, like the Windows taskbar:
    /// a live picture of each window (drawn by Windows itself) with its title.
    /// Click one to bring it to the front, middle click or × to close it.
    /// </summary>
    public class DockPreview : Window
    {
        const double MaxW = 220, MaxH = 140;

        [StructLayout(LayoutKind.Sequential)]
        struct THUMBPROPS
        {
            public int dwFlags;
            public RECT rcDestination, rcSource;
            public byte opacity;
            public bool fVisible, fSourceClientAreaOnly;
        }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        const int TNP_RECTDESTINATION = 1, TNP_OPACITY = 4, TNP_VISIBLE = 8, TNP_SOURCECLIENTAREAONLY = 0x10;
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref THUMBPROPS props);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out SIZE size);

        class Tile { public AppWindow Win; public Border Box; public IntPtr Thumb; }

        readonly StackPanel strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6) };
        readonly List<Tile> tiles = new List<Tile>();
        IntPtr hwnd;
        string key = "";
        double anchorX, anchorBottom;

        /// <summary>The app being shown.</summary>
        public DockItem Item { get; private set; }
        /// <summary>A window was picked or closed: the Dock hides the previews.</summary>
        public event Action Done;

        public DockPreview()
        {
            Theme.ApplyWindowDefaults(this);
            Title = "Dock preview";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            UseLayoutRounding = true;
            Background = Theme.Br("#FF262628");
            BorderBrush = Theme.Br("#3A3A3C");
            BorderThickness = new Thickness(1);
            Content = strip;
            hwnd = new WindowInteropHelper(this).EnsureHandle();
            Native.AddExStyle(hwnd, Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            // Windows 11: rounded corners
            int round = 2;
            Native.DwmSetWindowAttribute(hwnd, 33, ref round, 4);
            LayoutUpdated += (s, e) => PlaceThumbs();
            SizeChanged += (s, e) => Place();
        }

        /// <summary>Shows the windows of an app, centred over x (screen DIPs) with its bottom at y.</summary>
        public void ShowFor(DockItem item, double x, double bottom)
        {
            anchorX = x; anchorBottom = bottom;
            // its frame, dark or light too
            int dark = ThemeMode.Light ? 0 : 1;
            Native.DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
            Update(item, true);
            if (!IsVisible) Show();
            Place();
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOACTIVATE);
        }

        /// <summary>Fresh window list: rebuilt only if windows came, went or changed their title.</summary>
        public void Update(DockItem item, bool force = false)
        {
            string k = string.Join("|", item.Windows.Select(w => w.Handle + ":" + w.Title + ":" + (Native.IsIconic(w.Handle) ? 1 : 0)));
            Item = item;
            if (!force && k == key) return;
            key = k;
            Clear();
            if (item.Windows.Count == 0) { Done?.Invoke(); return; }
            foreach (var w in item.Windows.Take(8)) strip.Children.Add(MakeTile(item, w).Box);
        }

        public void HidePreview()
        {
            if (!IsVisible) return;
            Clear();
            key = "";
            Item = null;
            Hide();
        }

        void Clear()
        {
            foreach (var t in tiles) if (t.Thumb != IntPtr.Zero) DwmUnregisterThumbnail(t.Thumb);
            tiles.Clear();
            strip.Children.Clear();
        }

        Tile MakeTile(DockItem item, AppWindow w)
        {
            var t = new Tile { Win = w };
            double tw = MaxW, th = MaxH * 0.8;
            // minimized windows have no picture: their icon instead
            if (!Native.IsIconic(w.Handle) && DwmRegisterThumbnail(hwnd, w.Handle, out t.Thumb) == 0 &&
                DwmQueryThumbnailSourceSize(t.Thumb, out var sz) == 0 && sz.cx > 0 && sz.cy > 0)
            {
                double s = Math.Min(MaxW / sz.cx, MaxH / sz.cy);
                tw = Math.Max(90, Math.Round(sz.cx * s)); th = Math.Round(sz.cy * s);
            }
            var pic = new Border { Width = tw, Height = th, Background = Theme.Br("#14FFFFFF"), CornerRadius = new CornerRadius(4) };
            if (t.Thumb == IntPtr.Zero && item.Icon != null)
                pic.Child = new Image { Source = item.Icon, Width = 48, Height = 48, Opacity = 0.9 };

            var title = new TextBlock { Text = string.IsNullOrWhiteSpace(w.Title) ? item.Name : w.Title, Foreground = Theme.Br("#FFFFFF"), FontSize = 12,
                                        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 4, 0) };
            var icon = new Image { Source = item.Icon, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
            var cross = new TextBlock { Text = "✕", Foreground = Theme.Br("#FFFFFF"), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var close = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(4), Background = Brushes.Transparent, Opacity = 0, Cursor = Cursors.Hand, Child = cross };
            close.MouseEnter += (s, e) => { close.Background = Theme.Br("#C42B1C"); cross.Foreground = Brushes.White; };
            close.MouseLeave += (s, e) => { close.Background = Brushes.Transparent; cross.Foreground = Theme.Br("#FFFFFF"); };
            close.MouseLeftButtonUp += (s, e) => { DockApps.Close(w); e.Handled = true; };
            close.MouseLeftButtonDown += (s, e) => e.Handled = true;

            var head = new DockPanel { Width = tw, Height = 24, Margin = new Thickness(0, 0, 0, 6), LastChildFill = true };
            DockPanel.SetDock(icon, System.Windows.Controls.Dock.Left);
            DockPanel.SetDock(close, System.Windows.Controls.Dock.Right);
            head.Children.Add(icon);
            head.Children.Add(close);
            head.Children.Add(title);

            var col = new StackPanel();
            col.Children.Add(head);
            col.Children.Add(pic);
            t.Box = new Border { Child = col, Padding = new Thickness(8), Margin = new Thickness(2), CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, Tag = pic };
            t.Box.MouseEnter += (s, e) => { t.Box.Background = Theme.Br("#22FFFFFF"); close.Opacity = 1; };
            t.Box.MouseLeave += (s, e) => { t.Box.Background = Brushes.Transparent; close.Opacity = 0; };
            t.Box.MouseLeftButtonUp += (s, e) => { Native.Activate(w.Handle); Done?.Invoke(); };
            t.Box.MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) DockApps.Close(w); };
            tiles.Add(t);
            return t;
        }

        /// <summary>Each live picture over its box, in the window's own pixels.</summary>
        void PlaceThumbs()
        {
            if (tiles.Count == 0 || !IsVisible) return;
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            foreach (var t in tiles)
            {
                if (t.Thumb == IntPtr.Zero || !(t.Box.Tag is Border pic) || !pic.IsVisible) continue;
                var p = pic.TranslatePoint(new Point(0, 0), this);
                var props = new THUMBPROPS
                {
                    dwFlags = TNP_RECTDESTINATION | TNP_VISIBLE | TNP_OPACITY | TNP_SOURCECLIENTAREAONLY,
                    rcDestination = new RECT((int)Math.Round(p.X * dpi), (int)Math.Round(p.Y * dpi),
                                             (int)Math.Round((p.X + pic.ActualWidth) * dpi), (int)Math.Round((p.Y + pic.ActualHeight) * dpi)),
                    opacity = 255, fVisible = true, fSourceClientAreaOnly = false,
                };
                DwmUpdateThumbnailProperties(t.Thumb, ref props);
            }
        }

        void Place()
        {
            if (ActualWidth <= 0) return;
            double sw = SystemParameters.PrimaryScreenWidth;
            Left = Math.Max(8, Math.Min(sw - ActualWidth - 8, anchorX - ActualWidth / 2));
            Top = anchorBottom - ActualHeight;
        }

        /// <summary>Is the mouse over the previews? (screen pixels)</summary>
        public bool Contains(POINT pt, double dpi)
        {
            if (!IsVisible) return false;
            double x = pt.X / dpi, y = pt.Y / dpi;
            return x >= Left - 4 && x <= Left + ActualWidth + 4 && y >= Top - 4 && y <= Top + ActualHeight + 12;
        }
    }
}
