using System;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Threading;

namespace MacWin
{
    /// <summary>
    /// A context menu opened from a window that never takes the focus (the Dock and its panels) doesn't close
    /// when you click somewhere else: Windows only lets the foreground app see those clicks. This closes it on
    /// a click outside our windows, on Esc, or when another window comes to the front.
    /// </summary>
    public static class MenuWatch
    {
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT pt);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT pt);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

        static readonly uint myPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

        static bool Down(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

        public static void Watch(ContextMenu m)
        {
            IntPtr fg = GetForegroundWindow();
            // the click that opened the menu may still be held: wait for it to be let go first
            bool wasDown = true;
            var t = new DispatcherTimer(DispatcherPriority.Input, m.Dispatcher) { Interval = TimeSpan.FromMilliseconds(40) };
            m.Closed += (s, e) => t.Stop();
            t.Tick += (s, e) =>
            {
                if (!m.IsOpen) { t.Stop(); return; }
                bool down = Down(0x01) || Down(0x02) || Down(0x04);
                bool close = false;
                if (down && !wasDown && GetCursorPos(out var pt))
                {
                    // a click on another app's window (the menu and its submenus are ours)
                    GetWindowThreadProcessId(WindowFromPoint(pt), out uint pid);
                    if (pid != myPid) close = true;
                }
                wasDown = down;
                if (Down(0x1B)) close = true;                               // Esc
                var now = GetForegroundWindow();
                if (now != fg && now != IntPtr.Zero)
                {
                    GetWindowThreadProcessId(now, out uint pid);
                    if (pid != myPid) close = true;                         // Alt+Tab, Win key...
                }
                if (close) { t.Stop(); m.IsOpen = false; }
            };
            t.Start();
        }
    }
}
