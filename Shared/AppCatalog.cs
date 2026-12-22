using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace MacWin
{
    public class AppEntry
    {
        public string Name;
        /// <summary>Path returned by shell:AppsFolder (AUMID or file path).</summary>
        public string ShellPath;
        public string ParsingName => @"shell:AppsFolder\" + ShellPath;
        public override string ToString() => Name;
    }

    /// <summary>Every installed app, as Windows' own "All apps" list sees them (Win32 and Store apps).</summary>
    public static class AppCatalog
    {
        static List<AppEntry> cache;
        static DateTime cacheTime;

        public static List<AppEntry> All(bool refresh = false)
        {
            if (!refresh && cache != null && (DateTime.Now - cacheTime).TotalMinutes < 5) return cache;
            var list = new List<AppEntry>();
            try
            {
                Type t = Type.GetTypeFromProgID("Shell.Application");
                dynamic shell = Activator.CreateInstance(t);
                dynamic folder = shell.NameSpace("shell:AppsFolder");
                foreach (dynamic item in folder.Items())
                {
                    string name = item.Name;
                    string path = item.Path;
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path)) continue;
                    if (IsNoise(name, path)) continue;
                    list.Add(new AppEntry { Name = name, ShellPath = path });
                }
            }
            catch { }
            list = list.GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                       .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            cache = list;
            cacheTime = DateTime.Now;
            return list;
        }

        /// <summary>Uninstallers, web links and manuals: in Windows' list, but not apps.</summary>
        public static bool IsNoise(string name, string path)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path)) return true;
            string lower = name.ToLowerInvariant();
            if (lower.Contains("uninstall") || lower.Contains("desinstalar")) return true;
            if (path.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return true;
            return new[] { ".url", ".chm", ".txt", ".pdf" }.Any(x => path.EndsWith(x, StringComparison.OrdinalIgnoreCase));
        }

        public static void Launch(AppEntry app)
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + app.ParsingName + "\"") { UseShellExecute = true });
            }
            catch { }
        }

        /// <summary>"{GUID}\app.exe" paths use known-folder GUIDs.</summary>
        static string ResolveKnownFolderPath(string p)
        {
            if (File.Exists(p)) return p;
            if (p.StartsWith("{") && p.Contains("}"))
            {
                int end = p.IndexOf('}');
                if (Guid.TryParse(p.Substring(1, end - 1), out Guid g))
                {
                    string root = Native.KnownFolder(g);
                    if (root != null) return Path.Combine(root, p.Substring(end + 1).TrimStart('\\'));
                }
            }
            return null;
        }

        static string GuessExeFromShortcut(string name)
        {
            try
            {
                var dirs = new[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
                    Environment.GetFolderPath(Environment.SpecialFolder.StartMenu)
                };
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                dynamic ws = Activator.CreateInstance(t);
                foreach (var d in dirs)
                {
                    if (!Directory.Exists(d)) continue;
                    foreach (var lnk in Directory.EnumerateFiles(d, name + ".lnk", SearchOption.AllDirectories))
                    {
                        dynamic sc = ws.CreateShortcut(lnk);
                        string target = sc.TargetPath;
                        if (!string.IsNullOrEmpty(target) && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return target;
                    }
                }
            }
            catch { }
            return null;
        }
    }
}
