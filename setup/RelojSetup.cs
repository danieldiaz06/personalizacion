using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MacWin.Setup
{
    /// <summary>RelojSetup.exe: installs the wallpaper clock and, if wanted, starts it with Windows.</summary>
    public class RelojInstaller : AppInstaller
    {
        [STAThread]
        public static int Main(string[] args) => SetupApp.Run(new RelojInstaller(), args);

        public override string Name => "Reloj";
        public override string Tagline => "La hora en grande dentro del fondo de pantalla, con lo que quieras de la imagen por delante, como en Wallpaper Engine o la pantalla de bloqueo del iPhone.";
        public override string RegistryId => "MacReloj";
        public override string Description => "Fondo de pantalla con reloj";
        public override bool DesktopDefault => false;
        public override string UninstallQuestion => "Se quitará el reloj del fondo de pantalla y dejará de arrancar con Windows. Sus ajustes se conservan.";

        protected override IEnumerable<SetupOption> AppOptions => new[]
        {
            new SetupOption
            {
                Id = "startup",
                Title = "Iniciar con Windows",
                Hint = "El fondo con la hora aparece al encender el ordenador.",
                Default = true,
                Current = () => HasRun("Reloj"),
            },
        };

        /// <summary>Only one clock can run: close any copy before replacing it.</summary>
        protected override void StopApp()
        {
            foreach (var p in Process.GetProcessesByName("Reloj"))
                try { p.Kill(); p.WaitForExit(3000); } catch { }
        }

        protected override void AfterInstall(IDictionary<string, bool> options)
        {
            SetRun("Reloj", options["startup"] ? "\"" + AppExe + "\"" : null);
            Launch();
        }

        protected override void BeforeUninstall() => SetRun("Reloj", null);

        public override string DoneMessage(IDictionary<string, bool> options) =>
            "Ya está en tu fondo de pantalla. Sus opciones están en su icono de la bandeja (junto a la hora): ahí eliges la imagen y recortas con Paint lo que va delante de la hora. " + base.DoneMessage(options);
    }
}
