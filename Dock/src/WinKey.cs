using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace MacWin.Dock
{
    /// <summary>
    /// The Windows key pressed alone opens the Dock's menu instead of the Start menu. Win + another key (Win+E, Win+L...)
    /// is left as it is, and in full screen games it does nothing. It only looks at whether another key came in
    /// between: what is typed is neither kept nor read.
    /// It has its own thread, so a busy Dock never delays the keyboard.
    /// </summary>
    public sealed class WinKey : IDisposable
    {
        const int WH_KEYBOARD_LL = 13;
        static readonly IntPtr Mine = new IntPtr(0x4D444F43);   // marks the keys sent from here

        readonly Action pressed;
        readonly LowLevelKeyboardProc proc;   // kept: Windows calls it for as long as the hook lives
        readonly Dispatcher thread;
        IntPtr hook;
        bool down, alone;
        int downAt;

        public WinKey(Action pressed)
        {
            this.pressed = pressed;
            proc = OnKey;
            var ready = new ManualResetEventSlim();
            Dispatcher d = null;
            var t = new Thread(() =>
            {
                d = Dispatcher.CurrentDispatcher;
                hook = Native.SetWindowsHookEx(WH_KEYBOARD_LL, proc, Native.GetModuleHandle(null), 0);
                ready.Set();
                Dispatcher.Run();
            }) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "Tecla Windows" };
            t.Start();
            ready.Wait();
            thread = d;
        }

        public void Dispose()
        {
            thread.Invoke(() => { if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook); hook = IntPtr.Zero; });
            thread.BeginInvokeShutdown(DispatcherPriority.Normal);
        }

        IntPtr OnKey(int code, IntPtr w, IntPtr l)
        {
            if (code < 0) return Native.CallNextHookEx(hook, code, w, l);
            var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(l);
            if (k.dwExtraInfo == Mine) return Native.CallNextHookEx(hook, code, w, l);
            bool isWin = k.vkCode == Native.VK_LWIN || k.vkCode == Native.VK_RWIN;
            bool isDown = (int)w == 0x100 || (int)w == 0x104;
            if (isWin && isDown)
            {
                // held down it repeats; after Win+L its release never arrives, so an old press doesn't count
                int now = Environment.TickCount;
                if (!down || now - downAt > 1000) alone = true;
                down = true;
                downAt = now;
            }
            else if (isDown) alone = false;
            else if (isWin && down)
            {
                down = false;
                if (alone && !FullScreen.Active)
                {
                    // Windows opens Start when the key goes up with nothing in between: an unassigned key (0xE8)
                    // goes first, then the release
                    Release((ushort)k.vkCode);
                    pressed();
                    return new IntPtr(1);
                }
            }
            return Native.CallNextHookEx(hook, code, w, l);
        }

        static void Release(ushort key)
        {
            INPUT Key(ushort vk, uint flags) => new INPUT { type = Native.INPUT_KEYBOARD, ki = new KEYBDINPUT { wVk = vk, dwFlags = flags, dwExtraInfo = Mine } };
            var keys = new[] { Key(0xE8, 0), Key(0xE8, Native.KEYEVENTF_KEYUP), Key(key, Native.KEYEVENTF_KEYUP | 1 /*extended*/) };
            Native.SendInput((uint)keys.Length, keys, Marshal.SizeOf(typeof(INPUT)));
        }
    }
}
