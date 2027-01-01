using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacWin.Dock
{
    /// <summary>
    /// Windows icons in the macOS format: every app as the same rounded square ("squircle").
    ///  - Icons that already fill their square (Notes, Calendar...) are cut to the squircle.
    ///  - The rest (Chrome, Spotify, folders...) fill the square with their own colours or go on a light or dark tile.
    /// </summary>
    public static class DockIcons
    {
        /// <summary>The squircle in a 100 x 100 box: a superellipse like the one of macOS icons.</summary>
        public static readonly Geometry Squircle = MakeSquircle();

        static Geometry MakeSquircle()
        {
            const double n = 5, r = 50;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                const int steps = 160;
                for (int i = 0; i <= steps; i++)
                {
                    double t = 2 * Math.PI * i / steps, co = Math.Cos(t), si = Math.Sin(t);
                    double x = r + r * Math.Sign(co) * Math.Pow(Math.Abs(co), 2 / n);
                    double y = r + r * Math.Sign(si) * Math.Pow(Math.Abs(si), 2 / n);
                    if (i == 0) c.BeginFigure(new Point(x, y), true, true);
                    else c.LineTo(new Point(x, y), true, true);
                }
            }
            g.Freeze();
            return g;
        }

        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>();
        static readonly Dictionary<ImageSource, string> ids = new Dictionary<ImageSource, string>();

        /// <summary>Icons that come with their own dark drawing ("x-claro.ico" next to "x-oscuro.ico"): light one -> dark one.</summary>
        internal static readonly Dictionary<ImageSource, ImageSource> DarkVersion = new Dictionary<ImageSource, ImageSource>();

        /// <summary>The icon as the Dock shows it. shape: "squircle" or "original"; tile: "claro", "oscuro" or <see cref="Fitted"/>.</summary>
        public static ImageSource Make(ImageSource src, string name, string shape, string tile, int px, double fill = 0.86)
        {
            if (src != null && (tile == "oscuro" || tile == Fitted && !ThemeMode.Light) && shape != "original" && DarkVersion.TryGetValue(src, out var dark)) src = dark;
            fill = Math.Round(Math.Max(0.5, Math.Min(1, fill)), 2);
            string id = "letter:" + name;
            if (src != null && !ids.TryGetValue(src, out id)) ids[src] = id = ids.Count.ToString();
            string key = id + "|" + shape + "|" + tile + "|" + px + "|" + fill;
            if (cache.TryGetValue(key, out var img)) return img;
            ImageSource vector;
            if (shape == "original") vector = src == null ? Letter(name, "oscuro") : Trim(src);
            else if (src == null) vector = Letter(name, tile);
            else
            {
                string vkey = id + "|" + tile + "|" + fill;
                if (!cache.TryGetValue(vkey, out vector)) cache[vkey] = vector = Compose(src, tile, fill);
            }
            return cache[key] = Rasterize(vector, px);
        }

        /// <summary>
        /// The finished icon as a bitmap of exactly the pixels it will use on screen. Drawn in one go with
        /// high-quality filtering, the Windows picture inside stays sharp instead of being scaled twice.
        /// </summary>
        public static ImageSource Rasterize(ImageSource img, int px)
        {
            if (img == null || px < 8) return img;
            try
            {
                var dv = new DrawingVisual();
                RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.Fant);
                RenderOptions.SetEdgeMode(dv, EdgeMode.Unspecified);
                using (var dc = dv.RenderOpen())
                {
                    // a big Windows icon is first brought near the size with a good filter, then drawn
                    dc.DrawImage(img, new Rect(0, 0, px, px));
                }
                var bmp = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(dv);
                bmp.Freeze();
                return bmp;
            }
            catch { return img; }
        }

        /// <summary>The appearance without plates: every icon fills the square with its own colours.</summary>
        public const string Fitted = "ajustado";

        /// <summary>
        /// An icon that covers most of its square (Chrome, Spotify: round): its edge colours go on to the corners,
        /// so it fills the whole square. Null when it is a loose drawing (a folder, a letter...).
        /// </summary>
        static BitmapSource Spread(BitmapSource b)
        {
            try
            {
                var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
                int w = c.PixelWidth, h = c.PixelHeight, stride = w * 4;
                var px = new byte[stride * h];
                c.CopyPixels(px, stride, 0);
                int opaque = 0;
                for (int i = 3; i < px.Length; i += 4) if (px[i] > 200) opaque++;
                if (opaque < w * h * 0.7) return null;
                // the four sides must be reached too: a round icon does, a wide or tall one doesn't
                int m = Math.Max(1, w / 20);
                byte A(int x, int y) => px[y * stride + x * 4 + 3];
                if (A(w / 2, m) < 200 || A(w / 2, h - 1 - m) < 200 || A(m, h / 2) < 200 || A(w - 1 - m, h / 2) < 200) return null;

                var o = new byte[px.Length];
                double cx = (w - 1) / 2.0, cy = (h - 1) / 2.0, inside = w * 0.02;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * stride + x * 4;
                        int a = px[i + 3], from = i;
                        if (a < 255)
                        {
                            // towards the centre until the solid part, and a little more (the edge is often blurred or darker)
                            double dx = cx - x, dy = cy - y, len = Math.Sqrt(dx * dx + dy * dy);
                            if (len > 0) { dx /= len; dy /= len; }
                            double extra = -1;
                            for (double s = 0; s <= len; s++)
                            {
                                int q = (int)Math.Round(y + dy * s) * stride + (int)Math.Round(x + dx * s) * 4;
                                if (px[q + 3] < 250) continue;
                                if (extra < 0) extra = s + inside;
                                from = q;
                                if (s >= extra) break;
                            }
                        }
                        for (int k = 0; k < 3; k++) o[i + k] = (byte)((px[i + k] * a + px[from + k] * (255 - a)) / 255);
                        o[i + 3] = 255;
                    }
                var res = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, o, stride);
                res.Freeze();
                return res;
            }
            catch { return null; }
        }

        /// <summary>Behind a loose drawing: its own colour, deep if the drawing is light and light if it is dark, so it always stands out.</summary>
        static Brush OwnBrush(BitmapSource b, Color main)
        {
            double light = 0, n = 0;
            try
            {
                var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
                int stride = c.PixelWidth * 4;
                var px = new byte[stride * c.PixelHeight];
                c.CopyPixels(px, stride, 0);
                for (int i = 0; i < px.Length; i += 4)
                {
                    if (px[i + 3] < 128) continue;
                    light += (0.114 * px[i] + 0.587 * px[i + 1] + 0.299 * px[i + 2]) / 255;
                    n++;
                }
            }
            catch { }
            bool dark = n > 0 && light / n < 0.3;
            Color top, bottom;
            if (Math.Max(main.R, Math.Max(main.G, main.B)) - Math.Min(main.R, Math.Min(main.G, main.B)) < 20)
            {
                top = Theme.Col(dark ? "#D6D6DC" : DarkTop); bottom = Theme.Col(dark ? "#AEAEB6" : DarkBottom);
            }
            else if (dark) { top = Mix(main, Colors.White, 0.7); bottom = Mix(main, Colors.White, 0.45); }
            else { top = Mix(main, Colors.Black, 0.55); bottom = Mix(main, Colors.Black, 0.76); }
            var res = new LinearGradientBrush(top, bottom, 90);
            res.Freeze();
            return res;
        }

        /// <summary>fill: how much of the tile a non-square icon takes (1 = edge to edge, clipped to the squircle).</summary>
        static ImageSource Compose(ImageSource src, string tile, double fill)
        {
            var t = Trim(src) as BitmapSource;
            if (t == null) return src;
            Analyse(t, out bool fills, out Color main);

            var g = new DrawingGroup();

            if (tile == Fitted)
            {
                // no plate: the icon itself is the square
                var full = fills ? t : Spread(t);
                if (full != null)
                {
                    var pic = new DrawingGroup { ClipGeometry = Squircle };
                    RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.Fant);
                    pic.Children.Add(new ImageDrawing(full, new Rect(-3, -3, 106, 106)));
                    g.Children.Add(pic);
                    g.Children.Add(new GeometryDrawing(null, new Pen(TileEdge("claro"), 1), Squircle));
                }
                else
                {
                    g.Children.Add(new GeometryDrawing(OwnBrush(t, main), new Pen(TileEdge("claro"), 1), Squircle));
                    var glyph = new DrawingGroup { ClipGeometry = Squircle };
                    RenderOptions.SetBitmapScalingMode(glyph, BitmapScalingMode.Fant);
                    double side = 100 * fill, at = (100 - side) / 2;
                    glyph.Children.Add(new ImageDrawing(t, new Rect(at, at, side, side)));
                    g.Children.Add(glyph);
                }
                var res = new DrawingImage(g);
                res.Freeze();
                return res;
            }

            BitmapSource glyphOnly = fills ? ColourTileGlyph(t) : null;
            if (glyphOnly != null)
            {
                // a white drawing on a plain colour (Claude...): the same tile as the rest, the drawing in that colour
                g.Children.Add(new GeometryDrawing(TileBrush(tile, main), new Pen(TileEdge(tile), 1), Squircle));
                var pic = new DrawingGroup { ClipGeometry = Squircle };
                RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.Fant);
                pic.Children.Add(new ImageDrawing(glyphOnly, new Rect(-3, -3, 106, 106)));
                g.Children.Add(pic);
            }
            else if (fills)
            {
                // already a square icon: cut it to the squircle (a little bigger, so its own corners go away)
                var pic = new DrawingGroup { ClipGeometry = Squircle };
                RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.Fant);
                pic.Children.Add(new ImageDrawing(tile == "oscuro" ? Darken(t) : t, new Rect(-3, -3, 106, 106)));
                g.Children.Add(pic);
                g.Children.Add(new GeometryDrawing(null, new Pen(TileEdge(tile == "oscuro" ? "oscuro" : "claro"), 1), Squircle));
            }
            else
            {
                g.Children.Add(new GeometryDrawing(TileBrush(tile, main), new Pen(TileEdge(tile), 1), Squircle));
                // the icon fitted to the square: as big as "Ajuste" says, never outside the squircle
                var glyph = new DrawingGroup { ClipGeometry = Squircle };
                RenderOptions.SetBitmapScalingMode(glyph, BitmapScalingMode.Fant);
                double side = 100 * fill, at = (100 - side) / 2;
                glyph.Children.Add(new ImageDrawing(t, new Rect(at, at, side, side)));
                g.Children.Add(glyph);
            }
            var img = new DrawingImage(g);
            img.Freeze();
            return img;
        }

        /// <summary>
        /// Dark mode, like the dark icons of macOS: an icon with a white background (Notes, Calendar...)
        /// gets a dark one. Only the greys are turned around (white to dark grey, black to almost white),
        /// so its colours stay. Icons that aren't mostly white are left as they are.
        /// </summary>
        static BitmapSource Darken(BitmapSource b)
        {
            try
            {
                var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
                int w = c.PixelWidth, h = c.PixelHeight, stride = w * 4;
                var px = new byte[stride * h];
                c.CopyPixels(px, stride, 0);
                int light = 0, opaque = 0;
                for (int i = 0; i < px.Length; i += 4)
                {
                    if (px[i + 3] < 128) continue;
                    opaque++;
                    int max = Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])), min = Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]));
                    if (max > 215 && max - min < 30) light++;
                }
                if (opaque == 0 || light < opaque * 0.4) return b;
                Color top = Theme.Col(DarkTop), bottom = Theme.Col(DarkBottom);
                for (int i = 0; i < px.Length; i += 4)
                {
                    int a = px[i + 3];
                    if (a == 0) continue;
                    // the pixels are premultiplied-free BGRA: work on the colour itself
                    double bl = px[i], gr = px[i + 1], rd = px[i + 2];
                    double max = Math.Max(bl, Math.Max(gr, rd)), min = Math.Min(bl, Math.Min(gr, rd));
                    if (max <= 0 || (max - min) / max > 0.22) continue;      // a real colour: keep it
                    // white -> the grey of the dark tile at that height, black -> #F2F2F2
                    var to = Mix(Mix(top, bottom, (double)(i / stride) / h), Color.FromRgb(0xF2, 0xF2, 0xF2), 1 - max / 255.0);
                    px[i] = to.B; px[i + 1] = to.G; px[i + 2] = to.R;
                }
                var o = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, stride);
                o.Freeze();
                return o;
            }
            catch { return b; }
        }

        /// <summary>
        /// A square icon that is a white drawing on one plain colour (Claude's orange...): returns only
        /// the drawing, painted in that colour, to go on the same tile (light, dark or tinted) as the rest.
        /// Null when the icon isn't like that.
        /// </summary>
        static BitmapSource ColourTileGlyph(BitmapSource b)
        {
            try
            {
                var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
                int w = c.PixelWidth, h = c.PixelHeight, stride = w * 4;
                var px = new byte[stride * h];
                c.CopyPixels(px, stride, 0);
                // the background: the colour in the middle of the top and left edges, a little inside
                int m = Math.Max(2, w / 12);
                int i1 = m * stride + (w / 2) * 4, i2 = (h / 2) * stride + m * 4;
                double br = (px[i1 + 2] + px[i2 + 2]) / 2.0, bg = (px[i1 + 1] + px[i2 + 1]) / 2.0, bb = (px[i1] + px[i2]) / 2.0;
                double max = Math.Max(br, Math.Max(bg, bb)), min = Math.Min(br, Math.Min(bg, bb));
                if (max < 60 || (max - min) / max < 0.35) return null;           // not a vivid colour (white, grey, black)
                double dr = 255 - br, dg = 255 - bg, db = 255 - bb, len = dr * dr + dg * dg + db * db;
                if (len < 3000) return null;

                // every pixel must be the background, white, or in between (the drawing's soft edges)
                int opaque = 0, onLine = 0, background = 0, white = 0;
                var amount = new double[w * h];
                for (int i = 0, k = 0; i < px.Length; i += 4, k++)
                {
                    if (px[i + 3] < 128) continue;
                    opaque++;
                    double r = px[i + 2] - br, gg = px[i + 1] - bg, bl = px[i] - bb;
                    double t = Math.Max(0, Math.Min(1, (r * dr + gg * dg + bl * db) / len));
                    double er = r - t * dr, eg = gg - t * dg, eb = bl - t * db;
                    if (er * er + eg * eg + eb * eb < 45 * 45) onLine++;
                    if (t < 0.15) background++; else if (t > 0.85) white++;
                    amount[k] = t;
                }
                if (opaque == 0 || onLine < opaque * 0.9 || background < opaque * 0.45 || white < opaque * 0.03) return null;

                var o = new byte[px.Length];
                for (int i = 0, k = 0; i < px.Length; i += 4, k++)
                {
                    o[i] = (byte)bb; o[i + 1] = (byte)bg; o[i + 2] = (byte)br;
                    o[i + 3] = (byte)(px[i + 3] * amount[k]);
                }
                var res = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, o, stride);
                res.Freeze();
                return res;
            }
            catch { return null; }
        }

        /// <summary>The grey of every dark tile, from top to bottom.</summary>
        const string DarkTop = "#525258", DarkBottom = "#2A2A2E";

        static Brush TileBrush(string tile, Color main)
        {
            Brush b;
            if (tile == "oscuro") b = new LinearGradientBrush(Theme.Col(DarkTop), Theme.Col(DarkBottom), 90);
            else b = new LinearGradientBrush(Theme.Col("#FFFFFF"), Theme.Col("#E2E2E8"), 90);
            b.Freeze();
            return b;
        }

        static Brush TileEdge(string tile) => tile == "oscuro" ? Theme.Fixed("#38FFFFFF") : Theme.Fixed("#1F000000");

        static Color Mix(Color a, Color b, double f) =>
            Color.FromRgb((byte)(a.R + (b.R - a.R) * f), (byte)(a.G + (b.G - a.G) * f), (byte)(a.B + (b.B - a.B) * f));

        /// <summary>
        /// fills: the icon covers its square (corners aside), so it is already an app tile.
        /// main: its strongest colour (the most common vivid hue), for the tinted tiles.
        /// </summary>
        static void Analyse(BitmapSource b, out bool fills, out Color main)
        {
            fills = false; main = Theme.Col("#8E8E93");
            try
            {
                var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
                int w = c.PixelWidth, h = c.PixelHeight, stride = w * 4;
                var px = new byte[stride * h];
                c.CopyPixels(px, stride, 0);
                byte A(int x, int y) => px[y * stride + x * 4 + 3];

                int opaque = 0;
                var sum = new double[12, 4];   // per hue bucket: r, g, b, count
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * stride + x * 4;
                        if (px[i + 3] < 200) continue;
                        opaque++;
                        double r = px[i + 2] / 255.0, gg = px[i + 1] / 255.0, bb = px[i] / 255.0;
                        double max = Math.Max(r, Math.Max(gg, bb)), min = Math.Min(r, Math.Min(gg, bb));
                        if (max < 0.3 || max - min < 0.3 * max) continue;        // greys, whites and blacks don't count
                        double hue = max == r ? (gg - bb) / (max - min) : max == gg ? 2 + (bb - r) / (max - min) : 4 + (r - gg) / (max - min);
                        int k = ((int)Math.Floor((hue + 6) * 2) % 12 + 12) % 12;
                        sum[k, 0] += px[i + 2]; sum[k, 1] += px[i + 1]; sum[k, 2] += px[i]; sum[k, 3]++;
                    }
                int best = -1;
                for (int k = 0; k < 12; k++) if (sum[k, 3] > 0 && (best < 0 || sum[k, 3] > sum[best, 3])) best = k;
                if (best >= 0 && sum[best, 3] > opaque * 0.04)
                    main = Color.FromRgb((byte)(sum[best, 0] / sum[best, 3]), (byte)(sum[best, 1] / sum[best, 3]), (byte)(sum[best, 2] / sum[best, 3]));

                // a square icon: almost all of it opaque and the middle of every edge too (a round icon fails here)
                int m = Math.Max(1, w / 32);
                bool edges = A(w / 2, m) > 200 && A(w / 2, h - 1 - m) > 200 && A(m, h / 2) > 200 && A(w - 1 - m, h / 2) > 200;
                fills = edges && opaque > w * h * 0.86;
            }
            catch { }
        }

        /// <summary>No icon: the first letter of the name on a tile.</summary>
        static ImageSource Letter(string name, string tile)
        {
            string ch = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpper();
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(TileBrush(tile == "claro" ? "claro" : "oscuro", Colors.Gray), new Pen(TileEdge(tile), 1), Squircle));
            var ft = new FormattedText(ch, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                                       new Typeface(Theme.UiFontDisplay, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 46,
                                       tile == "claro" ? Theme.Fixed("#3A3A3C") : Brushes.White, 1.0);
            g.Children.Add(new GeometryDrawing(tile == "claro" ? Theme.Fixed("#3A3A3C") : Brushes.White, null, ft.BuildGeometry(new Point(50 - ft.Width / 2, 50 - ft.Height / 2))));
            var img = new DrawingImage(g);
            img.Freeze();
            return img;
        }

        /// <summary>The "Apps" icon: a squircle with a grid of rounded squares, light with the light tiles and dark otherwise.</summary>
        public static ImageSource Launcher(string tile)
        {
            bool light = tile == "claro";
            var g = new DrawingGroup();
            var bg = TileBrush(light ? "claro" : "oscuro", Colors.White);
            g.Children.Add(new GeometryDrawing(bg, new Pen(TileEdge(light ? "claro" : "oscuro"), 1), Squircle));
            string dot = light ? "#6E6E73" : "#D8D8DC", middle = light ? "#3A3A3C" : "#FFFFFF";
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 3; x++)
                    g.Children.Add(new GeometryDrawing(Theme.Fixed(x == 1 && y == 1 ? middle : dot), null, new RectangleGeometry(new Rect(26 + x * 17, 26 + y * 17, 12, 12), 3.5, 3.5)));
            var img = new DrawingImage(g);
            img.Freeze();
            return img;
        }

        /// <summary>
        /// Windows icons come with different empty borders (some fill the square, others are small in the middle).
        /// Cutting the transparent border makes them all the same size in the Dock, like in macOS.
        /// </summary>
        public static ImageSource Trim(ImageSource src)
        {
            if (!(src is BitmapSource b)) return src;
            try
            {
                var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
                int w = c.PixelWidth, h = c.PixelHeight, stride = w * 4;
                var px = new byte[stride * h];
                c.CopyPixels(px, stride, 0);
                int minX = w, minY = h, maxX = -1, maxY = -1;
                int sMinX = w, sMinY = h, sMaxX = -1, sMaxY = -1;   // the solid part only
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        byte a = px[y * stride + x * 4 + 3];
                        if (a > 24)
                        {
                            if (x < minX) minX = x; if (x > maxX) maxX = x;
                            if (y < minY) minY = y; if (y > maxY) maxY = y;
                        }
                        if (a > 160)
                        {
                            if (x < sMinX) sMinX = x; if (x > sMaxX) sMaxX = x;
                            if (y < sMinY) sMinY = y; if (y > sMaxY) sMaxY = y;
                        }
                    }
                if (maxX < 0) return src;
                // a faint frame around a much smaller solid drawing (Cloudflare WARP: a see-through square
                // outline with a small cloud in the middle): the frame doesn't count, only the drawing
                if (sMaxX >= 0)
                {
                    int all = Math.Max(maxX - minX, maxY - minY) + 1, solid = Math.Max(sMaxX - sMinX, sMaxY - sMinY) + 1;
                    if (solid < all * 0.6)
                    {
                        int pad = Math.Max(1, solid / 24);
                        minX = Math.Max(0, sMinX - pad); minY = Math.Max(0, sMinY - pad);
                        maxX = Math.Min(w - 1, sMaxX + pad); maxY = Math.Min(h - 1, sMaxY + pad);
                    }
                }
                // keep it square and centred, so round icons stay round
                int side = Math.Max(maxX - minX + 1, maxY - minY + 1);
                int cx = (minX + maxX + 1) / 2, cy = (minY + maxY + 1) / 2;
                side = Math.Min(side, Math.Min(w, h));
                int left = Math.Max(0, Math.Min(w - side, cx - side / 2)), top = Math.Max(0, Math.Min(h - side, cy - side / 2));
                if (side >= Math.Min(w, h) - 2) return src;    // already fills the square
                var crop = new CroppedBitmap(c, new Int32Rect(left, top, side, side));
                crop.Freeze();
                return crop;
            }
            catch { return src; }
        }
    }
}
