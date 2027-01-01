using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Media;
using Microsoft.Win32;

namespace MacWin.Dock
{
    // =====================================================================================
    // Settings and pinned apps
    // =====================================================================================

    /// <summary>An app kept in the Dock: a program (exe + arguments), a folder, or a Store app (AppId).</summary>
    public class DockPin
    {
        public string Name { get; set; }
        public string Path { get; set; }
        public string Args { get; set; }
        /// <summary>AppUserModelID: Store apps are launched with it, and it tells which windows are this app's.</summary>
        public string AppId { get; set; }
        /// <summary>Own picture for this pin (.ico or .png, kept in %APPDATA%\Dock\iconos); null = the app's own icon.</summary>
        public string Icon { get; set; }

        [ScriptIgnore] public bool IsFolder => !string.IsNullOrEmpty(Path) && Directory.Exists(Path);
        [ScriptIgnore] public string Exe => !string.IsNullOrEmpty(Path) && Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path : null;
    }

    public class DockSettings
    {
        public List<DockPin> Pins { get; set; } = new List<DockPin>();
        public bool AutoHide { get; set; }
        /// <summary>Hide only when a window is maximized or reaches the Dock.</summary>
        public bool SmartHide { get; set; }
        /// <summary>Icons jump when an app opens.</summary>
        public bool Animations { get; set; } = true;
        /// <summary>The Dock slides when it hides and comes back (false: at once).</summary>
        public bool Slide { get; set; } = true;
        /// <summary>From side to side of the screen, with the system area at the right end.</summary>
        public bool Expanded { get; set; }
        /// <summary>Icon size at rest, 32 to 96 (the Dock and the magnification follow it).</summary>
        public double IconSize { get; set; } = 48;
        public bool Magnify { get; set; } = true;
        /// <summary>How much the icon under the mouse grows: 1.1 to 2 times its size.</summary>
        public double MagnifyScale { get; set; } = 1.5;
        /// <summary>The picture inside its place in the Dock: 0.6 to 1 (1 = icons touch each other's margins).</summary>
        public double IconScale { get; set; } = 0.92;
        /// <summary>"squircle": every icon as a macOS rounded square; "original": the Windows icons as they are.</summary>
        public string IconShape { get; set; } = "squircle";
        /// <summary>Icons that aren't square: "ajustado" (no plate, they fill the square), or on a plate: "auto" (light or dark like Windows), "claro" or "oscuro".</summary>
        public string IconTile { get; set; } = DockIcons.Fitted;
        /// <summary>The settings already know the icons without a plate (from before it: they are switched to them once).</summary>
        public bool KnowsFitted { get; set; }
        /// <summary>The tile to draw now: "ajustado", "claro" or "oscuro" (internal: not saved).</summary>
        internal string TileNow => IconTile != "auto" ? IconTile : ThemeMode.Light ? "claro" : "oscuro";
        /// <summary>How much of its tile a non-square icon (Chrome, Spotify, folders) fills: 0.5 to 1.</summary>
        public double IconFill { get; set; } = 0.86;
        /// <summary>The plate lets the desktop show through (false: solid).</summary>
        public bool Translucent { get; set; } = true;
        /// <summary>A gap under the Dock with every corner round (false: it sits on the bottom edge).</summary>
        public bool Floating { get; set; } = true;
        public bool HideTaskbar { get; set; } = true;
        /// <summary>The Dock's apps are pinned to the Windows taskbar too, in the same order.</summary>
        public bool SyncTaskbar { get; set; } = true;
        /// <summary>What the Dock copied to the taskbar (see <see cref="TaskbarPins"/>): only that is taken out of it.</summary>
        public List<string> TaskbarCopied { get; set; } = new List<string>();
        /// <summary>The "Apps" icon opens the Dock's own menu (false: the Windows Start menu).</summary>
        public bool OwnMenu { get; set; } = true;
        /// <summary>The Windows key opens the Dock's menu too.</summary>
        public bool MenuWithWinKey { get; set; } = true;
        public bool Initialized { get; set; }

        public static readonly string Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dock");
        static string FileName => System.IO.Path.Combine(Dir, "config.json");

        public static DockSettings Load()
        {
            DockSettings s = null;
            try { if (File.Exists(FileName)) s = new JavaScriptSerializer().Deserialize<DockSettings>(File.ReadAllText(FileName)); } catch { }
            s = s ?? new DockSettings();
            if (!s.Initialized) { s.Pins = DockApps.DefaultPins(); s.Initialized = true; s.Save(); }
            if (DockApps.FixStorePins(s.Pins)) s.Save();
            s.MagnifyScale = Math.Max(1.1, Math.Min(2, s.MagnifyScale));
            s.IconScale = Math.Max(0.6, Math.Min(1, s.IconScale));
            s.IconFill = Math.Max(0.5, Math.Min(1, s.IconFill));
            if (s.IconShape != "original") s.IconShape = "squircle";
            if (!s.KnowsFitted) { s.IconTile = DockIcons.Fitted; s.KnowsFitted = true; if (!DockApp.ShotMode) s.Save(); }
            if (s.IconTile != "claro" && s.IconTile != "oscuro" && s.IconTile != "auto") s.IconTile = DockIcons.Fitted;
            return s;
        }

        public void Save()
        {
            try { Directory.CreateDirectory(Dir); File.WriteAllText(FileName, new JavaScriptSerializer().Serialize(this)); } catch { }
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool StartsWithWindows
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue("Dock") != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue("Dock", "\"" + Process.GetCurrentProcess().MainModule.FileName + "\"");
                    else k.DeleteValue("Dock", false);
                }
            }
        }
    }

    // =====================================================================================
    // Apps: open windows grouped by app, launching, pinning
    // =====================================================================================

    public class AppWindow
    {
        public IntPtr Handle;
        public string Title, Exe, AppId;
        public uint Pid;
    }

    /// <summary>One icon of the Dock: a pinned app and/or an app with open windows.</summary>
    public class DockItem
    {
        public string Key;
        public DockPin Pin;
        public string Name;
        public ImageSource Icon;
        public List<AppWindow> Windows = new List<AppWindow>();
        public bool Running => Windows.Count > 0;
        // for a running app that isn't pinned
        public string Exe, AppId;
    }

    public static class DockApps
    {
        static readonly uint myPid = (uint)Process.GetCurrentProcess().Id;
        static readonly Dictionary<uint, string> exeOfPid = new Dictionary<uint, string>();

        // ---------------------------------------------------------------- windows

        /// <summary>The windows the Windows taskbar would show, top to bottom.</summary>
        public static List<AppWindow> Windows()
        {
            var list = new List<AppWindow>();
            var pids = new HashSet<uint>();
            Native.EnumWindows((h, l) =>
            {
                try
                {
                    if (!IsAppWindow(h, out uint pid)) return true;
                    var w = new AppWindow { Handle = h, Title = Native.WindowText(h), AppId = Native.WindowAppId(h) };
                    // Store apps live inside ApplicationFrameHost: the real app is the CoreWindow inside
                    if (Native.ClassName(h) == "ApplicationFrameWindow")
                    {
                        var core = Native.FindWindowEx(h, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
                        if (core != IntPtr.Zero) Native.GetWindowThreadProcessId(core, out pid);
                    }
                    pids.Add(pid);
                    w.Pid = pid;
                    if (!exeOfPid.TryGetValue(pid, out w.Exe)) exeOfPid[pid] = w.Exe = Native.ProcessPath(pid);
                    list.Add(w);
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            // forget processes that have closed (their ids get reused)
            foreach (var p in exeOfPid.Keys.Where(p => !pids.Contains(p)).ToList()) exeOfPid.Remove(p);
            return list;
        }

        public static bool IsAppWindow(IntPtr h, out uint pid)
        {
            pid = 0;
            if (!Native.IsWindowVisible(h)) return false;
            Native.GetWindowThreadProcessId(h, out pid);
            if (pid == myPid) return false;
            long ex = Native.ExStyle(h);
            bool appWindow = (ex & Native.WS_EX_APPWINDOW) != 0;
            if (!appWindow)
            {
                if ((ex & Native.WS_EX_TOOLWINDOW) != 0 || (ex & Native.WS_EX_NOACTIVATE) != 0) return false;
                if (Native.GetWindow(h, Native.GW_OWNER) != IntPtr.Zero) return false;
            }
            if (Native.IsCloaked(h)) return false;
            if (Native.GetWindowTextLength(h) == 0) return false;
            string cls = Native.ClassName(h);
            // Windows' own panels: Start, Search, notifications (a top-level CoreWindow; real Store apps
            // live inside an ApplicationFrameWindow) and Task view / Alt+Tab
            if (cls == "Windows.UI.Core.CoreWindow" || cls == "XamlExplorerHostIslandWindow" || cls == "ForegroundStaging" || cls == "MultitaskingViewFrame") return false;
            return cls != "Progman" && cls != "WorkerW" && cls != "Shell_TrayWnd" && cls != "Shell_SecondaryTrayWnd";
        }

        // ---------------------------------------------------------------- building the Dock's list

        /// <summary>Pinned apps in their order, then the other open apps in the order they appeared.</summary>
        public static List<DockItem> Build(List<DockPin> pins, List<AppWindow> windows, List<string> runningOrder)
        {
            var items = pins.Select(p => new DockItem { Key = "pin:" + (p.AppId ?? p.Path), Pin = p, Name = p.Name }).ToList();
            var others = new Dictionary<string, DockItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var w in windows)
            {
                var item = items.FirstOrDefault(i => Matches(i.Pin, w));
                if (item == null)
                {
                    string key = "run:" + (w.AppId ?? w.Exe ?? w.Handle.ToString());
                    if (!others.TryGetValue(key, out item))
                        others[key] = item = new DockItem { Key = key, Exe = w.Exe, AppId = w.AppId };
                }
                item.Windows.Add(w);
            }
            // keep running apps where they were (new ones go at the end)
            foreach (var k in others.Keys) if (!runningOrder.Contains(k, StringComparer.OrdinalIgnoreCase)) runningOrder.Add(k);
            runningOrder.RemoveAll(k => !others.ContainsKey(k));
            items.AddRange(runningOrder.Select(k => others[k]));
            foreach (var i in items)
            {
                if (i.Icon == null) i.Icon = IconFor(i);
                if (i.Name == null && !names.TryGetValue(i.Key, out i.Name)) names[i.Key] = i.Name = NameFor(i);
            }
            return items;
        }

        static bool Matches(DockPin p, AppWindow w)
        {
            // Store apps (Spotify...): the pin keeps the AppId, the window may only tell its exe inside WindowsApps
            string fam = PackageFamily(w.Exe);
            if (fam != null && p.AppId != null && p.AppId.StartsWith(fam + "!", StringComparison.OrdinalIgnoreCase)) return true;
            if (p.AppId != null && w.AppId != null) return string.Equals(p.AppId, w.AppId, StringComparison.OrdinalIgnoreCase);
            return p.Exe != null && w.Exe != null && string.Equals(p.Exe, w.Exe, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// "SpotifyAB.SpotifyMusic_zpdnekdrzrea0" from "...\WindowsApps\SpotifyAB.SpotifyMusic_1.313.2972.0_x64__zpdnekdrzrea0\Spotify.exe".
        /// The folder is Name_Version_Arch_Resource_Publisher; the family is Name_Publisher.
        /// </summary>
        public static string PackageFamily(string exe)
        {
            if (exe == null) return null;
            int i = exe.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;
            string rest = exe.Substring(i + "\\WindowsApps\\".Length);
            int slash = rest.IndexOf('\\');
            string folder = slash < 0 ? rest : rest.Substring(0, slash);
            var parts = folder.Split('_');
            if (parts.Length < 5) return null;
            return parts[0] + "_" + parts[parts.Length - 1];
        }

        /// <summary>The AppUserModelID of the Store app an exe in WindowsApps belongs to, from Windows' list of apps.</summary>
        public static string StoreAppIdOf(string exe, string name = null)
        {
            string fam = PackageFamily(exe);
            if (fam == null) return null;
            var apps = AppCatalog.All().Where(a => a.ShellPath.StartsWith(fam + "!", StringComparison.OrdinalIgnoreCase)).ToList();
            if (apps.Count == 0) apps = AppCatalog.All(true).Where(a => a.ShellPath.StartsWith(fam + "!", StringComparison.OrdinalIgnoreCase)).ToList();
            if (apps.Count == 0) return null;
            var byName = name == null ? null : apps.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
            return (byName ?? apps[0]).ShellPath;
        }

        /// <summary>
        /// Store apps can't be opened from their exe (WindowsApps is locked, and its folder changes with each update):
        /// pins that point there are switched to the app's AppId. Returns whether anything changed.
        /// </summary>
        public static bool FixStorePins(List<DockPin> pins)
        {
            bool changed = false;
            foreach (var p in pins)
            {
                if (PackageFamily(p.Path) == null) continue;
                string id = p.AppId != null && p.AppId.Contains("!") ? p.AppId : StoreAppIdOf(p.Path, p.Name);
                if (id == null) continue;
                p.AppId = id; p.Path = null; p.Args = null;
                changed = true;
            }
            return changed;
        }

        static bool IsStoreApp(string exe) =>
            exe == null || exe.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) >= 0 || exe.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);

        static readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, ImageSource> icons =new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public static ImageSource IconFor(DockItem i)
        {
            string src = i.Pin != null
                ? (i.Pin.Path != null ? i.Pin.Path : @"shell:AppsFolder\" + i.Pin.AppId)
                : (i.AppId != null && IsStoreApp(i.Exe) ? @"shell:AppsFolder\" + i.AppId : i.Exe);
            if (i.Pin?.Icon != null)
            {
                var own = Picture(i.Pin.Icon);
                if (own != null) return own;
            }
            if (src == null) return null;
            if (icons.TryGetValue(src, out var img)) return img;
            // SKlauncher and the game (javaw.exe has no icon): Minecraft's grass block
            img = Minecraft.IsLauncherOrGame(src) ? Minecraft.Icon() : null;
            if (img == null) img = ShellImages.Get(src, 256);
            if (img == null && i.Pin == null && i.Windows.Count > 0) img = ShellImages.Get(i.Exe ?? "", 256);
            return icons[src] = img;
        }

        /// <summary>A pin's own picture: the biggest frame of the .ico (or the .png).</summary>
        internal static ImageSource Picture(string path)
        {
            if (icons.TryGetValue("file:" + path, out var img)) return img;
            img = Load(path);
            // "x-claro.ico" with "x-oscuro.ico" beside it: the dark tiles use the second one
            if (img != null && System.IO.Path.GetFileNameWithoutExtension(path).EndsWith("-claro", StringComparison.OrdinalIgnoreCase))
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(path);
                var dark = Load(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), name.Substring(0, name.Length - 6) + "-oscuro" + System.IO.Path.GetExtension(path)));
                if (dark != null) DockIcons.DarkVersion[img] = dark;
            }
            return icons["file:" + path] = img;
        }

        static ImageSource Load(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                var dec = System.Windows.Media.Imaging.BitmapDecoder.Create(new Uri(path), System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                var frame = dec.Frames.OrderByDescending(f => f.PixelWidth).First();
                frame.Freeze();
                return frame;
            }
            catch { return null; }
        }

        static string NameFor(DockItem i)
        {
            if (Minecraft.IsLauncherOrGame(i.Exe)) return Minecraft.NameOf(i.Exe);
            if (i.AppId != null && IsStoreApp(i.Exe))
            {
                var a = AppCatalog.All().FirstOrDefault(x => string.Equals(x.ShellPath, i.AppId, StringComparison.OrdinalIgnoreCase));
                if (a != null) return a.Name;
            }
            try
            {
                if (i.Exe != null)
                {
                    string d = FileVersionInfo.GetVersionInfo(i.Exe).FileDescription;
                    if (!string.IsNullOrWhiteSpace(d)) return d.Trim();
                    return System.IO.Path.GetFileNameWithoutExtension(i.Exe);
                }
            }
            catch { }
            return i.Windows.FirstOrDefault()?.Title ?? "App";
        }

        // ---------------------------------------------------------------- pins

        /// <summary>First run: what was pinned to the Windows taskbar.</summary>
        public static List<DockPin> DefaultPins()
        {
            var pins = new List<DockPin>();
            try
            {
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
                if (Directory.Exists(dir))
                    foreach (var lnk in Directory.GetFiles(dir, "*.lnk"))
                    {
                        var p = FromFile(lnk);
                        if (p != null && !pins.Any(x => Same(x, p))) pins.Add(p);
                    }
            }
            catch { }
            return pins;
        }

        public static bool Same(DockPin a, DockPin b) =>
            (a.AppId != null && string.Equals(a.AppId, b.AppId, StringComparison.OrdinalIgnoreCase)) ||
            (a.Path != null && string.Equals(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));

        /// <summary>A pin from a dropped or listed file: shortcut, program or folder.</summary>
        public static DockPin FromFile(string path)
        {
            try
            {
                if (Directory.Exists(path)) return new DockPin { Name = new DirectoryInfo(path).Name, Path = path };
                if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    var pin = new DockPin { Name = NameOfExe(path), Path = path };
                    FixStorePins(new List<DockPin> { pin });
                    return pin;
                }
                if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return null;

                string name = System.IO.Path.GetFileNameWithoutExtension(path), target = null, args = null;
                dynamic ws = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                try { dynamic sc = ws.CreateShortcut(path); target = sc.TargetPath; args = sc.Arguments; Marshal.FinalReleaseComObject(sc); }
                finally { Marshal.FinalReleaseComObject(ws); }
                string appId = ShortcutAppId(path);
                // shortcuts made by the Windows taskbar add this to Chrome & co.: not needed to open the app
                if (args != null && args.Contains("--source-shortcut-location=taskbar")) args = args.Replace("--source-shortcut-location=taskbar", "").Trim();
                if (string.IsNullOrEmpty(target) || !File.Exists(target)) return new DockPin { Name = name, Path = path, AppId = appId };   // keep the shortcut itself
                var res = new DockPin { Name = name, Path = target, Args = string.IsNullOrEmpty(args) ? null : args, AppId = appId };
                FixStorePins(new List<DockPin> { res });
                return res;
            }
            catch { return null; }
        }

        /// <summary>The AppUserModelID written in a shortcut (Electron apps, Chrome...), if any.</summary>
        static string ShortcutAppId(string lnk)
        {
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                dynamic folder = shell.NameSpace(System.IO.Path.GetDirectoryName(lnk));
                dynamic item = folder.ParseName(System.IO.Path.GetFileName(lnk));
                string id = item.ExtendedProperty("System.AppUserModel.ID") as string;
                return string.IsNullOrWhiteSpace(id) ? null : id;
            }
            catch { return null; }
        }

        static string NameOfExe(string exe)
        {
            try { var d = FileVersionInfo.GetVersionInfo(exe).FileDescription; if (!string.IsNullOrWhiteSpace(d)) return d.Trim(); } catch { }
            return System.IO.Path.GetFileNameWithoutExtension(exe);
        }

        /// <summary>A pin for an app that is open but not in the Dock.</summary>
        public static DockPin PinFor(DockItem i)
        {
            if (i.AppId != null && IsStoreApp(i.Exe)) return new DockPin { Name = i.Name, AppId = i.AppId };
            string store = StoreAppIdOf(i.Exe, i.Name);
            if (store != null) return new DockPin { Name = i.Name, AppId = store };
            return new DockPin { Name = i.Name, Path = i.Exe, AppId = i.AppId };
        }

        // ---------------------------------------------------------------- actions

        public static void Launch(DockPin p)
        {
            // an exe inside WindowsApps: open it as the Store app it is
            if (PackageFamily(p.Path) != null) FixStorePins(new List<DockPin> { p });

            bool exists = p.Path != null && (File.Exists(p.Path) || Directory.Exists(p.Path) || p.Path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase));
            if (exists && TryStart(p.Path, p.Args, p.Exe != null ? System.IO.Path.GetDirectoryName(p.Path) : null)) return;
            if (p.AppId != null && TryStart("explorer.exe", "\"shell:AppsFolder\\" + p.AppId + "\"", null)) return;
            // the program moved (updated, reinstalled): look for it by name in Windows' list of apps
            var app = AppCatalog.All(true).FirstOrDefault(a => string.Equals(a.Name, p.Name, StringComparison.OrdinalIgnoreCase));
            if (app != null && TryStart("explorer.exe", "\"" + app.ParsingName + "\"", null)) return;
            if (p.Path != null && !exists) TryStart(p.Path, p.Args, null);   // last try, and log why it fails
        }

        static bool TryStart(string file, string args, string dir)
        {
            try
            {
                var psi = new ProcessStartInfo(file, args ?? "") { UseShellExecute = true };
                if (dir != null) psi.WorkingDirectory = dir;
                Process.Start(psi);
                return true;
            }
            catch (Exception e)
            {
                LogError("No se pudo abrir " + file + " " + args + ": " + e.Message);
                return false;
            }
        }

        internal static void LogError(string text)
        {
            try { Directory.CreateDirectory(DockSettings.Dir); File.AppendAllText(System.IO.Path.Combine(DockSettings.Dir, "errores.log"), DateTime.Now + "  " + text + Environment.NewLine); } catch { }
        }

        /// <summary>A new window of an open app that isn't pinned (start its program again).</summary>
        public static void LaunchNew(DockItem i)
        {
            if (i.Pin != null) { Launch(i.Pin); return; }
            Launch(PinFor(i));
        }

        /// <summary>
        /// "Finalizar tarea", like the Windows taskbar: ends the app's processes at once, without asking it to close.
        /// Explorer is never ended (it is the desktop and the taskbar): its windows are only closed.
        /// </summary>
        public static void EndTask(DockItem i)
        {
            foreach (var pid in i.Windows.Select(w => w.Pid).Where(p => p != 0 && p != myPid).Distinct())
            {
                try
                {
                    using (var p = Process.GetProcessById((int)pid))
                    {
                        string name = p.ProcessName;
                        if (string.Equals(name, "explorer", StringComparison.OrdinalIgnoreCase))
                        {
                            foreach (var w in i.Windows.Where(w => w.Pid == pid)) Close(w);
                            continue;
                        }
                        p.Kill();
                    }
                }
                catch { }
            }
        }

        public static void Close(AppWindow w) => Native.PostMessage(w.Handle, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    // =====================================================================================
    // Full screen apps (games, videos): the Dock gets out of the way
    // =====================================================================================

    public static class FullScreen
    {
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        public static bool Active
        {
            get
            {
                try { return SHQueryUserNotificationState(out int s) == 0 && (s == 2 || s == 3 || s == 4); }
                catch { return false; }
            }
        }
    }
}
