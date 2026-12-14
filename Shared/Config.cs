using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace MacWin
{
    public class Settings
    {
        public bool ShowHidden { get; set; } = false;
        public string FinderView { get; set; } = "columns";
        // ---- Finder: view options ----
        public bool HideExtensions { get; set; } = false;
        public bool ShowPreview { get; set; } = false;
        public bool ShowPathBar { get; set; } = true;
        public int IconSize { get; set; } = 68;
        public string GroupBy { get; set; } = "none";
        public string SortBy { get; set; } = "name";
        public bool SortDesc { get; set; } = false;
        public string ListColumns { get; set; } = "date,size,kind";
        /// <summary>Folders pinned to the sidebar by the user.</summary>
        public List<string> Favorites { get; set; } = new List<string>();
        /// <summary>View chosen for a given folder (location key -> view), like Explorer remembers it.</summary>
        public Dictionary<string, string> FolderViews { get; set; } = new Dictionary<string, string>();
        // ---- Finder: last window size ----
        public double WinWidth { get; set; } = 0;
        public double WinHeight { get; set; } = 0;
        public bool WinMaximized { get; set; } = false;
    }
    public static class Config
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Finder");
        static string SettingsFile => Path.Combine(Dir, "config.json");
        static string TagsFile => Path.Combine(Dir, "tags.json");

        public const string FinderAppId = "MacFinder.App";

        static Settings current;
        public static Settings Current
        {
            get
            {
                if (current == null) current = Load();
                return current;
            }
        }

        public static Settings Load()
        {
            Settings s = null;
            try
            {
                if (File.Exists(SettingsFile))
                    s = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(SettingsFile));
            }
            catch { }
            if (s == null) s = new Settings();
            current = s;
            return s;
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                string tmp = SettingsFile + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(Current));
                if (File.Exists(SettingsFile)) File.Delete(SettingsFile);
                File.Move(tmp, SettingsFile);
            }
            catch { }
        }

        // ---------- Tags (Finder labels) ----------
        static Dictionary<string, List<string>> tags;
        public static Dictionary<string, List<string>> Tags
        {
            get
            {
                if (tags == null)
                {
                    try
                    {
                        if (File.Exists(TagsFile))
                            tags = new JavaScriptSerializer().Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(TagsFile));
                    }
                    catch { }
                    if (tags == null) tags = new Dictionary<string, List<string>>();
                    tags = new Dictionary<string, List<string>>(tags, StringComparer.OrdinalIgnoreCase);
                }
                return tags;
            }
        }

        public static void ReloadTags() { tags = null; }

        public static void SaveTags()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(TagsFile, new JavaScriptSerializer().Serialize(Tags));
            }
            catch { }
        }

        public static List<string> TagsOf(string path)
        {
            return Tags.TryGetValue(path, out var l) ? l : null;
        }

        public static void ToggleTag(string path, string color)
        {
            if (!Tags.TryGetValue(path, out var l)) { l = new List<string>(); Tags[path] = l; }
            if (l.Contains(color)) l.Remove(color); else l.Add(color);
            if (l.Count == 0) Tags.Remove(path);
        }
    }

    /// <summary>Folder colors chosen by the user (path -> hex), kept in %APPDATA%\Finder\folder-colors.json.</summary>
    public static class FolderColorStore
    {
        static string FileName => Path.Combine(Config.Dir, "folder-colors.json");
        static Dictionary<string, string> map;

        static Dictionary<string, string> Map
        {
            get
            {
                if (map == null)
                {
                    try
                    {
                        if (File.Exists(FileName))
                            map = new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(File.ReadAllText(FileName));
                    }
                    catch { }
                    map = new Dictionary<string, string>(map ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
                }
                return map;
            }
        }

        public static string Get(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            return Map.TryGetValue(path.TrimEnd('\\'), out var hex) ? hex : null;
        }

        public static void Set(string path, string hex)
        {
            path = path.TrimEnd('\\');
            if (string.IsNullOrEmpty(hex)) Map.Remove(path); else Map[path] = hex;
            try
            {
                Directory.CreateDirectory(Config.Dir);
                File.WriteAllText(FileName, new JavaScriptSerializer().Serialize(Map));
            }
            catch { }
        }
    }

    public static class FolderPalette
    {
        public static readonly string[] Names = { "Azul", "Rojo", "Naranja", "Amarillo", "Verde", "Menta", "Morado", "Rosa", "Marrón", "Gris", "Grafito" };
        public static readonly string[] Hex = { "#3D9BE9", "#FF453A", "#FF9F0A", "#FFCC00", "#30C04F", "#3CC8C0", "#AF52DE", "#FF4F79", "#A2845E", "#98989D", "#5A5A5E" };
    }

    public static class TagColors
    {
        public static readonly string[] Names = { "Rojo", "Naranja", "Amarillo", "Verde", "Azul", "Morado", "Gris" };
        public static readonly string[] Hex = { "#FF453A", "#FF9F0A", "#FFD60A", "#32D74B", "#0A84FF", "#BF5AF2", "#98989D" };
        public static string HexOf(string name)
        {
            int i = Array.IndexOf(Names, name);
            return i >= 0 ? Hex[i] : "#98989D";
        }
    }
}
