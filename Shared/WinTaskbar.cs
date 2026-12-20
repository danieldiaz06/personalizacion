using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MacWin
{
    /// <summary>
    /// Hides and shows the Windows taskbar (the main one and those of other monitors).
    /// Hiding also turns on its "hide automatically" setting so the space it took is freed;
    /// showing puts that setting back as it was. The previous state is kept in the registry,
    /// so it can be restored later even by another process (the uninstaller).
    /// </summary>
    public static class WinTaskbar
    {
        const string Key = @"Software\MacDock";

        /// <summary>The taskbars of explorer.exe (other apps may create windows with the same class).</summary>
        static List<IntPtr> Bars()
        {
            var list = new List<IntPtr>();
            foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            {
                IntPtr h = IntPtr.Zero;
                while ((h = Native.FindWindowEx(IntPtr.Zero, h, cls, null)) != IntPtr.Zero)
                {
                    Native.GetWindowThreadProcessId(h, out uint pid);
                    string exe = Native.ProcessPath(pid);
                    if (exe != null && exe.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase)) list.Add(h);
                }
            }
            return list;
        }

        static IntPtr Main()
        {
            foreach (var h in Bars()) if (Native.ClassName(h) == "Shell_TrayWnd") return h;
            return IntPtr.Zero;
        }

        static int State
        {
            get
            {
                var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = Main() };
                return (int)Native.SHAppBarMessage(Native.ABM_GETSTATE, ref d).ToUInt32();
            }
            set
            {
                var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = Main(), lParam = (IntPtr)value };
                Native.SHAppBarMessage(Native.ABM_SETSTATE, ref d);
            }
        }

        /// <summary>Is any explorer taskbar showing right now?</summary>
        public static bool Visible
        {
            get { foreach (var h in Bars()) if (Native.IsWindowVisible(h)) return true; return false; }
        }

        public static void Hide()
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Key))
            {
                // remember how it was only the first time (not every time we hide it again)
                if (k.GetValue("TaskbarState") == null) k.SetValue("TaskbarState", State, RegistryValueKind.DWord);
            }
            if ((State & Native.ABS_AUTOHIDE) == 0) State = State | Native.ABS_AUTOHIDE;
            foreach (var h in Bars()) Native.ShowWindow(h, Native.SW_HIDE);
        }

        public static void Show()
        {
            foreach (var h in Bars()) Native.ShowWindow(h, Native.SW_SHOWNA);
            using (var k = Registry.CurrentUser.CreateSubKey(Key))
            {
                if (k.GetValue("TaskbarState") is int old)
                {
                    State = old;
                    k.DeleteValue("TaskbarState", false);
                }
            }
        }
    }
}
