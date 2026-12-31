using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MacWin
{
    /// <summary>Small macOS-style alert / prompt dialog.</summary>
    public class MacDialog : Window
    {
        TextBox input;

        MacDialog(string title, string message, string okText, string cancelText, string defaultText, ImageSource icon)
        {
            Theme.ApplyWindowDefaults(this);
            Resources.MergedDictionaries.Add(Theme.Styles);
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = false;
            Topmost = true;

            var stack = new StackPanel { Width = 270, Margin = new Thickness(18) };
            var img = new Image { Source = icon ?? Art.AppLogo(), Width = 56, Height = 56, Margin = new Thickness(0, 4, 0, 10) };
            stack.Children.Add(img);
            stack.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 14, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrEmpty(message))
                stack.Children.Add(new TextBlock { Text = message, Foreground = Theme.TextDim, FontSize = 12, Margin = new Thickness(0, 6, 0, 0), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
            if (defaultText != null)
            {
                input = new TextBox { Text = defaultText, Margin = new Thickness(0, 12, 0, 0), Height = 28 };
                stack.Children.Add(input);
            }
            var buttons = new Grid { Margin = new Thickness(0, 16, 0, 0) };
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            var ok = new Button { Content = okText, Style = (Style)Theme.Styles["Primary"], IsDefault = true, Padding = new Thickness(6, 6, 6, 6) };
            ok.Click += (s, e) => { DialogResult = true; };
            if (cancelText != null)
            {
                var cancel = new Button { Content = cancelText, Style = (Style)Theme.Styles["Secondary"], IsCancel = true, Padding = new Thickness(6, 6, 6, 6) };
                cancel.Click += (s, e) => { DialogResult = false; };
                buttons.Children.Add(cancel);
                Grid.SetColumn(ok, 2);
            }
            else Grid.SetColumnSpan(ok, 3);
            buttons.Children.Add(ok);
            stack.Children.Add(buttons);

            Content = new Border
            {
                Background = Theme.Br("#F5262628"),
                BorderBrush = Theme.Br("#4D4D50"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Margin = new Thickness(16),
                Child = stack,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.55 }
            };
            MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } };
            Loaded += (s, e) =>
            {
                Native.Activate(new WindowInteropHelper(this).Handle);
                if (input != null)
                {
                    input.Focus();
                    // select the name without extension, like macOS
                    string t = input.Text;
                    int dot = t.LastIndexOf('.');
                    if (dot > 0) input.Select(0, dot); else input.SelectAll();
                }
            };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) DialogResult = false; };
        }

        public static bool Confirm(string title, string message, string okText = "Aceptar", string cancelText = "Cancelar", ImageSource icon = null, Window owner = null)
        {
            var d = new MacDialog(title, message, okText, cancelText, null, icon);
            if (owner != null && owner.IsVisible) { d.Owner = owner; d.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            return d.ShowDialog() == true;
        }

        public static void Alert(string title, string message, Window owner = null)
        {
            var d = new MacDialog(title, message, "Aceptar", null, null, null);
            if (owner != null && owner.IsVisible) { d.Owner = owner; d.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            d.ShowDialog();
        }

        public static string Prompt(string title, string message, string defaultText, string okText = "Aceptar", Window owner = null, ImageSource icon = null)
        {
            var d = new MacDialog(title, message, okText, "Cancelar", defaultText ?? "", icon);
            if (owner != null && owner.IsVisible) { d.Owner = owner; d.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            return d.ShowDialog() == true ? d.input.Text : null;
        }
    }

    /// <summary>A simple rounded slider (0..1) like the macOS volume control.</summary>
    public class MacSlider : Grid
    {
        readonly Border fill;
        readonly Ellipse knob;
        double value;
        public event Action<double> ValueChanged;

        public double Value
        {
            get => value;
            set { this.value = Math.Max(0, Math.Min(1, value)); Layout(); }
        }

        public MacSlider()
        {
            Height = 22;
            Background = Brushes.Transparent;
            var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Theme.Br("#4A4A4E"), VerticalAlignment = VerticalAlignment.Center };
            fill = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Theme.Br("#FFFFFF"), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            knob = new Ellipse { Width = 18, Height = 18, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Opacity = 0.4 } };
            Children.Add(track); Children.Add(fill); Children.Add(knob);
            SizeChanged += (s, e) => Layout();
            MouseLeftButtonDown += (s, e) => { CaptureMouse(); FromMouse(e); };
            MouseMove += (s, e) => { if (IsMouseCaptured) FromMouse(e); };
            MouseLeftButtonUp += (s, e) => ReleaseMouseCapture();
        }

        void FromMouse(MouseEventArgs e)
        {
            double w = ActualWidth - 18;
            if (w <= 0) return;
            Value = (e.GetPosition(this).X - 9) / w;
            ValueChanged?.Invoke(value);
        }

        void Layout()
        {
            double w = Math.Max(0, ActualWidth - 18);
            knob.Margin = new Thickness(value * w, 0, 0, 0);
            fill.Width = value * w + 9;
        }
    }
}
