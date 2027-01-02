using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Media;
using Microsoft.Win32;

namespace MacWin
{
    /// <summary>
    /// Light or dark, like Windows. The apps are drawn with their dark colours; here is the light one of each.
    /// An app that calls <see cref="Follow"/> before anything else gets brushes that change by themselves with
    /// Windows' mode (Theme.Br). The others stay dark, with frozen brushes.
    /// </summary>
    public static class ThemeMode
    {
        /// <summary>Dark colour -> its light one. White see-through layers become black ones without being here.</summary>
        static readonly Dictionary<string, string> lightOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // text
            ["#FFFFFF"] = "#1D1D1F", ["#EDEDED"] = "#1D1D1F", ["#C8C8CC"] = "#48484D", ["#9A9AA0"] = "#636368", ["#8E8E93"] = "#636368",
            ["#6E6E73"] = "#7C7C82", ["#5A5A5E"] = "#7C7C82", ["#68686C"] = "#A1A1A6",
            // plates and windows
            ["#FF1C1C1E"] = "#FFF5F5F7", ["#FF262628"] = "#FFF9F9FB", ["#F71E1E20"] = "#FBF5F5F7", ["#F5262628"] = "#FAF9F9FB",
            ["#F2262628"] = "#FAF9F9FB", ["#F0303033"] = "#FAF9F9FB", ["#F2000000"] = "#FAFFFFFF",
            ["#1E1E1E"] = "#F5F5F7", ["#282828"] = "#EBEBED",
            // the groups of the settings (white cards) and the dots under the open apps
            ["#0FFFFFFF"] = "#FFFFFFFF", ["#E6FFFFFF"] = "#B3000000",
            // borders, lines and controls
            ["#3A3A3A"] = "#D2D2D7", ["#3A3A3C"] = "#DCDCE1", ["#4A4A4D"] = "#DADADF", ["#4D4D50"] = "#CFCFD4", ["#55555A"] = "#CFCFD4",
            ["#4A4A4E"] = "#CDCDD3", ["#58585C"] = "#B0B0B6", ["#333336"] = "#D8D8DD", ["#48484A"] = "#CDCDD3",
            ["#2C2C2E"] = "#E9E9ED", ["#464649"] = "#D5D5DA", ["#636366"] = "#FFFFFF",
            // signals: darker, to be read on white
            ["#E8835F"] = "#C15F3C", ["#FF9F0A"] = "#B86E00", ["#FF453A"] = "#D70015", ["#32D74B"] = "#248A3D",
        };

        static readonly Dictionary<string, SolidColorBrush> brushes = new Dictionary<string, SolidColorBrush>(StringComparer.OrdinalIgnoreCase);
        static readonly List<Action> gradients = new List<Action>();
        static bool follows, forced;

        public static bool Light { get; private set; }

        /// <summary>The mode changed (the brushes already have their new colours).</summary>
        public static event Action Changed;

        /// <summary>To call before touching <see cref="Theme"/>. force: a fixed mode, for the test pictures.</summary>
        public static void Follow(bool? force = null)
        {
            follows = true;
            forced = force != null;
            Light = force ?? WindowsIsLight();
        }

        /// <summary>Looks at Windows' mode again.</summary>
        public static void Refresh()
        {
            if (!follows || forced) return;
            bool now = WindowsIsLight();
            if (now == Light) return;
            Light = now;
            foreach (var b in brushes) b.Value.Color = Parse(Pick(b.Key));
            foreach (var g in gradients) g();
            Changed?.Invoke();
        }

        /// <summary>Puts all of Windows (taskbar and apps) in the other mode, like its Settings do.</summary>
        public static void ToggleWindows()
        {
            int light = WindowsIsLight() ? 0 : 1;
            using (var k = Registry.CurrentUser.CreateSubKey(PersonalizeKey))
            {
                k.SetValue("SystemUsesLightTheme", light, RegistryValueKind.DWord);
                k.SetValue("AppsUseLightTheme", light, RegistryValueKind.DWord);
            }
            Refresh();
            // the open apps are told; in the background, because a hung one makes this wait
            Task.Run(() => SendMessageTimeout((IntPtr)0xFFFF /*HWND_BROADCAST*/, 0x1A /*WM_SETTINGCHANGE*/, IntPtr.Zero, "ImmersiveColorSet", 2 /*SMTO_ABORTIFHUNG*/, 200, out _));
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint ms, out IntPtr result);

        const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        /// <summary>The mode of the taskbar and the Start menu, which is what the Dock replaces.</summary>
        static bool WindowsIsLight()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(PersonalizeKey))
                    return k?.GetValue("SystemUsesLightTheme") is int v && v != 0;
            }
            catch { return false; }
        }

        static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

        /// <summary>The colour to use now for one of the dark design.</summary>
        static string Pick(string dark)
        {
            if (!Light) return dark;
            if (lightOf.TryGetValue(dark, out var l)) return l;
            // black weighs more on white than white on black: a fainter layer looks the same
            if (dark.Length == 9 && dark.EndsWith("FFFFFF", StringComparison.OrdinalIgnoreCase))
                return "#" + ((int)Math.Round(Convert.ToInt32(dark.Substring(1, 2), 16) * 0.6)).ToString("X2") + "000000";
            return dark;
        }

        /// <summary>One brush per colour, shared by everything that uses it.</summary>
        public static SolidColorBrush Brush(string dark)
        {
            if (!follows) return Frozen(dark);
            if (!brushes.TryGetValue(dark, out var b)) brushes[dark] = b = new SolidColorBrush(Parse(Pick(dark)));
            return b;
        }

        static SolidColorBrush Frozen(string hex) { var b = new SolidColorBrush(Parse(hex)); b.Freeze(); return b; }

        /// <summary>A plate from top to bottom, with its colours in each mode.</summary>
        public static Brush Gradient(string darkTop, string darkBottom, string lightTop, string lightBottom)
        {
            var b = new LinearGradientBrush(Parse(darkTop), Parse(darkBottom), 90);
            if (!follows) { b.Freeze(); return b; }
            void Paint()
            {
                b.GradientStops[0].Color = Parse(Light ? lightTop : darkTop);
                b.GradientStops[1].Color = Parse(Light ? lightBottom : darkBottom);
            }
            Paint();
            gradients.Add(Paint);
            return b;
        }

        /// <summary>A bright colour (the one of an album cover) made darker in the light mode, so it is seen on a light plate.</summary>
        public static Color Readable(Color c)
        {
            double bright = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
            if (!Light || bright <= 130) return c;
            double k = 130 / bright;
            return Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));
        }

        /// <summary>The control styles with the colours of the current mode.</summary>
        public static string Xaml(string xaml) =>
            Light ? Regex.Replace(xaml, "#(?:[0-9A-Fa-f]{8}|[0-9A-Fa-f]{6})(?=')", m => Pick(m.Value)) : xaml;
    }
}
