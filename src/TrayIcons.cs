using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacWin.Dock
{
    /// <summary>One icon of the notification area (the ones next to the clock, hidden ones included).</summary>
    public class TrayIcon
    {
        public IntPtr HWnd;
        public uint UID;
        public Guid Guid;
        public uint CallbackMessage;
        public uint Version;
        public string Tip = "";
        public ImageSource Icon;
        public bool Hidden;
        internal bool Same(IntPtr h, uint id, Guid g) => g != Guid.Empty ? g == Guid : (h == HWnd && id == UID);
    }

    /// <summary>
    /// Gets the notification area icons the way other taskbars do: a second, invisible "Shell_TrayWnd"
    /// window placed above the real one, so Shell_NotifyIcon calls from every app reach it first.
    /// Each message is copied and then passed on to the Windows taskbar unchanged, so nothing changes there.
    /// It runs on its own thread: apps wait for the answer, and the Dock's animations must not slow them down.
    /// </summary>
    public class TrayHost
    {
        readonly Dispatcher ui;
        readonly List<TrayIcon> icons = new List<TrayIcon>();
        readonly object gate = new object();
        IntPtr hwnd;
        WndProc proc;   // kept alive: the window calls it

        /// <summary>The icon list changed (raised on the UI thread).</summary>
        public event Action Changed;

        public TrayHost(Dispatcher ui)
        {
            this.ui = ui;
            new Thread(Run) { IsBackground = true, Name = "Bandeja del sistema" }.Start();
        }

        /// <summary>The icons to show: visible ones that answer clicks (Windows' own volume icon doesn't; it's in Controles).</summary>
        public List<TrayIcon> Icons { get { lock (gate) return icons.Where(i => !i.Hidden && i.Icon != null && i.CallbackMessage != 0).ToList(); } }

        bool notifyQueued;
        void Notify()
        {
            if (notifyQueued) return;
            notifyQueued = true;
            // apps often send several changes in a row: one refresh is enough
            ui.BeginInvoke(DispatcherPriority.Background, new Action(() => { notifyQueued = false; Changed?.Invoke(); }));
        }

        // ================================================================ the window

        void Run()
        {
            try
            {
                proc = WindowProc;
                var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf(typeof(WNDCLASSEX)), lpfnWndProc = proc, hInstance = Native.GetModuleHandle(null), lpszClassName = "Shell_TrayWnd" };
                if (RegisterClassEx(ref wc) == 0) return;
                hwnd = CreateWindowEx(0x80 /*TOOLWINDOW*/ | 0x8 /*TOPMOST*/, "Shell_TrayWnd", "", 0x80000000 /*POPUP*/, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
                if (hwnd == IntPtr.Zero) return;
                StayFirst();
                SetTimer(hwnd, (IntPtr)1, 1000, IntPtr.Zero);
                // ask every running app to send its icons again (what Windows does when the taskbar restarts)
                SendNotifyMessage((IntPtr)0xFFFF, Native.RegisterWindowMessage("TaskbarCreated"), IntPtr.Zero, IntPtr.Zero);

                while (GetMessage(out MSG m, IntPtr.Zero, 0, 0) > 0) { TranslateMessage(ref m); DispatchMessage(ref m); }
            }
            catch { }
        }

        IntPtr realTray;

        /// <summary>
        /// The Windows taskbar: the Shell_TrayWnd that belongs to explorer.exe. Only that one, so we never
        /// pass messages to another app doing the same trick (it would pass them back to us forever).
        /// </summary>
        IntPtr RealTray()
        {
            if (realTray != IntPtr.Zero && Native.IsWindow(realTray)) return realTray;
            realTray = IntPtr.Zero;
            IntPtr h = IntPtr.Zero;
            while ((h = Native.FindWindowEx(IntPtr.Zero, h, "Shell_TrayWnd", null)) != IntPtr.Zero)
            {
                if (h == hwnd) continue;
                try
                {
                    Native.GetWindowThreadProcessId(h, out uint pid);
                    using (var p = System.Diagnostics.Process.GetProcessById((int)pid))
                        if (string.Equals(p.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase)) return realTray = h;
                }
                catch { }
            }
            return IntPtr.Zero;
        }

        /// <summary>
        /// Keeps our window first in z-order (so apps find it) and with the same place and size as the
        /// real taskbar, because some apps look at that rectangle to place their menus.
        /// </summary>
        void StayFirst()
        {
            var real = RealTray();
            if (real != IntPtr.Zero && Native.GetWindowRect(real, out RECT r))
                Native.SetWindowPos(hwnd, new IntPtr(-1), r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, 0x0010 /*NOACTIVATE*/);
            else
                Native.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }

        IntPtr WindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
        {
            try
            {
                if (msg == 0x004A /*WM_COPYDATA*/)
                {
                    var cds = (COPYDATASTRUCT)Marshal.PtrToStructure(l, typeof(COPYDATASTRUCT));
                    if (cds.dwData == (IntPtr)1) OnNotifyIcon(cds);
                    // everything goes on to the real taskbar, and its answer back to the app
                    var real = RealTray();
                    if (real != IntPtr.Zero)
                    {
                        SendMessageTimeout(real, msg, w, l, 0x0002 /*ABORTIFHUNG*/, 4000, out IntPtr result);
                        return result;
                    }
                    return cds.dwData == (IntPtr)1 ? (IntPtr)1 : IntPtr.Zero;
                }
                if (msg == 0x0113 /*WM_TIMER*/) { StayFirst(); RemoveDead(); return IntPtr.Zero; }
            }
            catch { }
            return DefWindowProc(h, msg, w, l);
        }

        // ================================================================ Shell_NotifyIcon messages

        const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
        const uint NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, NIF_STATE = 8, NIF_GUID = 0x20;

        void OnNotifyIcon(COPYDATASTRUCT cds)
        {
            int size = Marshal.SizeOf(typeof(SHELLTRAYDATA));
            if (cds.cbData < 8 + 24) return;
            // old apps send a shorter struct: copy what there is into a full-size, zeroed buffer
            var buf = Marshal.AllocHGlobal(size);
            try
            {
                var zero = new byte[size];
                Marshal.Copy(zero, 0, buf, size);
                var bytes = new byte[Math.Min(size, cds.cbData)];
                Marshal.Copy(cds.lpData, bytes, 0, bytes.Length);
                Marshal.Copy(bytes, 0, buf, bytes.Length);
                var d = (SHELLTRAYDATA)Marshal.PtrToStructure(buf, typeof(SHELLTRAYDATA));
                if (d.dwSignature != 0x34753423) return;
                // guidItem sits at byte 944 of the message: only newer apps send it
                Apply(d.dwMessage, d.nid, cds.cbData >= 944 + 16);
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        void Apply(uint message, NOTIFYICONDATA32 n, bool hasGuid)
        {
            var hWnd = new IntPtr((long)n.hWnd);
            var guid = hasGuid && (n.uFlags & NIF_GUID) != 0 ? n.guidItem : Guid.Empty;
            bool changed = false;
            lock (gate)
            {
                var icon = icons.FirstOrDefault(i => i.Same(hWnd, n.uID, guid));
                switch (message)
                {
                    case NIM_ADD:
                    case NIM_MODIFY:
                        if (icon == null) { icon = new TrayIcon { HWnd = hWnd, UID = n.uID, Guid = guid }; icons.Add(icon); }
                        if ((n.uFlags & NIF_MESSAGE) != 0) icon.CallbackMessage = n.uCallbackMessage;
                        if ((n.uFlags & NIF_TIP) != 0) icon.Tip = (n.szTip ?? "").Trim();
                        if ((n.uFlags & NIF_STATE) != 0 && (n.dwStateMask & 1) != 0) icon.Hidden = (n.dwState & 1) != 0;
                        if ((n.uFlags & NIF_ICON) != 0) icon.Icon = ToImage(new IntPtr((long)n.hIcon)) ?? icon.Icon;
                        changed = true;
                        break;
                    case NIM_DELETE:
                        if (icon != null) { icons.Remove(icon); changed = true; }
                        break;
                    case NIM_SETVERSION:
                        if (icon != null) icon.Version = n.uTimeoutOrVersion;
                        break;
                }
            }
            if (changed) Notify();
        }

        static ImageSource ToImage(IntPtr hIcon)
        {
            if (hIcon == IntPtr.Zero) return null;
            try
            {
                var b = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                b.Freeze();
                return b;
            }
            catch { return null; }
        }

        void RemoveDead()
        {
            bool changed;
            lock (gate) changed = icons.RemoveAll(i => !Native.IsWindow(i.HWnd)) > 0;
            if (changed) Notify();
        }

        // ================================================================ clicks

        const uint WM_CONTEXTMENU = 0x007B, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203,
                   WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205, NIN_SELECT = 0x0400;

        /// <summary>Sends the app the same messages a click on its icon in the taskbar would.</summary>
        public static void Click(TrayIcon icon, bool right, bool doubleClick)
        {
            if (icon == null || icon.CallbackMessage == 0 || !Native.IsWindow(icon.HWnd)) return;
            Native.GetWindowThreadProcessId(icon.HWnd, out uint pid);
            Native.AllowSetForegroundWindow((int)pid);
            Native.GetCursorPos(out POINT pt);

            void Send(uint m)
            {
                IntPtr w, l;
                if (icon.Version >= 4)
                {
                    w = new IntPtr((pt.X & 0xFFFF) | ((pt.Y & 0xFFFF) << 16));
                    l = new IntPtr((m & 0xFFFF) | ((icon.UID & 0xFFFF) << 16));
                }
                else { w = new IntPtr(icon.UID); l = new IntPtr(m); }
                SendNotifyMessage(icon.HWnd, icon.CallbackMessage, w, l);
            }

            if (right)
            {
                Send(WM_RBUTTONDOWN); Send(WM_RBUTTONUP);
                if (icon.Version >= 4) Send(WM_CONTEXTMENU);
            }
            else if (doubleClick) { Send(WM_LBUTTONDBLCLK); Send(WM_LBUTTONUP); }
            else
            {
                Send(WM_LBUTTONDOWN); Send(WM_LBUTTONUP);
                if (icon.Version >= 4) Send(NIN_SELECT);
            }
        }

        // ================================================================ Win32

        delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASSEX
        {
            public int cbSize; public uint style; public WndProc lpfnWndProc; public int cbClsExtra, cbWndExtra;
            public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string lpszMenuName, lpszClassName; public IntPtr hIconSm;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }

        [StructLayout(LayoutKind.Sequential)]
        struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }

        // what Shell_NotifyIcon sends: handles are always 32 bits here, also on 64-bit Windows
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NOTIFYICONDATA32
        {
            public uint cbSize, hWnd, uID, uFlags, uCallbackMessage, hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
            public uint dwState, dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
            public uint uTimeoutOrVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
            public uint dwInfoFlags;
            public Guid guidItem;
            public uint hBalloonIcon;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHELLTRAYDATA { public int dwSignature; public uint dwMessage; public NOTIFYICONDATA32 nid; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(uint exStyle, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG m);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr proc);
        [DllImport("user32.dll")] static extern bool SendNotifyMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    }
}
