using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;

namespace MacWin.Dock
{
    /// <summary>What is playing in Windows (Spotify, browsers, Media Player...), through the system media controls.</summary>
    public class MediaService
    {
        GlobalSystemMediaTransportControlsSessionManager manager;
        GlobalSystemMediaTransportControlsSession session;
        readonly Dispatcher ui;

        public string Title { get; private set; }
        public string Artist { get; private set; }
        public string AppId { get; private set; }
        public ImageSource Art { get; private set; }
        public Color ArtColor { get; private set; } = Color.FromRgb(0x0A, 0x84, 0xFF);
        public bool HasSession => session != null && !string.IsNullOrEmpty(Title);
        public bool IsPlaying { get; private set; }

        TimeSpan position, duration;
        DateTime positionAt;

        /// <summary>Anything changed (state, track, art).</summary>
        public event Action Changed;
        /// <summary>A new song started.</summary>
        public event Action TrackChanged;

        public MediaService(Dispatcher ui) { this.ui = ui; }

        public async Task StartAsync()
        {
            try
            {
                manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                manager.CurrentSessionChanged += (s, e) => Post(Attach);
                Attach();
            }
            catch { }
        }

        void Post(Action a) => ui.BeginInvoke(a);

        void Attach()
        {
            GlobalSystemMediaTransportControlsSession s = null;
            try { s = manager?.GetCurrentSession(); } catch { }
            if (s == session && s != null) return;
            session = s;
            if (s == null)
            {
                Title = Artist = AppId = null; Art = null; IsPlaying = false;
                Changed?.Invoke();
                return;
            }
            s.MediaPropertiesChanged += (x, e) => { if (x == session) Post(() => _ = LoadPropertiesAsync()); };
            s.PlaybackInfoChanged += (x, e) => { if (x == session) Post(LoadPlayback); };
            s.TimelinePropertiesChanged += (x, e) => { if (x == session) Post(LoadTimeline); };
            try { AppId = s.SourceAppUserModelId; } catch { }
            LoadPlayback();
            LoadTimeline();
            _ = LoadPropertiesAsync();
        }

        void LoadPlayback()
        {
            try { IsPlaying = session?.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
            catch { IsPlaying = false; }
            LoadTimeline();
            Changed?.Invoke();
        }

        void LoadTimeline()
        {
            try
            {
                var t = session?.GetTimelineProperties();
                if (t == null) { duration = TimeSpan.Zero; return; }
                duration = t.EndTime - t.StartTime;
                position = t.Position - t.StartTime;
                positionAt = t.LastUpdatedTime.LocalDateTime;
                if (positionAt > DateTime.Now || positionAt.Year < 2000) positionAt = DateTime.Now;
            }
            catch { duration = TimeSpan.Zero; }
        }

        async Task LoadPropertiesAsync()
        {
            var s = session;
            if (s == null) return;
            try
            {
                var p = await s.TryGetMediaPropertiesAsync();
                if (s != session) return;
                string oldTitle = Title, oldArtist = Artist;
                Title = p.Title;
                Artist = string.IsNullOrEmpty(p.Artist) ? p.AlbumArtist : p.Artist;
                ImageSource art = null;
                if (p.Thumbnail != null)
                {
                    try
                    {
                        using (var ras = await p.Thumbnail.OpenReadAsync())
                        using (var stream = ras.AsStreamForRead())
                        {
                            var ms = new MemoryStream();
                            await stream.CopyToAsync(ms);
                            ms.Position = 0;
                            var bmp = new BitmapImage();
                            bmp.BeginInit();
                            bmp.CacheOption = BitmapCacheOption.OnLoad;
                            bmp.DecodePixelWidth = 200;
                            bmp.StreamSource = ms;
                            bmp.EndInit();
                            bmp.Freeze();
                            art = CropSquare(bmp);
                        }
                    }
                    catch { }
                }
                Art = art;
                ArtColor = art != null ? Average(art as BitmapSource) : Color.FromRgb(0x0A, 0x84, 0xFF);
                LoadTimeline();
                Changed?.Invoke();
                if (!string.IsNullOrEmpty(Title) && (Title != oldTitle || Artist != oldArtist)) TrackChanged?.Invoke();
            }
            catch { }
        }

        /// <summary>Some apps (Spotify in browsers, YouTube) send 16:9 thumbnails with bars: keep the centred square.</summary>
        static BitmapSource CropSquare(BitmapSource b)
        {
            int w = b.PixelWidth, h = b.PixelHeight;
            if (w == h || w <= 0 || h <= 0) return b;
            int s = Math.Min(w, h);
            var c = new CroppedBitmap(b, new System.Windows.Int32Rect((w - s) / 2, (h - s) / 2, s, s));
            c.Freeze();
            return c;
        }

        /// <summary>Average color of the cover, brightened, for the equalizer bars.</summary>
        static Color Average(BitmapSource b)
        {
            try
            {
                var small = new TransformedBitmap(b, new ScaleTransform(8.0 / b.PixelWidth, 8.0 / b.PixelHeight));
                var conv = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
                int w = conv.PixelWidth, h = conv.PixelHeight;
                var px = new byte[w * h * 4];
                conv.CopyPixels(px, w * 4, 0);
                double r = 0, g = 0, bl = 0, total = 0;
                for (int i = 0; i < px.Length; i += 4)
                {
                    // skip near-black and near-white pixels: they make dull colors
                    int max = Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])), min = Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]));
                    if (max < 40 || min > 225) continue;
                    double weight = 1 + (max - min) / 40.0;   // prefer saturated pixels
                    bl += px[i] * weight; g += px[i + 1] * weight; r += px[i + 2] * weight; total += weight;
                }
                if (total == 0) return Color.FromRgb(0xE0, 0xE0, 0xE0);
                r /= total; g /= total; bl /= total;
                // lift so it reads on black
                double m = Math.Max(r, Math.Max(g, bl));
                double k = m < 170 ? 170 / Math.Max(1, m) : 1;
                return Color.FromRgb((byte)Math.Min(255, r * k), (byte)Math.Min(255, g * k), (byte)Math.Min(255, bl * k));
            }
            catch { return Color.FromRgb(0xE0, 0xE0, 0xE0); }
        }

        public TimeSpan Duration => duration;
        public TimeSpan Position
        {
            get
            {
                if (duration <= TimeSpan.Zero) return TimeSpan.Zero;
                var p = position + (IsPlaying ? DateTime.Now - positionAt : TimeSpan.Zero);
                return p < TimeSpan.Zero ? TimeSpan.Zero : p > duration ? duration : p;
            }
        }

        public bool PlayPause() { var s = session; if (s == null) return false; _ = s.TryTogglePlayPauseAsync(); return true; }
        public bool Next() { var s = session; if (s == null) return false; _ = s.TrySkipNextAsync(); return true; }
        public bool Previous() { var s = session; if (s == null) return false; _ = s.TrySkipPreviousAsync(); return true; }

        public void Seek(double fraction)
        {
            var s = session;
            if (s == null || duration <= TimeSpan.Zero) return;
            try
            {
                var t = s.GetTimelineProperties();
                long ticks = (t.StartTime + TimeSpan.FromTicks((long)(duration.Ticks * fraction))).Ticks;
                _ = s.TryChangePlaybackPositionAsync(ticks);
            }
            catch { }
        }

        /// <summary>Brings the app that is playing to the front.</summary>
        public void OpenSourceApp()
        {
            if (string.IsNullOrEmpty(AppId)) return;
            try
            {
                string id = AppId;
                // classic apps report their exe name (Spotify.exe); store apps an AUMID
                if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var p in System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(id)))
                        if (p.MainWindowHandle != IntPtr.Zero) { Native.Activate(p.MainWindowHandle); return; }
                }
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "shell:AppsFolder\\" + id) { UseShellExecute = true });
            }
            catch { }
        }
    }
}
