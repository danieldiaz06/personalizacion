using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace MacWin
{
    /// <summary>File operations through the Windows shell (native progress, undo, conflict dialogs).</summary>
    public static class FileOps
    {
        static string Join(IEnumerable<string> paths) => string.Join("\0", paths) + "\0\0";

        static bool Run(uint func, IEnumerable<string> from, string to, ushort flags, IntPtr owner)
        {
            var op = new SHFILEOPSTRUCT
            {
                hwnd = owner,
                wFunc = func,
                pFrom = Join(from),
                pTo = to == null ? null : to + "\0\0",
                fFlags = flags,
            };
            return Native.SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted;
        }

        public static bool Recycle(IEnumerable<string> paths, IntPtr owner)
            => Run(Native.FO_DELETE, paths, null, (ushort)(Native.FOF_ALLOWUNDO | Native.FOF_NOCONFIRMATION | Native.FOF_WANTNUKEWARNING), owner);

        /// <summary>Deletes for good, without the Recycle Bin (Mayús+Supr). The caller asks first.</summary>
        public static bool Delete(IEnumerable<string> paths, IntPtr owner)
            => Run(Native.FO_DELETE, paths, null, (ushort)Native.FOF_NOCONFIRMATION, owner);

        /// <summary>Creates "name - Acceso directo.lnk" next to the target (or in destDir).</summary>
        public static string CreateShortcut(string target, string destDir = null)
        {
            try
            {
                string t = target.TrimEnd('\\');
                string dir = destDir ?? Path.GetDirectoryName(t) ?? t;
                string name = Path.GetFileName(t);
                if (string.IsNullOrEmpty(name)) name = t.Replace(":", "");
                string lnk = Path.Combine(dir, name + " - Acceso directo.lnk");
                for (int i = 2; File.Exists(lnk); i++) lnk = Path.Combine(dir, name + " - Acceso directo (" + i + ").lnk");
                dynamic ws = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic sc = ws.CreateShortcut(lnk);
                sc.TargetPath = target;
                sc.WorkingDirectory = Directory.Exists(target) ? target : (Path.GetDirectoryName(t) ?? "");
                sc.Save();
                return lnk;
            }
            catch { return null; }
        }

        public static bool Copy(IEnumerable<string> paths, string destDir, IntPtr owner)
        {
            var list = paths.ToList();
            // copying into the same folder: make "name - copia" like Explorer
            ushort flags = Native.FOF_ALLOWUNDO;
            if (list.Any(p => string.Equals(Path.GetDirectoryName(p.TrimEnd('\\')), destDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
                flags |= Native.FOF_RENAMEONCOLLISION;
            return Run(Native.FO_COPY, list, destDir, flags, owner);
        }

        public static bool Move(IEnumerable<string> paths, string destDir, IntPtr owner)
        {
            var list = paths.Where(p => !string.Equals(Path.GetDirectoryName(p.TrimEnd('\\')), destDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)).ToList();
            if (list.Count == 0) return true;
            return Run(Native.FO_MOVE, list, destDir, Native.FOF_ALLOWUNDO, owner);
        }

        public static bool Rename(string path, string newName, IntPtr owner)
        {
            string dest = Path.Combine(Path.GetDirectoryName(path.TrimEnd('\\')), newName);
            return Run(Native.FO_RENAME, new[] { path }, dest, Native.FOF_ALLOWUNDO, owner);
        }

        public static bool SameDrive(string a, string b)
        {
            try { return string.Equals(Path.GetPathRoot(a), Path.GetPathRoot(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        public static string ResolveShortcut(string lnk)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                dynamic ws = Activator.CreateInstance(t);
                dynamic sc = ws.CreateShortcut(lnk);
                string target = sc.TargetPath;
                return string.IsNullOrEmpty(target) ? null : target;
            }
            catch { return null; }
        }

        public static void Open(string path)
        {
            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) ?? "" });
            }
            catch (Exception ex)
            {
                MacDialog.Alert("No se ha podido abrir el archivo", ex.Message);
            }
        }

        public static void OpenWith(string path)
        {
            try { Process.Start("rundll32.exe", "shell32.dll,OpenAs_RunDLL " + path); } catch { }
        }

        public static string UniqueName(string dir, string baseName)
        {
            string p = Path.Combine(dir, baseName);
            int i = 2;
            while (Directory.Exists(p) || File.Exists(p)) p = Path.Combine(dir, baseName + " " + i++);
            return p;
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1000) return bytes + " bytes";
            string[] u = { "KB", "MB", "GB", "TB" };
            double v = bytes;
            int i = -1;
            do { v /= 1000; i++; } while (v >= 1000 && i < u.Length - 1);
            return v.ToString(v < 10 ? "0.#" : "0", System.Globalization.CultureInfo.GetCultureInfo("es-ES")) + " " + u[i];
        }
    }
}
