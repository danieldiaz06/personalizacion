using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;
using Microsoft.Win32;

namespace MacWin.Dock
{
    /// <summary>
    /// Copies the Dock's apps, in their order, to the ones pinned to the Windows taskbar.
    ///
    /// Windows has no public way to pin: its own (undocumented) pinned list accepts the call from other programs
    /// and does nothing. It does let them unpin, and then the taskbar reads its list again. So the list is written
    /// where Windows keeps it (HKCU\...\Explorer\Taskband) with one extra entry, and Windows is asked to unpin that
    /// one: the taskbar shows the new list at once, without restarting Explorer.
    ///
    /// Each app goes in as its item of Windows' list of apps (shell:AppsFolder, the Start menu's). Explorer takes
    /// out, and deletes, the shortcuts that other programs put in the list, so what isn't in the Start menu
    /// (folders, portable programs) stays only in the Dock.
    ///
    /// Apps pinned only in Windows are left alone: just the ones the Dock had copied are ever removed.
    /// </summary>
    public static class TaskbarPins
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband";
        static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");

        class Entry
        {
            public byte[] Pidl, Link;
            /// <summary>The app's id in shell:AppsFolder, or the path of a shortcut made by Windows.</summary>
            public string Id;
            /// <summary>What the shortcut opens.</summary>
            public DockPin Pin;
        }

        static readonly object gate = new object();
        static int last;

        /// <summary>Syncs in the background; several changes in a row end in a single pass with the last one.</summary>
        /// <param name="copied">Ids of the entries copied the last time.</param>
        /// <param name="done">Gets the ids copied now (on the background thread).</param>
        public static void SyncLater(List<DockPin> pins, Func<List<string>> copied, Action<List<string>> done)
        {
            int mine = Interlocked.Increment(ref last);
            pins = pins.ToList();
            var t = new Thread(() =>
            {
                Thread.Sleep(300);
                lock (gate)
                {
                    if (mine != last) return;
                    try { done(Sync(pins, copied())); }
                    catch (Exception e)
                    {
                        try { File.AppendAllText(Path.Combine(DockSettings.Dir, "errores.log"), DateTime.Now + "  Barra de tareas: " + e + Environment.NewLine); } catch { }
                    }
                }
            }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA);   // the shell's objects need it
            t.Start();
        }

        public static List<string> Sync(List<DockPin> pins, List<string> copied)
        {
            var before = Read();
            var left = before.ToList();
            var now = new List<Entry>();
            var apps = StartApps();
            foreach (var p in pins)
            {
                string id = IdOf(p, apps);
                var e = left.FirstOrDefault(x => id != null && Eq(x.Id, id) || x.Pin != null && SameApp(x.Pin, p));
                if (e != null) left.Remove(e);
                else if (id != null && !now.Any(x => Eq(x.Id, id))) e = FromName(@"shell:AppsFolder\" + id, id);
                if (e != null) now.Add(e);
            }
            var ids = now.Select(e => e.Id).ToList();
            var gone = left.Where(e => copied.Contains(e.Id, StringComparer.OrdinalIgnoreCase)).ToList();
            now.AddRange(left.Except(gone));
            if (now.SequenceEqual(before)) return ids;

            Write(now);
            foreach (var e in gone)
                if (e.Pin != null && e.Id.StartsWith(Folder + "\\", StringComparison.OrdinalIgnoreCase)) try { File.Delete(e.Id); } catch { }
            return ids;
        }

        static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        static bool SameApp(DockPin a, DockPin b)
        {
            if (a.AppId != null && b.AppId != null) return Eq(a.AppId, b.AppId);
            return a.Path != null && Eq(a.Path, b.Path) && (a.Args ?? "") == (b.Args ?? "");
        }

        // ---------------------------------------------------------------- the Start menu's apps

        /// <summary>Every item of shell:AppsFolder: its id and the program it opens (none for Store apps).</summary>
        internal static List<DockPin> StartApps()
        {
            var list = new List<DockPin>();
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
            {
                string args = item.ExtendedProperty("System.Link.Arguments") as string ?? "";
                // Chrome & co. only note there where they were opened from
                args = System.Text.RegularExpressions.Regex.Replace(args, @"--source-shortcut-location=\S+", "").Trim();
                list.Add(new DockPin { Name = item.Name, AppId = item.Path, Path = item.ExtendedProperty("System.Link.TargetParsingPath") as string, Args = args });
            }
            return list;
        }

        static string IdOf(DockPin p, List<DockPin> apps)
        {
            if (p.IsFolder) return null;
            var app = p.AppId == null ? null : apps.FirstOrDefault(a => Eq(a.AppId, p.AppId));
            if (app == null && p.Path != null)
                app = p.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                    ? apps.FirstOrDefault(a => Eq(a.Name, p.Name))
                    : apps.FirstOrDefault(a => Eq(a.Path, p.Path) && a.Args == (p.Args ?? ""));
            return app?.AppId;
        }

        static Entry FromName(string name, string id)
        {
            if (SHParseDisplayName(name, IntPtr.Zero, out IntPtr pidl, 0, out _) != 0) return null;
            var bytes = new byte[ILGetSize(pidl)];
            Marshal.Copy(pidl, bytes, 0, bytes.Length);
            Marshal.FreeCoTaskMem(pidl);
            return new Entry { Pidl = bytes, Link = LinkTo(bytes), Id = id };
        }

        static void MakeShortcut(string file, string target, string args)
        {
            dynamic ws = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic sc = ws.CreateShortcut(file);
            sc.TargetPath = target;
            sc.Arguments = args ?? "";
            sc.WorkingDirectory = Path.GetDirectoryName(target);
            sc.Save();
        }

        // ---------------------------------------------------------------- Windows' list
        // Favorites: for each app a 0 byte, the size and its item id list; 0xFF at the end.
        // FavoritesResolve: for each app the size and a shell link to it.

        static List<Entry> Read()
        {
            var list = new List<Entry>();
            byte[] fav, res;
            using (var k = Registry.CurrentUser.OpenSubKey(Key))
            {
                fav = k?.GetValue("Favorites") as byte[] ?? new byte[] { 0xFF };
                res = k?.GetValue("FavoritesResolve") as byte[] ?? new byte[0];
            }
            int i = 0;
            while (i < fav.Length && fav[i] == 0)
            {
                list.Add(new Entry { Pidl = Block(fav, i + 1) });
                i += 5 + list[list.Count - 1].Pidl.Length;
            }
            // not the format we know: better not to touch it
            if (i != fav.Length - 1 || fav[i] != 0xFF) throw new InvalidDataException("formato desconocido de la lista de apps ancladas");

            var links = new List<byte[]>();
            for (int r = 0; r < res.Length; r += 4 + links[links.Count - 1].Length) links.Add(Block(res, r));
            for (int n = 0; n < list.Count; n++)
            {
                var e = list[n];
                e.Link = links.Count == list.Count ? links[n] : LinkTo(e.Pidl);
                e.Id = NameOf(e.Pidl) ?? "";
                if (e.Id.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) e.Pin = DockApps.FromFile(e.Id);
            }
            return list;
        }

        static byte[] Block(byte[] data, int at)
        {
            int size = at + 4 <= data.Length ? BitConverter.ToInt32(data, at) : -1;
            if (size <= 0 || size > data.Length - at - 4) throw new InvalidDataException("formato desconocido de la lista de apps ancladas");
            return data.Skip(at + 4).Take(size).ToArray();
        }

        static void Write(List<Entry> list)
        {
            // the extra entry whose removal makes the taskbar read the list again
            string file = Path.Combine(Folder, "Dock (sincronizando).lnk");
            Directory.CreateDirectory(Folder);
            MakeShortcut(file, System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName, "--sync");
            var extra = FromName(file, file);
            bool ok = false;
            try
            {
                if (extra == null) throw new IOException("no se pudo crear el acceso directo temporal");
                Store(list.Concat(new[] { extra }));
                Unpin(file);
                ok = !Read().Any(e => Eq(e.Id, file));
            }
            finally
            {
                // Windows didn't take it out: leave the list right, the taskbar will read it the next time it starts
                if (!ok) Store(list);
                try { File.Delete(file); } catch { }
            }
        }

        static void Store(IEnumerable<Entry> list)
        {
            var fav = new MemoryStream();
            var res = new MemoryStream();
            void Put(MemoryStream s, byte[] b) { s.Write(BitConverter.GetBytes(b.Length), 0, 4); s.Write(b, 0, b.Length); }
            foreach (var e in list) { fav.WriteByte(0); Put(fav, e.Pidl); Put(res, e.Link); }
            fav.WriteByte(0xFF);
            using (var k = Registry.CurrentUser.CreateSubKey(Key))
            {
                k.SetValue("Favorites", fav.ToArray(), RegistryValueKind.Binary);
                k.SetValue("FavoritesResolve", res.ToArray(), RegistryValueKind.Binary);
                k.SetValue("FavoritesChanges", (k.GetValue("FavoritesChanges") as int? ?? 0) + 1, RegistryValueKind.DWord);
            }
        }

        static void Unpin(string file)
        {
            if (SHParseDisplayName(file, IntPtr.Zero, out IntPtr pidl, 0, out _) != 0) return;
            try
            {
                var list = (IPinnedList3)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("90aa3a4e-1cba-4233-b8bb-535773d48449")));
                list.Modify(pidl, IntPtr.Zero, 4);   // 4: PLMC_EXPLORER
                Marshal.FinalReleaseComObject(list);
            }
            finally { Marshal.FreeCoTaskMem(pidl); }
        }

        // ---------------------------------------------------------------- shell

        static string NameOf(byte[] pidl)
        {
            if (SHGetNameFromIDList(pidl, 0x80028000, out IntPtr s) != 0) return null;   // SIGDN_DESKTOPABSOLUTEPARSING
            try { return Marshal.PtrToStringUni(s); } finally { Marshal.FreeCoTaskMem(s); }
        }

        static byte[] LinkTo(byte[] pidl)
        {
            var link = (IShellLink)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
            Marshal.ThrowExceptionForHR(link.SetIDList(pidl));
            Marshal.ThrowExceptionForHR(CreateStreamOnHGlobal(IntPtr.Zero, true, out IStream s));
            ((IPersistStream)link).Save(s, true);
            s.Stat(out System.Runtime.InteropServices.ComTypes.STATSTG st, 1);
            var b = new byte[st.cbSize];
            s.Seek(0, 0, IntPtr.Zero);
            s.Read(b, b.Length, IntPtr.Zero);
            Marshal.FinalReleaseComObject(s);
            Marshal.FinalReleaseComObject(link);
            return b;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string name, IntPtr ctx, out IntPtr pidl, uint ask, out uint attrs);
        [DllImport("shell32.dll")] static extern int SHGetNameFromIDList(byte[] pidl, uint kind, out IntPtr name);
        [DllImport("shell32.dll")] static extern uint ILGetSize(IntPtr pidl);
        [DllImport("ole32.dll")] static extern int CreateStreamOnHGlobal(IntPtr h, bool free, out IStream s);

        // only the methods used have their real signature: the others just keep the place
        [ComImport, Guid("0dd79ae2-d156-45d4-9eeb-3b549769e940"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPinnedList3
        {
            void EnumObjects(); void GetPinnableInfo(); void IsPinnable(); void Resolve(); void LegacyModify(); void GetChangeCount();
            void IsPinned(); void GetPinnedItem(); void GetAppIDForPinnedItem(); void ItemChangeNotify();
            void UpdateForRemovedItemsAsNecessary(); void PinShellLink(); void GetPinnedItemForAppID();
            [PreserveSig] int Modify(IntPtr unpin, IntPtr pin, int caller);
        }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLink
        {
            void GetPath(); void GetIDList();
            [PreserveSig] int SetIDList([MarshalAs(UnmanagedType.LPArray)] byte[] pidl);
        }

        [ComImport, Guid("00000109-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPersistStream
        {
            void GetClassID(out Guid id);
            [PreserveSig] int IsDirty();
            void Load(IStream s);
            void Save(IStream s, [MarshalAs(UnmanagedType.Bool)] bool clearDirty);
        }
    }
}
