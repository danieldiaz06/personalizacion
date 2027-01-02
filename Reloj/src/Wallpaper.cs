using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MacWin.Reloj
{
    // =====================================================================================
    // Settings
    // =====================================================================================

    public class WallSettings
    {
        /// <summary>The picture behind everything; empty: the Windows wallpaper.</summary>
        public string Image { get; set; } = "";
        /// <summary>The same picture with only the subject (the rest transparent): it goes in front of the time.</summary>
        public string Cutout { get; set; } = "";
        /// <summary>The picture the cutout was made from: if the background changes, the cutout no longer fits.</summary>
        public string CutoutFor { get; set; } = "";
        /// <summary>Where the middle of the time goes, as a share of the screen's height.</summary>
        public double Position { get; set; } = 0.36;
        /// <summary>Height of the digits as a share of the screen's height.</summary>
        public double Size { get; set; } = 0.30;
        /// <summary>"fina", "normal" or "gruesa".</summary>
        public string Weight { get; set; } = "normal";
        /// <summary>"auto" (a lighter or darker tone of the background), "blanco", "negro".</summary>
        public string Color { get; set; } = "auto";
        public bool Date { get; set; } = true;

        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Reloj");
        static string FileName => Path.Combine(Dir, "fondo.json");
        /// <summary>Where the picture goes for Paint to remove its background.</summary>
        public static string PaintFile => Path.Combine(Dir, "sujeto.png");

        public static WallSettings Load()
        {
            try
            {
                if (File.Exists(FileName))
                    return new JavaScriptSerializer().Deserialize<WallSettings>(File.ReadAllText(FileName)) ?? new WallSettings();
            }
            catch { }
            return new WallSettings();
        }

        public void Save()
        {
            if (RelojApp.ShotMode) return;
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(FileName, new JavaScriptSerializer().Serialize(this));
            }
            catch { }
        }

        /// <summary>The picture in use: the chosen one, or the Windows wallpaper.</summary>
        [ScriptIgnore]
        public string Background => !string.IsNullOrEmpty(Image) && File.Exists(Image) ? Image : WindowsWallpaper();

        /// <summary>The cutout, only if it was made from the picture in use.</summary>
        [ScriptIgnore]
        public string ActiveCutout =>
            !string.IsNullOrEmpty(Cutout) && File.Exists(Cutout) && string.Equals(CutoutFor, Background, StringComparison.OrdinalIgnoreCase) ? Cutout : null;

        static readonly string Transcoded = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
        /// <summary>A copy of Windows' own picture, for when the registry points to none: once the clock runs, Windows' copy is ours.</summary>
        static string SavedCopy => Path.Combine(Dir, "fondo-windows.jpg");

        static string RegistryWallpaper()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                {
                    string p = k?.GetValue("WallPaper") as string;
                    if (!string.IsNullOrEmpty(p) && File.Exists(p) && !string.Equals(Path.GetFullPath(p), Transcoded, StringComparison.OrdinalIgnoreCase)) return p;
                }
            }
            catch { }
            return null;
        }

        /// <summary>
        /// Exists while the desktop shows our picture. If the clock is closed without giving the wallpaper back
        /// (Windows shuts down, the process is killed), it stays: then Windows' copy is an old clock, not yours.
        /// </summary>
        static string OursShown => Path.Combine(Dir, "fondo-puesto");

        /// <summary>Call before the clock draws anything: keeps Windows' picture if the registry has no file for it.</summary>
        public static void KeepWindowsCopy()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                // only while Windows' copy is still yours: otherwise the old time would end up under the new one
                if (!File.Exists(OursShown) && RegistryWallpaper() == null && File.Exists(Transcoded)) File.Copy(Transcoded, SavedCopy, true);
                File.WriteAllText(OursShown, "");
            }
            catch { }
        }

        /// <summary>Your wallpaper is back on the desktop: Windows' copy is yours again.</summary>
        public static void WindowsCopyIsYours()
        {
            try { File.Delete(OursShown); } catch { }
        }

        public static string WindowsWallpaper() => RegistryWallpaper() ?? (File.Exists(SavedCopy) ? SavedCopy : null);

        /// <summary>Windows' plain background colour, for when there is no picture.</summary>
        public static Color WindowsColor()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors"))
                {
                    var parts = (k?.GetValue("Background") as string ?? "").Split(' ');
                    if (parts.Length == 3) return System.Windows.Media.Color.FromRgb(byte.Parse(parts[0]), byte.Parse(parts[1]), byte.Parse(parts[2]));
                }
            }
            catch { }
            return System.Windows.Media.Color.FromRgb(30, 30, 30);
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool StartsWithWindows
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue("Reloj") != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue("Reloj", "\"" + System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName + "\"");
                    else k.DeleteValue("Reloj", false);
                }
            }
        }
    }

    // =====================================================================================
    // Pictures
    // =====================================================================================

    static class Pictures
    {
        /// <summary>Reads a picture without keeping the file open (Paint must be able to save it again).</summary>
        public static BitmapSource Load(string path, int maxWidth)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                var bytes = File.ReadAllBytes(path);
                int width;
                using (var ms = new MemoryStream(bytes))
                    width = BitmapFrame.Create(ms, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).PixelWidth;
                var b = new BitmapImage();
                b.BeginInit();
                b.StreamSource = new MemoryStream(bytes);
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (maxWidth > 0 && width > maxWidth) b.DecodePixelWidth = maxWidth;
                b.EndInit();
                // only the pixels: the BitmapImage would keep the whole file in memory too
                var only = new CachedBitmap(b, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                only.Freeze();
                return only;
            }
            catch { return null; }
        }

        static byte[] Pixels(BitmapSource src, out int w, out int h)
        {
            var c = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            w = c.PixelWidth; h = c.PixelHeight;
            var px = new byte[w * h * 4];
            c.CopyPixels(px, w * 4, 0);
            return px;
        }

        /// <summary>Whether part of the picture is see-through (Paint removed its background).</summary>
        public static bool HasTransparency(string path)
        {
            var b = Load(path, 160);
            if (b == null) return false;
            var px = Pixels(b, out int w, out int h);
            int clear = 0;
            for (int i = 3; i < px.Length; i += 4) if (px[i] < 200) clear++;
            return clear > w * h / 50;
        }

        /// <summary>
        /// The colour of the time when it goes with the background: the average colour of the band where it
        /// stands, lighter on a dark picture and darker on a light one (like the clocks of the iPhone lock screen).
        /// </summary>
        public static Color Tone(BitmapSource bg, double centre, Color plain)
        {
            double r = plain.R, g = plain.G, b = plain.B;
            if (bg != null)
            {
                try
                {
                    var small = new TransformedBitmap(bg, new ScaleTransform(96.0 / bg.PixelWidth, 96.0 / bg.PixelWidth));
                    var px = Pixels(small, out int w, out int h);
                    int y0 = (int)(h * Math.Max(0, centre - 0.2)), y1 = (int)(h * Math.Min(1, centre + 0.2));
                    double n = 0; r = g = b = 0;
                    for (int y = y0; y < y1; y++)
                        for (int x = w / 6; x < w - w / 6; x++)
                        {
                            int i = (y * w + x) * 4;
                            b += px[i]; g += px[i + 1]; r += px[i + 2]; n++;
                        }
                    if (n > 0) { r /= n; g /= n; b /= n; }
                }
                catch { }
            }
            ToHsl(r / 255, g / 255, b / 255, out double hu, out double s, out double l);
            if (l < 0.55) { l = Math.Min(0.8, l + 0.26); s = Math.Min(0.75, s * 0.95); }
            else { l = Math.Max(0.12, l - 0.32); s = Math.Min(0.75, s * 0.95); }
            FromHsl(hu, s, l, out r, out g, out b);
            return System.Windows.Media.Color.FromRgb((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
        }

        static void ToHsl(double r, double g, double b, out double h, out double s, out double l)
        {
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            l = (max + min) / 2; h = s = 0;
            if (max == min) return;
            double d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h /= 6;
        }

        static void FromHsl(double h, double s, double l, out double r, out double g, out double b)
        {
            if (s == 0) { r = g = b = l; return; }
            double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
            r = Hue(p, q, h + 1.0 / 3); g = Hue(p, q, h); b = Hue(p, q, h - 1.0 / 3);
        }

        static double Hue(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 0.5) return q;
            if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
            return p;
        }

        /// <summary>Saves any picture as a PNG (for Paint).</summary>
        public static void SavePng(BitmapSource src, string file)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(src));
            using (var f = File.Create(file)) enc.Save(f);
        }
    }

    // =====================================================================================
    // What one screen shows: the picture, the time, and the subject in front of the time
    // =====================================================================================

    public class Scene : Grid
    {
        static readonly CultureInfo es = new CultureInfo("es-ES");
        readonly WallSettings s;
        readonly Canvas layer = new Canvas();
        readonly System.Windows.Shapes.Path time = new System.Windows.Shapes.Path();
        readonly TextBlock date = new TextBlock();
        readonly Typeface face;
        readonly Brush ink;
        DateTime shown = DateTime.Now;

        public Scene(WallSettings settings, BitmapSource bg, BitmapSource fg)
        {
            s = settings;
            ClipToBounds = true;
            Color plain = WallSettings.WindowsColor();
            Background = new SolidColorBrush(plain);
            // the picture fills the screen, as Windows does with "Rellenar"; the cutout goes over it the same way
            if (bg != null) Children.Add(new Image { Source = bg, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });

            Color c = s.Color == "blanco" ? Colors.White : s.Color == "negro" ? System.Windows.Media.Color.FromRgb(20, 20, 22) : Pictures.Tone(bg, s.Position, plain);
            ink = new SolidColorBrush(c);
            ink.Freeze();
            var weight = s.Weight == "fina" ? FontWeights.Light : s.Weight == "gruesa" ? FontWeights.Bold : FontWeights.SemiBold;
            face = new Typeface(Theme.UiFontDisplay, FontStyles.Normal, weight, FontStretches.Normal);
            time.Fill = ink;
            date.FontFamily = Theme.UiFontDisplay;
            date.FontWeight = FontWeights.SemiBold;
            date.Foreground = ink;
            date.Opacity = 0.9;
            layer.Children.Add(time);
            if (s.Date) layer.Children.Add(date);
            Children.Add(layer);

            if (fg != null) Children.Add(new Image { Source = fg, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });

            SizeChanged += (o, e) => Layout_();
        }

        public void Tick(DateTime now) { shown = now; Layout_(); }

        /// <summary>
        /// Draws the time as a shape, so it can be placed exactly by the ink of its digits (a text box has room
        /// above and below them): the digits are the chosen share of the screen's height, centred on its place.
        /// </summary>
        void Layout_()
        {
            double w = ActualWidth > 0 ? ActualWidth : Width, h = ActualHeight > 0 ? ActualHeight : Height;
            if (double.IsNaN(h) || h <= 0) return;
            // the digits are about 0.7 of the font size
            double fs = h * s.Size / 0.7;
            var ft = new FormattedText(shown.ToString("H:mm", es), es, FlowDirection.LeftToRight, face, fs, ink, 1.0);
            var g = ft.BuildGeometry(new Point(0, 0));
            var b = g.Bounds;
            double left = (w - b.Width) / 2, top = h * s.Position - b.Height / 2;
            top = Math.Max(h * 0.04, Math.Min(h - b.Height - h * 0.04, top));
            g.Transform = new TranslateTransform(left - b.X, top - b.Y);
            time.Data = g;

            string d = shown.ToString("dddd, d 'de' MMMM", es);
            date.Text = char.ToUpper(d[0], es) + d.Substring(1);
            date.FontSize = Math.Max(14, b.Height * 0.15);
            date.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(date, (w - date.DesiredSize.Width) / 2);
            Canvas.SetTop(date, Math.Max(0, top - date.DesiredSize.Height - b.Height * 0.06));
        }
    }

    // =====================================================================================
    // The wallpaper itself: the scene, drawn to a picture once a minute
    // =====================================================================================

    /// <summary>
    /// Draws the scene for the main screen and hands it to Windows as the wallpaper, once a minute. It is set for
    /// this session only (the registry keeps your own wallpaper), so on exit or after a restart yours comes back.
    /// Putting a window behind the icons, as Wallpaper Engine does, doesn't show on Windows 11 24H2 and later.
    /// </summary>
    public class WallpaperHost
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(uint action, uint param, string value, uint winIni);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        const uint SPI_SETDESKWALLPAPER = 0x0014;

        readonly WallSettings settings;
        bool attached;
        int width, height, flip;
        string lastFile;

        public WallpaperHost(WallSettings s) { settings = s; }

        /// <summary>The main screen in pixels.</summary>
        static void ScreenSize(out int w, out int h) { w = GetSystemMetrics(0); h = GetSystemMetrics(1); }

        /// <summary>Shows the scene for the screen as it is now (new picture, cutout or options).</summary>
        public void Attach()
        {
            ScreenSize(out width, out height);
            attached = width > 0 && height > 0;
            Tick(DateTime.Now);
        }

        /// <summary>The scene is built for each picture and let go: kept, it would hold the background in memory all day.</summary>
        Scene Build()
        {
            var bg = Pictures.Load(settings.Background, Math.Max(width, height * 16 / 9));
            string fgPath = settings.ActiveCutout;
            var fg = fgPath != null ? Pictures.Load(fgPath, bg?.PixelWidth ?? width) : null;
            return new Scene(settings, bg, fg) { Width = width, Height = height };
        }

        public void Detach() { attached = false; }

        public void Tick(DateTime now)
        {
            if (!attached) return;
            try
            {
                var bmp = Render(now);
                Directory.CreateDirectory(WallSettings.Dir);
                // a new name each time: Windows doesn't reload a picture whose path it already shows
                flip = 1 - flip;
                string file = Path.Combine(WallSettings.Dir, "pantalla" + flip + ".jpg");
                var enc = new JpegBitmapEncoder { QualityLevel = 95 };
                enc.Frames.Add(BitmapFrame.Create(bmp));
                using (var f = File.Create(file)) enc.Save(f);
                SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, file, 0);   // no SPIF_UPDATEINIFILE: this session only
                if (lastFile != null && lastFile != file) try { File.Delete(lastFile); } catch { }
                lastFile = file;
                Memory.ReleaseLater();
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(Path.Combine(WallSettings.Dir, "errores.log"), DateTime.Now + "  " + ex + Environment.NewLine + Environment.NewLine); } catch { }
            }
        }

        RenderTargetBitmap Render(DateTime now)
        {
            var scene = Build();
            scene.Tick(now);
            scene.Measure(new Size(width, height));
            scene.Arrange(new Rect(0, 0, width, height));
            scene.UpdateLayout();
            var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(scene);
            bmp.Freeze();
            return bmp;
        }

        /// <summary>The screen changed size: draw again for the new one.</summary>
        public bool Lost()
        {
            ScreenSize(out int w, out int h);
            return w != width || h != height;
        }

        /// <summary>Reloj.exe --probe file.png: what is being shown right now.</summary>
        public void Probe(string file)
        {
            if (!attached) { File.WriteAllText(file + ".txt", "sin escena"); return; }
            Pictures.SavePng(Render(DateTime.Now), file);
        }

        /// <summary>Gives the desktop back your own wallpaper (the one the registry still has).</summary>
        public static void RestoreWindowsWallpaper()
        {
            string own = WallSettings.WindowsWallpaper();
            if (own != null && SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, own, 0)) WallSettings.WindowsCopyIsYours();
            foreach (var f in new[] { "pantalla0.jpg", "pantalla1.jpg" })
                try { File.Delete(Path.Combine(WallSettings.Dir, f)); } catch { }
        }
    }

    // =====================================================================================
    // The app: the wallpaper, its timer, and its menu in the notification area
    // =====================================================================================

    public class WallpaperClock
    {
        public readonly WallSettings Settings = WallSettings.Load();
        readonly WallpaperHost wall;
        readonly System.Windows.Forms.NotifyIcon tray;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        FileSystemWatcher paintWatch;
        readonly DispatcherTimer minute;
        int lastMinute = -1;
        string lastWindows;

        public WallpaperClock()
        {
            WallSettings.KeepWindowsCopy();
            wall = new WallpaperHost(Settings);
            wall.Attach();
            lastWindows = WallSettings.WindowsWallpaper();
            lastMinute = DateTime.Now.Minute;

            // asleep until the minute changes, instead of looking every second
            minute = new DispatcherTimer(DispatcherPriority.Background, ui);
            minute.Tick += (s, e) => CheckTime();
            CheckTime();
            // back from sleep, or the clock was changed: don't wait for the next minute
            SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Resume) ui.BeginInvoke(new Action(CheckTime)); };
            SystemEvents.TimeChanged += (s, e) => ui.BeginInvoke(new Action(CheckTime));

            SystemEvents.DisplaySettingsChanged += (s, e) => ui.BeginInvoke(new Action(() => wall.Attach()));
            // the Windows wallpaper changed and it's the one we show
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                // only when you chose another wallpaper in Windows, not when we set ours
                if (e.Category == UserPreferenceCategory.Desktop && string.IsNullOrEmpty(Settings.Image))
                    ui.BeginInvoke(new Action(() =>
                    {
                        string now = WallSettings.WindowsWallpaper();
                        if (now != lastWindows) { lastWindows = now; Rebuild(); }
                    }));
            };

            tray = new System.Windows.Forms.NotifyIcon { Text = "Reloj de fondo", Visible = true };
            try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName); } catch { }
            tray.MouseUp += (s, e) => ShowMenu();
            WatchPaint();
            int probe = Array.IndexOf(Environment.GetCommandLineArgs(), "--probe");
            if (probe >= 0 && Environment.GetCommandLineArgs().Length > probe + 1)
            {
                string file = Environment.GetCommandLineArgs()[probe + 1];
                new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Background, (s, e) => { ((DispatcherTimer)s).Stop(); wall.Probe(file); }, ui);
            }
        }

        void CheckTime()
        {
            var now = DateTime.Now;
            if (wall.Lost()) { lastMinute = now.Minute; wall.Attach(); }
            else if (now.Minute != lastMinute) { lastMinute = now.Minute; wall.Tick(now); }
            now = DateTime.Now;
            minute.Interval = TimeSpan.FromMilliseconds(60000 - now.Second * 1000 - now.Millisecond + 30);
            minute.Start();
        }

        public void Close()
        {
            tray.Visible = false;
            tray.Dispose();
            wall.Detach();
            WallpaperHost.RestoreWindowsWallpaper();
        }

        void Rebuild()
        {
            Settings.Save();
            wall.Attach();
            lastMinute = DateTime.Now.Minute;
        }

        // =================================================================== the subject in front, with Paint

        /// <summary>Opens the picture in Paint; when it's saved with its background removed, it goes in front of the time.</summary>
        void CutWithPaint()
        {
            string bg = Settings.Background;
            var img = Pictures.Load(bg, 0);
            if (img == null) { MacDialog.Alert("Reloj", "No encuentro la imagen del fondo. Elige una con «Elegir imagen…»."); return; }
            try
            {
                Directory.CreateDirectory(WallSettings.Dir);
                Pictures.SavePng(img, WallSettings.PaintFile);
                Settings.CutoutFor = bg;
                Settings.Save();
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("mspaint.exe", "\"" + WallSettings.PaintFile + "\"") { UseShellExecute = true });
            }
            catch (Exception ex) { MacDialog.Alert("Reloj", "No se pudo abrir Paint: " + ex.Message); return; }
            MacDialog.Alert("Recortar con Paint",
                "En Paint, pulsa «Quitar fondo» (arriba, en Imagen) y guarda con Ctrl+S.\n\nEn cuanto guardes, lo que quede de la imagen se pondrá delante de la hora.");
        }

        void WatchPaint()
        {
            try
            {
                Directory.CreateDirectory(WallSettings.Dir);
                paintWatch = new FileSystemWatcher(WallSettings.Dir, "sujeto.png") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
                DispatcherTimer wait = null;
                FileSystemEventHandler on = (s, e) => ui.BeginInvoke(new Action(() =>
                {
                    // Paint writes in steps: wait until it's done
                    wait?.Stop();
                    wait = new DispatcherTimer(TimeSpan.FromMilliseconds(900), DispatcherPriority.Background, (o, a) =>
                    {
                        ((DispatcherTimer)o).Stop();
                        if (!Pictures.HasTransparency(WallSettings.PaintFile)) return;
                        Settings.Cutout = WallSettings.PaintFile;
                        if (string.IsNullOrEmpty(Settings.CutoutFor)) Settings.CutoutFor = Settings.Background;
                        Rebuild();
                    }, ui);
                }));
                paintWatch.Changed += on;
                paintWatch.Created += on;
                paintWatch.Renamed += (s, e) => on(s, e);
                paintWatch.EnableRaisingEvents = true;
            }
            catch { }
        }

        void PickImage()
        {
            var d = new OpenFileDialog { Title = "Imagen de fondo", Filter = "Imágenes|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.jfif|Todos los archivos|*.*" };
            if (d.ShowDialog() != true) return;
            Settings.Image = d.FileName;
            Rebuild();
            if (Settings.ActiveCutout == null && MacDialog.Confirm("Reloj", "¿Quieres poner algo de la imagen delante de la hora? Se abrirá en Paint para quitarle el fondo.", "Recortar con Paint", "Ahora no"))
                CutWithPaint();
        }

        void PickCutout()
        {
            var d = new OpenFileDialog { Title = "Recorte (la misma imagen, con el fondo transparente)", Filter = "PNG|*.png|Todos los archivos|*.*" };
            if (d.ShowDialog() != true) return;
            if (!Pictures.HasTransparency(d.FileName)) { MacDialog.Alert("Reloj", "Esa imagen no tiene partes transparentes. Tiene que ser la misma imagen del fondo, sin el fondo."); return; }
            Settings.Cutout = d.FileName;
            Settings.CutoutFor = Settings.Background;
            Rebuild();
        }

        // =================================================================== menu

        void ShowMenu()
        {
            var m = new ContextMenu();
            var bg = new MenuItem { Header = "Fondo" };
            Pick(bg, "El fondo de Windows", string.IsNullOrEmpty(Settings.Image), () => Settings.Image = "");
            Add(bg, "Elegir imagen…", PickImage);
            m.Items.Add(bg);

            var front = new MenuItem { Header = "Delante de la hora" };
            Add(front, "Recortar el sujeto con Paint…", CutWithPaint);
            Add(front, "Elegir recorte (PNG transparente)…", PickCutout);
            var none = Add(front, "Nada", () => { Settings.Cutout = ""; Rebuild(); });
            none.IsCheckable = true; none.IsChecked = Settings.ActiveCutout == null;
            m.Items.Add(front);
            m.Items.Add(new Separator());

            var pos = new MenuItem { Header = "Posición" };
            Pick(pos, "Arriba", Settings.Position < 0.3, () => Settings.Position = 0.26);
            Pick(pos, "Detrás del centro", Settings.Position >= 0.3 && Settings.Position < 0.45, () => Settings.Position = 0.36);
            Pick(pos, "Centro", Settings.Position >= 0.45 && Settings.Position < 0.6, () => Settings.Position = 0.5);
            Pick(pos, "Abajo", Settings.Position >= 0.6, () => Settings.Position = 0.72);
            m.Items.Add(pos);
            var size = new MenuItem { Header = "Tamaño" };
            Pick(size, "Mediano", Settings.Size < 0.26, () => Settings.Size = 0.2);
            Pick(size, "Grande", Settings.Size >= 0.26 && Settings.Size < 0.34, () => Settings.Size = 0.3);
            Pick(size, "Enorme", Settings.Size >= 0.34, () => Settings.Size = 0.4);
            m.Items.Add(size);
            var weight = new MenuItem { Header = "Grosor" };
            Pick(weight, "Fina", Settings.Weight == "fina", () => Settings.Weight = "fina");
            Pick(weight, "Normal", Settings.Weight == "normal", () => Settings.Weight = "normal");
            Pick(weight, "Gruesa", Settings.Weight == "gruesa", () => Settings.Weight = "gruesa");
            m.Items.Add(weight);
            var color = new MenuItem { Header = "Color" };
            Pick(color, "A juego con el fondo", Settings.Color == "auto", () => Settings.Color = "auto");
            Pick(color, "Blanco", Settings.Color == "blanco", () => Settings.Color = "blanco");
            Pick(color, "Negro", Settings.Color == "negro", () => Settings.Color = "negro");
            m.Items.Add(color);
            Pick(m, "Fecha encima de la hora", Settings.Date, () => Settings.Date = !Settings.Date);
            m.Items.Add(new Separator());
            var start = Add(m, "Iniciar con Windows", () => WallSettings.StartsWithWindows = !WallSettings.StartsWithWindows);
            start.IsCheckable = true; start.IsChecked = WallSettings.StartsWithWindows;
            Add(m, "Salir del reloj", () => Application.Current.Shutdown());

            m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            m.IsOpen = true;
            MenuWatch.Watch(m);
        }

        void Pick(ItemsControl parent, string header, bool on, Action set)
        {
            var mi = Add(parent, header, () => { set(); Rebuild(); });
            mi.IsCheckable = true; mi.IsChecked = on;
        }

        static MenuItem Add(ItemsControl m, string header, Action a)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (s, e) => a();
            m.Items.Add(mi);
            return mi;
        }

        // =================================================================== test mode

        /// <summary>Reloj.exe --shot file.png [fondo] [recorte]: draws one 1920×1080 screen to a picture.</summary>
        public static void Shot(string file, string bgPath, string fgPath)
        {
            var s = WallSettings.Load();
            if (bgPath != null) s.Image = bgPath;
            var bg = Pictures.Load(bgPath ?? s.Background, 1920);
            var fg = fgPath != null ? Pictures.Load(fgPath, bg?.PixelWidth ?? 1920) : (bgPath == null && s.ActiveCutout != null ? Pictures.Load(s.ActiveCutout, bg?.PixelWidth ?? 1920) : null);
            var scene = new Scene(s, bg, fg) { Width = 1920, Height = 1080 };
            scene.Measure(new Size(1920, 1080));
            scene.Arrange(new Rect(0, 0, 1920, 1080));
            scene.UpdateLayout();
            var bmp = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(scene);
            Pictures.SavePng(bmp, file);
        }
    }
}
