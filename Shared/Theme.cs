using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace MacWin
{
    public static class Theme
    {
        public static Color Col(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        /// <summary>A colour of the dark design. In an app that follows Windows, its light version when Windows is light.</summary>
        public static SolidColorBrush Br(string hex) => ThemeMode.Brush(hex);
        /// <summary>The same colour in both modes (drawings that are frozen, like the icons).</summary>
        public static SolidColorBrush Fixed(string hex) { var b = new SolidColorBrush(Col(hex)); b.Freeze(); return b; }

        public static readonly SolidColorBrush Text = Br("#EDEDED");
        public static readonly SolidColorBrush TextDim = Br("#9A9AA0");
        public static readonly SolidColorBrush TextFaint = Br("#6E6E73");
        public static readonly SolidColorBrush Accent = Br("#0A84FF");
        public static readonly SolidColorBrush AccentIcon = Br("#3B9CFF");
        public static readonly SolidColorBrush WindowBg = Br("#1E1E1E");
        public static readonly SolidColorBrush SidebarBg = Br("#282828");
        public static readonly SolidColorBrush Divider = Br("#3A3A3A");
        public static readonly SolidColorBrush Hover = Br("#18FFFFFF");
        public static readonly SolidColorBrush SidebarSel = Br("#3A3A3C");
        public static readonly SolidColorBrush Selection = Br("#0A5AC2");
        public static readonly SolidColorBrush Red = Br("#FF5F57"), Yellow = Br("#FEBC2E"), Green = Br("#28C840");

        public static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily UiFontDisplay = new FontFamily("Segoe UI Variable Display, Segoe UI");
        public static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        // Segoe Fluent Icons glyphs
        public const string G_Back = "", G_Forward = "", G_Up = "", G_Down = "",
            G_Search = "", G_Icons = "", G_List = "", G_Columns = "", G_More = "",
            G_Clock = "", G_Apps = "", G_Desktop = "", G_Document = "", G_Download = "",
            G_Picture = "", G_Music = "", G_Video = "", G_Home = "", G_Cloud = "",
            G_PC = "", G_Drive = "", G_Tag = "", G_Chevron = "", G_Wifi4 = "",
            G_Wifi3 = "", G_Wifi2 = "", G_Wifi1 = "", G_WifiOff = "", G_Ethernet = "",
            G_NoNet = "", G_Vol0 = "", G_Vol1 = "", G_Vol2 = "", G_Vol3 = "", G_Mute = "",
            G_Folder = "", G_Share = "", G_Close = "", G_Battery = "", G_Charging = "",
            G_Tray = "", G_Settings = "", G_Power = "";

        public static TextBlock Glyph(string glyph, double size, Brush fg = null)
        {
            return new TextBlock
            {
                Text = glyph,
                FontFamily = IconFont,
                FontSize = size,
                Foreground = fg ?? Text,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
        }

        public static void ApplyWindowDefaults(Window w)
        {
            w.FontFamily = UiFont;
            w.FontSize = 13;
            w.Foreground = Text;
            TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(w, TextRenderingMode.ClearType);
        }

        static ResourceDictionary styles;
        public static ResourceDictionary Styles
        {
            get
            {
                if (styles == null) styles = (ResourceDictionary)XamlReader.Parse(ThemeMode.Xaml(StylesXaml.Xaml));
                return styles;
            }
        }

        public static void Install(Application app)
        {
            app.Resources.MergedDictionaries.Add(Styles);
            ThemeMode.Changed += () =>
            {
                int at = app.Resources.MergedDictionaries.IndexOf(styles);
                styles = null;
                app.Resources.MergedDictionaries[at] = Styles;
            };
        }
    }
}
