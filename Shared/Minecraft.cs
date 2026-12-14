using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacWin
{
    /// <summary>
    /// Minecraft's grass block icon, taken from the game's own files (.minecraft\assets: the asset index says
    /// which hashed object is icons/icon_256x256.png). Used for its launchers, whose own icons aren't Minecraft's.
    /// </summary>
    public static class Minecraft
    {
        static bool looked;
        static string file;
        static ImageSource icon;

        static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        /// <summary>The PNG of the biggest icon there is, or null when the game has never been downloaded.</summary>
        public static string IconFile()
        {
            if (looked) return file;
            looked = true;
            try
            {
                string assets = Path.Combine(AppData, ".minecraft", "assets");
                var rx = new Regex("\"icons/icon_(256x256|128x128)\\.png\"\\s*:\\s*\\{\\s*\"hash\"\\s*:\\s*\"([0-9a-f]{40})\"");
                int bestSize = 0;
                foreach (var idx in Directory.GetFiles(Path.Combine(assets, "indexes"), "*.json"))
                    foreach (Match m in rx.Matches(File.ReadAllText(idx)))
                    {
                        int size = m.Groups[1].Value == "256x256" ? 256 : 128;
                        string h = m.Groups[2].Value, f = Path.Combine(assets, "objects", h.Substring(0, 2), h);
                        if (size > bestSize && File.Exists(f)) { file = f; bestSize = size; }
                    }
            }
            catch { }
            return file;
        }

        /// <summary>The icon itself (frozen), or null.</summary>
        public static ImageSource Icon()
        {
            if (icon != null) return icon;
            string f = IconFile();
            if (f == null) return null;
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(f);
                bmp.EndInit();
                bmp.Freeze();
                icon = bmp;
            }
            catch { }
            return icon;
        }

        /// <summary>
        /// A Minecraft launcher or the game: SKlauncher (its own exe, or the Java of older versions in
        /// AppData\Roaming\sklauncher) or the Java the game runs on (.minecraft\runtime).
        /// </summary>
        public static bool IsLauncherOrGame(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return false;
            string f = Path.GetFileName(exe);
            if (f.Equals("sklauncher.exe", StringComparison.OrdinalIgnoreCase)) return true;
            bool java = f.Equals("javaw.exe", StringComparison.OrdinalIgnoreCase) || f.Equals("java.exe", StringComparison.OrdinalIgnoreCase);
            return java && (exe.IndexOf("\\sklauncher\\", StringComparison.OrdinalIgnoreCase) >= 0 || exe.IndexOf("\\.minecraft\\", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>"SKlauncher" or "Minecraft", for a path IsLauncherOrGame accepts.</summary>
        public static string NameOf(string exe) =>
            exe.IndexOf("\\.minecraft\\", StringComparison.OrdinalIgnoreCase) >= 0 ? "Minecraft" : "SKlauncher";
    }
}
