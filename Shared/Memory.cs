using System;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading;

namespace MacWin
{
    /// <summary>
    /// Gives back to Windows what reading the apps, their icons and the files leaves behind: a lot of memory for a
    /// few seconds that the Dock doesn't need again while it just sits there. The Reloj, after drawing each minute.
    /// </summary>
    static class Memory
    {
        /// <summary>For the test pictures: the process ends right away.</summary>
        public static bool Off;
        static int waiting;

        /// <summary>A few seconds from now, in the background; several requests in a row are a single one.</summary>
        public static void ReleaseLater()
        {
            if (Off || Interlocked.Exchange(ref waiting, 1) == 1) return;
            new Thread(() =>
            {
                Thread.Sleep(5000);
                waiting = 0;
                try { Release(); } catch { }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
        }

        static void Release()
        {
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect();
            GC.WaitForPendingFinalizers();   // pictures and shell objects nobody uses any more
            GC.Collect();
            // the same for the heaps of Windows' own libraries
            var info = new HeapOptimize { Version = 1 };
            HeapSetInformation(IntPtr.Zero, 3 /*HeapOptimizeResources*/, ref info, (IntPtr)Marshal.SizeOf(typeof(HeapOptimize)));
            // what was only used to start leaves the RAM; what is used comes straight back
            SetProcessWorkingSetSize(GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1));
        }

        [StructLayout(LayoutKind.Sequential)] struct HeapOptimize { public int Version, Flags; }
        [DllImport("kernel32.dll")] static extern bool HeapSetInformation(IntPtr heap, int what, ref HeapOptimize info, IntPtr size);
        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    }
}
