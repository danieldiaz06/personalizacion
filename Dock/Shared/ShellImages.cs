using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacWin
{
    /// <summary>Gets crisp icons / thumbnails from the Windows shell (any path, exe, or shell:AppsFolder\AUMID).</summary>
    public static class ShellImages
    {
        const uint SIIGBF_RESIZETOFIT = 0, SIIGBF_BIGGERSIZEOK = 1, SIIGBF_ICONONLY = 4, SIIGBF_THUMBNAILONLY = 8, SIIGBF_SCALEUP = 0x100;
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public static ImageSource Get(string parsingName, int size, bool iconOnly = true)
        {
            if (string.IsNullOrEmpty(parsingName)) return null;
            string key = parsingName + "|" + size + "|" + iconOnly;
            lock (cache)
            {
                if (cache.TryGetValue(key, out var img)) return img;
            }
            var result = Load(parsingName, size, iconOnly ? SIIGBF_ICONONLY : SIIGBF_RESIZETOFIT);
            lock (cache) { cache[key] = result; }
            return result;
        }

        /// <summary>Icon for a file, cached by extension for plain document types.</summary>
        public static ImageSource ForFile(string path, int size)
        {
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            bool perFile = ext == ".exe" || ext == ".lnk" || ext == ".ico" || ext == ".url" || ext == ".appref-ms" || ext == "" || ext == ".msc";
            if (perFile) return Get(path, size, true);
            string key = "ext:" + ext + "|" + size;
            lock (cache)
            {
                if (cache.TryGetValue(key, out var img)) return img;
            }
            var r = Load(path, size, SIIGBF_ICONONLY);
            lock (cache) { cache[key] = r; }
            return r;
        }

        /// <summary>Thumbnail (not cached: content may change).</summary>
        public static ImageSource Thumbnail(string path, int size)
        {
            return Load(path, size, SIIGBF_RESIZETOFIT);
        }

        static ImageSource Load(string parsingName, int size, uint flags)
        {
            object obj = null;
            IntPtr hbmp = IntPtr.Zero;
            try
            {
                Guid iid = typeof(IShellItemImageFactory).GUID;
                Native.SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out obj);
                var factory = (IShellItemImageFactory)obj;
                if (factory.GetImage(new SIZE(size, size), flags, out hbmp) != 0 || hbmp == IntPtr.Zero) return null;
                return FromHBitmap(hbmp);
            }
            catch { return null; }
            finally
            {
                if (hbmp != IntPtr.Zero) Native.DeleteObject(hbmp);
                if (obj != null) Marshal.ReleaseComObject(obj);
            }
        }

        static ImageSource FromHBitmap(IntPtr hbmp)
        {
            if (Native.GetObject(hbmp, Marshal.SizeOf(typeof(BITMAP)), out BITMAP bm) == 0) return null;
            int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
            if (bm.bmBitsPixel != 32 || bm.bmBits == IntPtr.Zero)
            {
                var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(hbmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            int stride = bm.bmWidthBytes;
            var buf = new byte[stride * h];
            Marshal.Copy(bm.bmBits, buf, 0, buf.Length);
            // DIB sections from the image factory are bottom-up: flip rows.
            var flipped = new byte[buf.Length];
            for (int y = 0; y < h; y++) Buffer.BlockCopy(buf, y * stride, flipped, (h - 1 - y) * stride, stride);
            // Some icons come without any alpha: make them opaque.
            bool anyAlpha = false;
            for (int i = 3; i < flipped.Length; i += 4) if (flipped[i] != 0) { anyAlpha = true; break; }
            if (!anyAlpha) for (int i = 3; i < flipped.Length; i += 4) flipped[i] = 255;
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, flipped, stride);
            bmp.Freeze();
            return bmp;
        }
    }
}
