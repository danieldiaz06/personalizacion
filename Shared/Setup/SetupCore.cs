using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace MacWin.Setup
{
    /// <summary>A checkbox in the installer.</summary>
    public class SetupOption
    {
        public string Id, Title, Hint;
        public bool Default;
        /// <summary>When already installed: is it on right now?</summary>
        public Func<bool> Current;
    }

    /// <summary>
    /// Shared installer for the apps of this project. Installs per user (no admin) into
    /// %LOCALAPPDATA%\Programs\&lt;App&gt;, adds Start menu / desktop shortcuts and an entry in
    /// "Aplicaciones instaladas", and uninstalls cleanly. Each app adds its own options and steps.
    ///   XSetup.exe                       -> window: install / update / uninstall
    ///   Uninstall.exe /uninstall [/quiet] -> what Windows Settings runs
    ///   XSetup.exe /quiet                -> install with the default options
    ///   XSetup.exe /quiet /actualizar    -> automatic update: keeps the options you chose
    /// The app's exe travels inside the installer as the resource "app.exe"; its icon as "app.ico".
    /// </summary>
    public abstract class AppInstaller
    {
        public abstract string Name { get; }
        public abstract string Tagline { get; }
        /// <summary>Key under ...\Uninstall (kept stable between versions).</summary>
        public abstract string RegistryId { get; }
        public virtual string Description => Tagline;
        public virtual bool DesktopDefault => true;
        public virtual string Version => "1.0";
        public virtual string LaunchArgs => "";

        public string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name);
        public string AppExe => Path.Combine(InstallDir, Name + ".exe");
        public string UninstallExe => Path.Combine(InstallDir, "Uninstall.exe");
        string StartMenuLnk => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk");
        string DesktopLnk => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk");
        string UninstallKey => @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + RegistryId;
        protected const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public bool IsInstalled => File.Exists(AppExe);

        /// <summary>App-specific checkboxes (the desktop shortcut one is added by the base).</summary>
        protected virtual IEnumerable<SetupOption> AppOptions => Enumerable.Empty<SetupOption>();

        public IEnumerable<SetupOption> Options => AppOptions.Concat(new[]
        {
            new SetupOption { Id = "desktop", Title = "Crear un acceso directo en el escritorio", Default = DesktopDefault, Current = () => File.Exists(DesktopLnk) },
        });

        protected virtual void AfterInstall(IDictionary<string, bool> options) { }
        protected virtual void BeforeUninstall() { }
        public virtual string DoneMessage(IDictionary<string, bool> options) =>
            "Lo tienes en el menú Inicio" + (options["desktop"] ? " y en el escritorio." : ".");
        public virtual string UninstallQuestion => "Se quitará la app. Tus ajustes se conservan.";

        // ---------------- install / uninstall ----------------

        public void Install(IDictionary<string, bool> options)
        {
            StopApp();
            Directory.CreateDirectory(InstallDir);
            CopyAppFiles();

            string self = Process.GetCurrentProcess().MainModule.FileName;
            if (!self.Equals(UninstallExe, StringComparison.OrdinalIgnoreCase))
                File.Copy(self, UninstallExe, true);

            CreateShortcut(StartMenuLnk);
            if (options["desktop"]) CreateShortcut(DesktopLnk); else TryDelete(DesktopLnk);

            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", Name);
                k.SetValue("DisplayIcon", AppExe + ",0");
                k.SetValue("DisplayVersion", Version);
                k.SetValue("Publisher", "Tema Windows");
                k.SetValue("InstallLocation", InstallDir);
                k.SetValue("UninstallString", "\"" + UninstallExe + "\" /uninstall");
                k.SetValue("QuietUninstallString", "\"" + UninstallExe + "\" /uninstall /quiet");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)(InstalledBytes / 1024), RegistryValueKind.DWord);
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            }

            AfterInstall(options);
        }

        /// <summary>Puts the app in InstallDir. By default the resource "app.exe"; an app made of
        /// many files can override it.</summary>
        protected virtual void CopyAppFiles()
        {
            using (var res = typeof(AppInstaller).Assembly.GetManifestResourceStream("app.exe"))
            using (var f = File.Create(AppExe))
                res.CopyTo(f);
        }

        protected virtual long InstalledBytes => new FileInfo(AppExe).Length;

        public void Uninstall()
        {
            StopApp();
            BeforeUninstall();
            TryDelete(StartMenuLnk);
            TryDelete(DesktopLnk);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            TryDelete(AppExe);

            // Uninstall.exe may be the one running: remove it (and the folder) once this process has exited
            string cmd = "/c ping 127.0.0.1 -n 3 > nul & del /f /q \"" + UninstallExe + "\" & rd /q \"" + InstallDir + "\"";
            try { Process.Start(new ProcessStartInfo("cmd.exe", cmd) { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() }); } catch { }
        }

        public void Launch()
        {
            try { Process.Start(new ProcessStartInfo(AppExe, LaunchArgs) { UseShellExecute = true }); } catch { }
        }

        // ---------------- helpers for the apps ----------------

        /// <summary>Closes the installed copy so it can be replaced.</summary>
        protected virtual void StopApp()
        {
            foreach (var p in Process.GetProcessesByName(Name))
            {
                try
                {
                    if (p.MainModule.FileName.Equals(AppExe, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(3000); }
                }
                catch { }
            }
        }

        protected static void SetRun(string name, string command)
        {
            using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (command != null) run.SetValue(name, command);
                else run.DeleteValue(name, false);
            }
        }

        protected static bool HasRun(string name)
        {
            using (var run = Registry.CurrentUser.OpenSubKey(RunKey)) return run?.GetValue(name) != null;
        }

        void CreateShortcut(string lnk)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try
            {
                dynamic s = shell.CreateShortcut(lnk);
                s.TargetPath = AppExe;
                s.WorkingDirectory = InstallDir;
                s.IconLocation = AppExe + ",0";
                s.Description = Description;
                s.Save();
                Marshal.FinalReleaseComObject(s);
            }
            finally { Marshal.FinalReleaseComObject(shell); }
        }

        protected static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
    }

    public class SetupApp : Application
    {
        /// <summary>Entry point shared by every installer.</summary>
        public static int Run(AppInstaller installer, string[] args)
        {
            bool Has(string a) => args.Any(x => x.Equals(a, StringComparison.OrdinalIgnoreCase));
            bool uninstall = Has("/uninstall");

            if (Has("/quiet"))
            {
                try
                {
                    if (uninstall) installer.Uninstall();
                    else
                    {
                        bool keep = Has("/actualizar") && installer.IsInstalled;
                        installer.Install(installer.Options.ToDictionary(o => o.Id, o => keep && o.Current != null ? o.Current() : o.Default && !Has("/no" + o.Id)));
                    }
                    return 0;
                }
                catch { return 1; }
            }

            var app = new SetupApp { ShutdownMode = ShutdownMode.OnMainWindowClose };
            Theme.Install(app);
            app.Startup += (s, e) =>
            {
                var w = new SetupWindow(installer, uninstall);
                app.MainWindow = w;
                w.Show();
            };
            return app.Run();
        }
    }

    /// <summary>Small installer window: dark card with the app icon, options and two buttons.</summary>
    public class SetupWindow : Window
    {
        readonly AppInstaller inst;
        readonly StackPanel body = new StackPanel { Width = 340, Margin = new Thickness(26, 22, 26, 22) };

        public SetupWindow(AppInstaller installer, bool uninstallMode)
        {
            inst = installer;
            Theme.ApplyWindowDefaults(this);
            Title = "Instalar " + inst.Name;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Icon = AppIcon(32);

            var card = new Border
            {
                Background = Theme.Br("#F5262628"),
                BorderBrush = Theme.Br("#4D4D50"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Margin = new Thickness(18),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 26, ShadowDepth = 4, Opacity = 0.55 },
            };
            var root = new Grid();
            root.Children.Add(body);
            root.Children.Add(CloseButton());
            card.Child = root;
            Content = card;
            MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };

            if (uninstallMode) ShowUninstall(); else ShowMain();
        }

        UIElement CloseButton()
        {
            // Windows-style close button, top right
            var glyph = new TextBlock { Text = "", FontFamily = Theme.IconFont, FontSize = 10, Foreground = Theme.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var close = new Border { Width = 46, Height = 32, Background = Brushes.Transparent, Child = glyph, ToolTip = "Cerrar",
                                     HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(0, 13, 0, 0) };
            close.MouseEnter += (s, e) => { close.Background = Theme.Br("#C42B1C"); glyph.Foreground = Brushes.White; };
            close.MouseLeave += (s, e) => { close.Background = Brushes.Transparent; glyph.Foreground = Theme.Text; };
            close.MouseLeftButtonDown += (s, e) => e.Handled = true;   // don't start a window drag
            close.MouseLeftButtonUp += (s, e) => Close();
            return close;
        }

        static ImageSource AppIcon(int size)
        {
            try
            {
                using (var s = typeof(SetupWindow).Assembly.GetManifestResourceStream("app.ico"))
                {
                    var dec = new IconBitmapDecoder(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    return dec.Frames.OrderBy(f => Math.Abs(f.PixelWidth - size)).ThenByDescending(f => f.Format.BitsPerPixel).First();
                }
            }
            catch { return Art.AppLogo(); }
        }

        void Header(string title, string subtitle)
        {
            body.Children.Clear();
            body.Children.Add(new Image { Source = AppIcon(256), Width = 84, Height = 84, Margin = new Thickness(0, 6, 0, 12) });
            body.Children.Add(new TextBlock { Text = title, FontFamily = Theme.UiFontDisplay, FontSize = 20, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center });
            if (subtitle != null)
                body.Children.Add(new TextBlock { Text = subtitle, Foreground = Theme.TextDim, FontSize = 12.5, Margin = new Thickness(0, 6, 0, 0), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        }

        static CheckBox Option(string text, string hint, bool on)
        {
            var cb = new CheckBox { IsChecked = on, Margin = new Thickness(0, 12, 0, 0), VerticalContentAlignment = VerticalAlignment.Top };
            var t = new StackPanel { Margin = new Thickness(2, -1, 0, 0) };
            t.Children.Add(new TextBlock { Text = text, Foreground = Theme.Text, TextWrapping = TextWrapping.Wrap });
            if (hint != null) t.Children.Add(new TextBlock { Text = hint, Foreground = Theme.TextDim, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            cb.Content = t;
            return cb;
        }

        void Buttons(string secondary, Action onSecondary, string primary, Action onPrimary)
        {
            var g = new Grid { Margin = new Thickness(0, 22, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var ok = new Button { Content = primary, Style = (Style)Theme.Styles["Primary"], IsDefault = true, Padding = new Thickness(6, 7, 6, 7) };
            ok.Click += (s, e) => onPrimary();
            if (secondary != null)
            {
                var b = new Button { Content = secondary, Style = (Style)Theme.Styles["Secondary"], Padding = new Thickness(6, 7, 6, 7) };
                b.Click += (s, e) => onSecondary();
                g.Children.Add(b);
                Grid.SetColumn(ok, 2);
            }
            else Grid.SetColumnSpan(ok, 3);
            g.Children.Add(ok);
            body.Children.Add(g);
        }

        void ShowMain()
        {
            bool installed = inst.IsInstalled;
            Header(installed ? inst.Name + " ya está instalado" : "Instalar " + inst.Name,
                   installed ? "Puedes actualizarlo, cambiar las opciones o desinstalarlo." : inst.Tagline);

            body.Children.Add(new Border { Height = 1, Background = Theme.Divider, Margin = new Thickness(0, 18, 0, 2) });
            var boxes = new Dictionary<string, CheckBox>();
            foreach (var o in inst.Options)
            {
                bool on = installed && o.Current != null ? o.Current() : o.Default;
                var cb = Option(o.Title, o.Hint, on);
                boxes[o.Id] = cb;
                body.Children.Add(cb);
            }

            Buttons(installed ? "Desinstalar" : "Cancelar", installed ? (Action)ShowUninstall : Close,
                    installed ? "Actualizar" : "Instalar", () => DoInstall(boxes.ToDictionary(kv => kv.Key, kv => kv.Value.IsChecked == true)));
        }

        void DoInstall(IDictionary<string, bool> options)
        {
            try
            {
                Cursor = Cursors.Wait;
                inst.Install(options);
                Cursor = null;
                Header(inst.Name + " está listo", inst.DoneMessage(options));
                Buttons("Cerrar", Close, "Abrir " + inst.Name, () => { inst.Launch(); Close(); });
            }
            catch (Exception ex)
            {
                Cursor = null;
                Header("No se pudo instalar", ex.Message);
                Buttons(null, null, "Aceptar", Close);
            }
        }

        void ShowUninstall()
        {
            Header("¿Desinstalar " + inst.Name + "?", inst.UninstallQuestion);
            Buttons("Cancelar", Close, "Desinstalar", () =>
            {
                try
                {
                    inst.Uninstall();
                    Header(inst.Name + " se ha desinstalado", null);
                }
                catch (Exception ex) { Header("No se pudo desinstalar", ex.Message); }
                Buttons(null, null, "Aceptar", Close);
            });
        }
    }
}
