using System;
using System.IO;
using System.Threading;
using System.Windows;

namespace MacWin.Dock
{
    public class DockApp : Application
    {
        static Mutex mutex;
        /// <summary>Running only to take a picture (--shot): don't touch the taskbar or the screen space.</summary>
        public static bool ShotMode;
        public static string ShotTile;
        /// <summary>--opaque / --edge / --expanded: try the solid plate, the Dock on the edge or from side to side in the picture without saving it.</summary>
        public static bool ShotOpaque, ShotEdge, ShotExpanded;

        [STAThread]
        public static int Main(string[] args)
        {
            // --shot file.png: renders the Dock to a picture and exits (for checking the design)
            int shot = Array.IndexOf(args, "--shot");
            // --settings-shot file.png: the same with the settings window
            int sshot = Array.IndexOf(args, "--settings-shot");
            if (shot < 0 && sshot >= 0) shot = sshot;
            // --panel-shot file.png tab: the system panel open on a tab (music, controls, calendar, apps, claude, timer, shelf, battery)
            int pshot = Array.IndexOf(args, "--panel-shot");
            if (shot < 0 && pshot >= 0) shot = pshot;
            // --menu-shot file.png [search]: the apps menu
            int mshot = Array.IndexOf(args, "--menu-shot");
            if (shot < 0 && mshot >= 0) shot = mshot;
            ShotMode = Memory.Off = shot >= 0;
            // --tile auto|claro|oscuro|color: try an appearance in the picture without saving it
            int tile = Array.IndexOf(args, "--tile");
            if (ShotMode && tile >= 0 && args.Length > tile + 1) ShotTile = args[tile + 1];
            ShotOpaque = Array.IndexOf(args, "--opaque") >= 0;
            ShotEdge = Array.IndexOf(args, "--edge") >= 0;
            ShotExpanded = Array.IndexOf(args, "--expanded") >= 0;
            if (!ShotMode)
            {
                mutex = new Mutex(true, "MacDock.Instance." + Environment.UserName, out bool first);
                if (!first) return 0;   // already running
            }

            // light or dark like Windows; --light / --dark: one of them, in the picture
            ThemeMode.Follow(!ShotMode ? (bool?)null : Array.IndexOf(args, "--light") >= 0 ? true : Array.IndexOf(args, "--dark") >= 0 ? false : (bool?)null);
            // small windows that are still most of the time: drawn without the graphics card, whose driver
            // alone takes more memory inside the process than the whole Dock
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            var app = new DockApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Theme.Install(app);
            DockWindow dock = null;
            app.Startup += (s, e) =>
            {
                dock = new DockWindow();
                dock.Show();
                if (ShotMode && args.Length > shot + 1)
                {
                    if (mshot >= 0) dock.ShotMenu(args[shot + 1], args.Length > shot + 2 && !args[shot + 2].StartsWith("--") ? args[shot + 2] : null);
                    else if (pshot >= 0) dock.ShotPanel(args[shot + 1], args.Length > shot + 2 ? args[shot + 2] : "music");
                    else if (sshot >= 0) dock.ShotSettings(args[shot + 1]); else dock.Shot(args[shot + 1]);
                }
            };
            // whatever happens, give the Windows taskbar back when the Dock closes
            app.Exit += (s, e) => { if (!ShotMode) dock?.Restore(); };
            app.DispatcherUnhandledException += (s, e) =>
            {
                try
                {
                    Directory.CreateDirectory(DockSettings.Dir);
                    File.AppendAllText(Path.Combine(DockSettings.Dir, "errores.log"), DateTime.Now + "  " + e.Exception + Environment.NewLine + Environment.NewLine);
                }
                catch { }
                e.Handled = true;
                if (ShotMode) app.Shutdown(1);   // a picture run must never stay open
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { try { if (!ShotMode) WinTaskbar.Show(); } catch { } };
            if (!ShotMode) Actualizador.Start("danieldiaz06/personalizacion", "Dock", whenIdle: true);
            return app.Run();
        }
    }
}
