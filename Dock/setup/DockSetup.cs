using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MacWin.Setup
{
    /// <summary>DockSetup.exe: installs the Dock and, if wanted, starts it with Windows.</summary>
    public class DockInstaller : AppInstaller
    {
        [STAThread]
        public static int Main(string[] args) => SetupApp.Run(new DockInstaller(), args);

        public override string Name => "Dock";
        public override string Tagline => "El Dock de macOS para Windows: tus apps abajo, con sus ventanas.";
        public override string RegistryId => "MacDock";
        public override string Description => "Dock al estilo de macOS";
        public override bool DesktopDefault => false;
        public override string UninstallQuestion => "Se quitará el Dock y volverá la barra de tareas de Windows. Tus apps del Dock se conservan.";

        protected override IEnumerable<SetupOption> AppOptions => new[]
        {
            new SetupOption
            {
                Id = "startup",
                Title = "Iniciar con Windows",
                Hint = "El Dock se abre solo al encender el ordenador.",
                Default = true,
                Current = () => HasRun("Dock"),
            },
        };

        /// <summary>Only one Dock can run: close any copy (installed or not) before replacing it.</summary>
        protected override void StopApp()
        {
            foreach (var p in Process.GetProcessesByName("Dock"))
                try { p.Kill(); p.WaitForExit(20000); } catch { }   // it gives the taskbar back first: can take a while
        }

        protected override void AfterInstall(IDictionary<string, bool> options)
        {
            SetRun("Dock", options["startup"] ? "\"" + AppExe + "\"" : null);
            Launch();
        }

        protected override void BeforeUninstall()
        {
            SetRun("Dock", null);
            // the Dock was closed without saying goodbye: give the taskbar back here
            try { WinTaskbar.Show(); } catch { }
        }

        public override string DoneMessage(IDictionary<string, bool> options) =>
            "Ya está abajo, en el centro. Clic derecho en el Dock para sus ajustes. " + base.DoneMessage(options);
    }
}
