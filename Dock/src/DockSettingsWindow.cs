using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace MacWin.Dock
{
    /// <summary>
    /// The Dock's settings, like the Dock pane of macOS: sliders for the size of the Dock, of its icons
    /// and of the magnification, the look of the icons and when it hides. Every change shows at once.
    /// </summary>
    public class DockSettingsWindow : Window
    {
        readonly DockSettings s;
        readonly DockWindow dock;
        readonly List<Action> refreshers = new List<Action>();

        public DockSettingsWindow(DockSettings settings, DockWindow dock)
        {
            s = settings;
            this.dock = dock;
            Theme.ApplyWindowDefaults(this);
            Title = "Ajustes del Dock";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
            Topmost = true;

            var body = new StackPanel { Width = 820, Margin = new Thickness(20, 14, 20, 18) };
            // two columns, so the window fits on any screen: size and icons | look and behaviour
            var cols = new Grid();
            cols.ColumnDefinitions.Add(new ColumnDefinition());
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            cols.ColumnDefinitions.Add(new ColumnDefinition());
            var colL = new StackPanel(); var colR = new StackPanel();
            Grid.SetColumn(colR, 2);
            cols.Children.Add(colL); cols.Children.Add(colR);

            // title bar: the three lights (only the red one does something) and the title
            var bar = new Grid { Margin = new Thickness(-6, 0, 0, 14) };
            var lights = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var close = Light(Theme.Red);
            close.MouseLeftButtonUp += (o, e) => Close();
            close.Cursor = Cursors.Hand;
            close.ToolTip = "Cerrar";
            lights.Children.Add(close);
            lights.Children.Add(Light(Theme.Br("#4A4A4E")));
            lights.Children.Add(Light(Theme.Br("#4A4A4E")));
            bar.Children.Add(lights);
            bar.Children.Add(new TextBlock { Text = "Dock", FontWeight = FontWeights.SemiBold, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center });
            body.Children.Add(bar);
            body.Children.Add(cols);

            // ---- size
            var size = Group(colL, "Tamaño");
            AddSlider(size, "Tamaño del Dock", "Pequeño", "Grande",
                () => (s.IconSize - 32) / 64.0,
                v => dock.SetDockSize(32 + v * 64),
                () => Math.Round(s.IconSize) + " px");
            Line(size);
            AddSlider(size, "Tamaño de los iconos", "Pequeños", "Grandes",
                () => (s.IconScale - 0.6) / 0.4,
                v => { s.IconScale = Math.Round(0.6 + v * 0.4, 2); dock.Relayout(); },
                () => Math.Round(s.IconScale * 100) + " %");
            Line(size);
            AddToggle(size, "Ampliación", "El icono bajo el ratón se hace más grande", () => s.Magnify, v => { s.Magnify = v; dock.Relayout(); });
            AddSlider(size, "Cuánto crece", "Poco", "Mucho",
                () => (s.MagnifyScale - 1.1) / 0.9,
                v => { s.MagnifyScale = Math.Round(1.1 + v * 0.9, 2); dock.Relayout(); },
                () => "× " + s.MagnifyScale.ToString("0.0#"), () => s.Magnify);

            // ---- icons
            var icons = Group(colL, "Iconos");
            AddChoice(icons, "Forma", new[] { ("Cuadrados (macOS)", "squircle"), ("Originales", "original") },
                () => s.IconShape, v => { s.IconShape = v; dock.Redraw(); });
            Line(icons);
            AddChoice(icons, "Apariencia", new[] { ("Automática", "auto"), ("Clara", "claro"), ("Oscura", "oscuro"), ("Su color", "color") },
                () => s.IconTile, v => { s.IconTile = v; dock.Redraw(); }, () => s.IconShape != "original");
            icons.Children.Add(new TextBlock { Text = "Automática: clara u oscura según el modo de Windows. Oscura: como en macOS, con placas oscuras y los iconos blancos en gris oscuro.", Foreground = Theme.TextFaint, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 2) });
            Line(icons);
            AddSlider(icons, "Ajuste al cuadrado", "Con margen", "Hasta el borde",
                () => (s.IconFill - 0.5) / 0.5,
                v => { double f = Math.Round((0.5 + v * 0.5) * 50) / 50; if (Math.Abs(f - s.IconFill) > 0.001) { s.IconFill = f; dock.Redraw(); } },
                () => Math.Round(s.IconFill * 100) + " %", () => s.IconShape != "original");

            // ---- look of the Dock
            var look = Group(colR, "Aspecto");
            AddChoice(look, "Fondo", new[] { ("Translúcido", "glass"), ("Opaco", "solid") },
                () => s.Translucent ? "glass" : "solid", v => { s.Translucent = v == "glass"; dock.Relayout(); });
            Line(look);
            AddChoice(look, "Posición", new[] { ("Flotante", "float"), ("Pegado al borde", "edge") },
                () => s.Floating ? "float" : "edge", v => { s.Floating = v == "float"; dock.Relayout(); });
            Line(look);
            AddChoice(look, "Ancho", new[] { ("Compacto", "fit"), ("Todo el ancho", "full") },
                () => s.Expanded ? "full" : "fit", v => { s.Expanded = v == "full"; dock.ApplyWidth(); });

            // ---- behaviour
            var beh = Group(colR, "Comportamiento");
            AddChoice(beh, "Ocultar", new[] { ("Nunca (fijo)", "never"), ("Si se tapa", "smart"), ("Siempre", "always") },
                () => s.AutoHide ? "always" : s.SmartHide ? "smart" : "never",
                v => { s.AutoHide = v == "always"; s.SmartHide = v == "smart"; dock.ApplyBehaviour(); });
            Line(beh);
            AddToggle(beh, "Deslizarse al ocultarse", null, () => s.Slide, v => s.Slide = v);
            Line(beh);
            AddToggle(beh, "Saltos al abrir una app", null, () => s.Animations, v => s.Animations = v);
            Line(beh);
            AddChoice(beh, "El icono Apps abre", new[] { ("El menú del Dock", "own"), ("El menú Inicio", "start") },
                () => s.OwnMenu ? "own" : "start", v => { s.OwnMenu = v == "own"; dock.ApplyBehaviour(); });
            AddToggle(beh, "Abrirlo también con la tecla Windows", null, () => s.OwnMenu && s.MenuWithWinKey, v => { if (s.OwnMenu) s.MenuWithWinKey = v; dock.ApplyBehaviour(); });
            Line(beh);
            AddToggle(beh, "Ocultar la barra de tareas de Windows", null, () => s.HideTaskbar, v => { s.HideTaskbar = v; dock.ApplyBehaviour(); });
            Line(beh);
            AddToggle(beh, "Anclar las apps del Dock a la barra de tareas", null, () => s.SyncTaskbar, v => { s.SyncTaskbar = v; dock.SyncTaskbar(); });
            Line(beh);
            AddToggle(beh, "Iniciar con Windows", null, () => DockSettings.StartsWithWindows, v => DockSettings.StartsWithWindows = v);

            // ---- buttons
            var buttons = new DockPanel { Margin = new Thickness(0, 16, 0, 0), LastChildFill = false };
            var quit = new Button { Content = "Salir del Dock",Padding = new Thickness(14, 6, 14, 6) };
            quit.Click += (o, e) => Application.Current.Shutdown();
            var reset = new Button { Content = "Restablecer",Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0) };
            reset.Click += (o, e) => Reset();
            var done = new Button { Content = "Listo",Padding = new Thickness(22, 6, 22, 6), IsDefault = true };
            done.Click += (o, e) => Close();
            // by reference: they change with Windows' mode while the window is open
            quit.SetResourceReference(StyleProperty, "Secondary");
            reset.SetResourceReference(StyleProperty, "Secondary");
            done.SetResourceReference(StyleProperty, "Primary");
            DockPanel.SetDock(done, System.Windows.Controls.Dock.Right);
            buttons.Children.Add(quit);
            buttons.Children.Add(reset);
            buttons.Children.Add(done);
            body.Children.Add(buttons);

            Content = new Border
            {
                Background = Theme.Br("#F71E1E20"),
                BorderBrush = Theme.Br("#4D4D50"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Margin = new Thickness(20),
                Child = body,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Opacity = 0.55 }
            };
            // moved by its title bar (not from anywhere: the sliders need the mouse)
            bar.Background = Brushes.Transparent;
            bar.MouseLeftButtonDown += (o, e) => { try { DragMove(); } catch { } };
            KeyDown += (o, e) => { if (e.Key == Key.Escape) Close(); };
            Loaded += (o, e) => Native.Activate(new WindowInteropHelper(this).Handle);
        }

        void Reset()
        {
            var d = new DockSettings();
            s.Magnify = d.Magnify; s.MagnifyScale = d.MagnifyScale; s.IconScale = d.IconScale;
            s.IconShape = d.IconShape; s.IconTile = d.IconTile; s.IconFill = d.IconFill; s.Animations = d.Animations; s.Slide = d.Slide;
            s.Translucent = d.Translucent; s.Floating = d.Floating; s.Expanded = d.Expanded;
            s.OwnMenu = d.OwnMenu; s.MenuWithWinKey = d.MenuWithWinKey;
            dock.SetDockSize(d.IconSize);
            dock.ApplyWidth();
            dock.ApplyBehaviour();
            foreach (var r in refreshers) r();
        }

        // =================================================================== building blocks

        static Border Light(Brush b) => new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Background = b, Margin = new Thickness(0, 0, 8, 0) };

        /// <summary>A titled rounded box, like the groups of macOS settings.</summary>
        static StackPanel Group(Panel parent, string title)
        {
            parent.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = Theme.TextDim, Margin = new Thickness(4, 6, 0, 6) });
            var inner = new StackPanel();
            parent.Children.Add(new Border { Background = Theme.Br("#0FFFFFFF"), BorderBrush = Theme.Br("#14FFFFFF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 0, 8), Child = inner });
            return inner;
        }

        static void Line(Panel p) => p.Children.Add(new Border { Height = 1, Background = Theme.Br("#14FFFFFF"), Margin = new Thickness(0, 6, 0, 6) });

        void AddSlider(Panel p, string label, string left, string right, Func<double> get, Action<double> set, Func<string> value, Func<bool> enabled = null)
        {
            var box = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
            var head = new DockPanel();
            var val = new TextBlock { Foreground = Theme.TextDim, FontSize = 12 };
            DockPanel.SetDock(val, System.Windows.Controls.Dock.Right);
            head.Children.Add(val);
            if (label != null) head.Children.Add(new TextBlock { Text = label });
            box.Children.Add(head);

            var grid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var l = new TextBlock { Text = left, Foreground = Theme.TextFaint, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            var r = new TextBlock { Text = right, Foreground = Theme.TextFaint, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            var slider = new MacSlider();
            Grid.SetColumn(slider, 1); Grid.SetColumn(r, 2);
            grid.Children.Add(l); grid.Children.Add(slider); grid.Children.Add(r);
            box.Children.Add(grid);
            p.Children.Add(box);

            void Refresh()
            {
                slider.Value = get();
                val.Text = value();
                bool on = enabled == null || enabled();
                box.IsEnabled = on;
                box.Opacity = on ? 1 : 0.4;
            }
            slider.ValueChanged += v => { set(v); val.Text = value(); };
            slider.MouseWheel += (o, e) => { slider.Value += e.Delta > 0 ? 0.02 : -0.02; set(slider.Value); val.Text = value(); e.Handled = true; };
            refreshers.Add(Refresh);
            Refresh();
        }

        void AddToggle(Panel p, string label, string hint, Func<bool> get, Action<bool> set)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2), Background = Brushes.Transparent };
            var track = new Border { Width = 34, Height = 20, CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
            var knob = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 3, ShadowDepth = 1, Opacity = 0.35 } };
            track.Child = knob;
            DockPanel.SetDock(track, System.Windows.Controls.Dock.Right);
            row.Children.Add(track);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = label });
            if (hint != null) text.Children.Add(new TextBlock { Text = hint, Foreground = Theme.TextFaint, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 12, 0) });
            row.Children.Add(text);
            p.Children.Add(row);

            void Refresh()
            {
                bool on = get();
                track.Background = on ? Theme.Accent : Theme.Br("#4A4A4E");
                knob.Margin = new Thickness(on ? 16 : 2, 0, 0, 0);
            }
            row.Cursor = Cursors.Hand;
            row.MouseLeftButtonUp += (o, e) => { set(!get()); foreach (var r in refreshers) r(); e.Handled = true; };
            refreshers.Add(Refresh);
            Refresh();
        }

        void AddChoice(Panel p, string label, (string text, string value)[] options, Func<string> get, Action<string> set, Func<bool> enabled = null)
        {
            var box = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
            box.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 6) });
            var seg = new Grid();
            var frame = new Border { Background = Theme.Br("#2C2C2E"), CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Child = seg };
            var parts = new List<(Border b, string v)>();
            for (int i = 0; i < options.Length; i++)
            {
                seg.ColumnDefinitions.Add(new ColumnDefinition());
                var (t, v) = options[i];
                var b = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 5, 6, 5), Cursor = Cursors.Hand, Background = Brushes.Transparent,
                    Child = new TextBlock { Text = t, FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } };
                Grid.SetColumn(b, i);
                seg.Children.Add(b);
                parts.Add((b, v));
                b.MouseLeftButtonUp += (o, e) => { if (get() != v) { set(v); foreach (var r in refreshers) r(); } e.Handled = true; };
            }
            box.Children.Add(frame);
            p.Children.Add(box);

            void Refresh()
            {
                string cur = get();
                foreach (var (b, v) in parts)
                {
                    b.Background = v == cur ? Theme.Br("#636366") : Brushes.Transparent;
                    ((TextBlock)b.Child).Foreground = v == cur ? Theme.Br("#FFFFFF") : Theme.TextDim;
                }
                bool on = enabled == null || enabled();
                box.IsEnabled = on;
                box.Opacity = on ? 1 : 0.4;
            }
            refreshers.Add(Refresh);
            Refresh();
        }
    }
}
