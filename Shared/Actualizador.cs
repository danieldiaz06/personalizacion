using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace MacWin
{
    /// <summary>
    /// Automatic updates from GitHub Releases. Downloads the new installer in the background, checks its
    /// SHA-256 and runs it without windows (/quiet /actualizar keeps the options you chose). Residents
    /// (Dock, Reloj) update while nobody uses the PC; the others when they are closed.
    /// Only for the installed copy, built by GitHub Actions: a local build (Compilacion.Numero = 0) never updates.
    /// </summary>
    public static class Actualizador
    {
        static readonly TimeSpan Every = TimeSpan.FromHours(6);
        static string repo, name;
        static bool ready;
        static Thread worker;

        static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MisApps", name, "actualizacion");
        static string Installer => Path.Combine(Folder, name + "Setup.exe");

        static bool Installed()
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", name, name + ".exe");
            return string.Equals(exe, Process.GetCurrentProcess().MainModule.FileName, StringComparison.OrdinalIgnoreCase);
        }

        /// <param name="whenIdle">true: installs while the PC is idle and reopens the app; false: call <see cref="OnExit"/>.</param>
        public static void Start(string repository, string app, bool whenIdle)
        {
            repo = repository; name = app;
            if (Compilacion.Numero <= 0 || !Installed()) return;
            worker = new Thread(() =>
            {
                Thread.Sleep(20000);
                while (true)
                {
                    try { if (!ready) ready = Download(); }
                    catch (Exception e) { Debug.WriteLine("Actualización: " + e.Message); }
                    var until = DateTime.UtcNow + Every;
                    while (DateTime.UtcNow < until)
                    {
                        Thread.Sleep(30000);
                        if (ready && whenIdle && Idle()) { ready = false; Run(""); }
                    }
                }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
            worker.Start();
        }

        /// <summary>For the apps that update when closed: replaces them without opening them again.</summary>
        public static void OnExit()
        {
            if (!ready) return;
            ready = false;
            try { Run(" /sinabrir"); } catch { }
        }

        static void Run(string more) =>
            Process.Start(new ProcessStartInfo(Installer, "/quiet /actualizar" + more) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() })?.Dispose();

        static bool Download()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            string from = "https://github.com/" + repo + "/releases/latest/download/";
            using (var web = new WebClient())
            {
                var info = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(web.DownloadString(from + "actualizacion.json"));
                if (Convert.ToInt32(info["compilacion"]) <= Compilacion.Numero) return false;
                var file = (Dictionary<string, object>)((Dictionary<string, object>)info["archivos"])[name.ToLowerInvariant() + "-windows"];
                string remote = (string)file["nombre"], sum = (string)file["sha256"];
                if (!Regex.IsMatch(remote, @"^[A-Za-z0-9._-]+$")) return false;
                Directory.CreateDirectory(Folder);
                web.DownloadFile(from + remote, Installer);
                if (string.Equals(Sha256(Installer), sum, StringComparison.OrdinalIgnoreCase)) return true;
                File.Delete(Installer);
                return false;
            }
        }

        static string Sha256(string file)
        {
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(file))
                return string.Concat(sha.ComputeHash(f).Select(b => b.ToString("x2")));
        }

        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO p);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out RECT r);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr w, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder s, int max);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr w, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO info);

        /// <summary>Five minutes without keyboard or mouse, and no game, film or presentation on the whole screen.</summary>
        static bool Idle()
        {
            var i = new LASTINPUTINFO { cbSize = 8 };
            if (!GetLastInputInfo(ref i) || unchecked((uint)Environment.TickCount - i.dwTime) < 5 * 60 * 1000) return false;
            // Windows also answers undocumented values (0 on some PCs), so only the "screen busy" ones count.
            const int Busy = 2, Direct3DFullScreen = 3, Presentation = 4;
            if (SHQueryUserNotificationState(out int s) == 0 && (s == Busy || s == Direct3DFullScreen || s == Presentation)) return false;
            return !FullScreen();
        }

        /// <summary>The window in front has no title bar and covers its monitor. A controller does not count as input, so games need this.</summary>
        static bool FullScreen()
        {
            IntPtr w = GetForegroundWindow();
            if (w == IntPtr.Zero || w == GetShellWindow() || !GetWindowRect(w, out RECT r)) return false;
            var type = new StringBuilder(64);
            GetClassName(w, type, type.Capacity);
            if (type.ToString() == "WorkerW" || type.ToString() == "Progman") return false;
            const int GWL_STYLE = -16, WS_CAPTION = 0xC00000, Nearest = 2;
            if ((GetWindowLong(w, GWL_STYLE) & WS_CAPTION) == WS_CAPTION) return false;
            var m = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            return GetMonitorInfo(MonitorFromWindow(w, Nearest), ref m)
                && r.Left <= m.rcMonitor.Left && r.Top <= m.rcMonitor.Top && r.Right >= m.rcMonitor.Right && r.Bottom >= m.rcMonitor.Bottom;
        }
    }
}
