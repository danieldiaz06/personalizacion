using System;
using System.IO;
using System.Threading;
using System.Windows;

namespace MacWin.Reloj
{
    public class RelojApp : Application
    {
        static Mutex mutex;
        /// <summary>Running only to take a picture (--shot): don't save anything.</summary>
        public static bool ShotMode;

        [STAThread]
        public static int Main(string[] args)
        {
            // --shot file.png [fondo] [recorte]: draws the wallpaper to a picture and exits
            int shot = Array.IndexOf(args, "--shot");
            ShotMode = Memory.Off = shot >= 0 && args.Length > shot + 1;
            // it only draws a picture a minute: without the graphics card, WPF needs far less memory
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            if (!ShotMode)
            {
                mutex = new Mutex(true, "MacReloj.Instance." + Environment.UserName, out bool first);
                if (!first) return 0;   // already on the desktop
            }

            var app = new RelojApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Theme.Install(app);
            WallpaperClock clock = null;
            app.Startup += (s, e) =>
            {
                if (ShotMode)
                {
                    WallpaperClock.Shot(args[shot + 1], args.Length > shot + 2 ? args[shot + 2] : null, args.Length > shot + 3 ? args[shot + 3] : null);
                    app.Shutdown();
                    return;
                }
                clock = new WallpaperClock();
            };
            app.Exit += (s, e) => clock?.Close();
            app.DispatcherUnhandledException += (s, e) =>
            {
                try
                {
                    Directory.CreateDirectory(WallSettings.Dir);
                    File.AppendAllText(Path.Combine(WallSettings.Dir, "errores.log"), DateTime.Now + "  " + e.Exception + Environment.NewLine + Environment.NewLine);
                }
                catch { }
                e.Handled = true;
                if (ShotMode) app.Shutdown(1);
            };
            if (!ShotMode) Actualizador.Start("danieldiaz06/personalizacion", "Reloj", whenIdle: true);
            return app.Run();
        }
    }
}
