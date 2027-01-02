using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace MacWin.Dock
{
    // =====================================================================================
    // Settings of the system area (what used to be the notch)
    // =====================================================================================

    public class PanelSettings
    {
        /// <summary>Claude usage (percent + ring) in the Dock.</summary>
        public bool ShowClaude { get; set; } = true;
        /// <summary>The time and date at the right end of the Dock.</summary>
        public bool ShowClock { get; set; } = true;
        /// <summary>Wi‑Fi / Ethernet, volume and battery icons.</summary>
        public bool ShowNetwork { get; set; } = true;
        /// <summary>The button that switches Windows between light and dark.</summary>
        public bool ShowTheme { get; set; } = true;
        /// <summary>Files kept in the Bandeja tab.</summary>
        public List<string> Shelf { get; set; } = new List<string>();

        static string FileName => Path.Combine(DockSettings.Dir, "sistema.json");
        /// <summary>The old notch's settings: its tray of files comes along the first time.</summary>
        static string NotchFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Notch", "config.json");

        public static PanelSettings Load()
        {
            try
            {
                string f = File.Exists(FileName) ? FileName : File.Exists(NotchFile) ? NotchFile : null;
                if (f != null)
                {
                    var s = new JavaScriptSerializer().Deserialize<PanelSettings>(File.ReadAllText(f)) ?? new PanelSettings();
                    if (s.Shelf == null) s.Shelf = new List<string>();
                    if (f == NotchFile) s.Save();
                    return s;
                }
            }
            catch { }
            return new PanelSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(DockSettings.Dir);
                File.WriteAllText(FileName, new JavaScriptSerializer().Serialize(this));
            }
            catch { }
        }
    }

    // =====================================================================================
    // Battery
    // =====================================================================================

    public class BatteryService
    {
        public bool HasBattery { get; private set; }
        public bool Charging { get; private set; }
        public int Percent { get; private set; }
        /// <summary>Plugged or unplugged (true = plugged).</summary>
        public event Action<bool> PowerChanged;
        public event Action<int> Low;
        /// <summary>Percent or charging changed (for the icon in the Dock).</summary>
        public event Action Changed;

        int lowWarned = 101;

        public BatteryService(Dispatcher ui)
        {
            Read();
            new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (s, e) =>
            {
                bool wasCharging = Charging;
                int wasPercent = Percent;
                if (!Read()) return;
                if (Charging != wasCharging) PowerChanged?.Invoke(Charging);
                if (Charging != wasCharging || Percent != wasPercent) Changed?.Invoke();
                if (Charging) lowWarned = 101;
                else foreach (int t in new[] { 20, 10, 5 })
                        if (Percent <= t && lowWarned > t) { lowWarned = t; Low?.Invoke(Percent); break; }
            }, ui);
        }

        bool Read()
        {
            if (!Native.GetSystemPowerStatus(out var st)) return false;
            HasBattery = st.BatteryFlag != 128 && st.BatteryFlag != 255;
            Charging = st.ACLineStatus == 1;
            Percent = st.BatteryLifePercent <= 100 ? st.BatteryLifePercent : 100;
            return true;
        }
    }
}
