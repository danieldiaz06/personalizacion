using System;
using System.Windows;
using System.Windows.Media;

namespace MacWin
{
    /// <summary>
    /// Our own vector icons (original designs, inspired by the macOS look; no Apple artwork).
    /// All drawings use a 0..100 coordinate box.
    /// </summary>
    public static class Art
    {
        static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }
        static LinearGradientBrush V(string top, string bottom)
        {
            var g = new LinearGradientBrush(C(top), C(bottom), new Point(0, 0), new Point(0, 1));
            g.Freeze();
            return g;
        }

        static Geometry Squircle(double inset = 4)
        {
            double s = 100 - inset * 2;
            return new RectangleGeometry(new Rect(inset, inset, s, s), s * 0.235, s * 0.235);
        }

        static DrawingImage Img(DrawingGroup g)
        {
            // fixed 0..100 box so every icon scales the same
            g.Children.Insert(0, new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 100, 100))));
            g.Freeze();
            var i = new DrawingImage(g);
            i.Freeze();
            return i;
        }

        static Geometry FolderBack(double x, double y, double w, double h)
        {
            // back plate with tab
            double r = w * 0.06;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                double tabW = w * 0.38, tabH = h * 0.12;
                c.BeginFigure(new Point(x + r, y), true, true);
                c.LineTo(new Point(x + tabW - r, y), true, false);
                c.ArcTo(new Point(x + tabW + r * 0.4, y + tabH * 0.6), new Size(r * 1.4, r * 1.4), 0, false, SweepDirection.Clockwise, true, false);
                c.LineTo(new Point(x + tabW + r * 1.2, y + tabH), true, false);
                c.LineTo(new Point(x + w - r, y + tabH), true, false);
                c.ArcTo(new Point(x + w, y + tabH + r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                c.LineTo(new Point(x + w, y + h - r), true, false);
                c.ArcTo(new Point(x + w - r, y + h), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                c.LineTo(new Point(x + r, y + h), true, false);
                c.ArcTo(new Point(x, y + h - r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                c.LineTo(new Point(x, y + r), true, false);
                c.ArcTo(new Point(x + r, y), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }

        /// <summary>Light-blue folder, like the ones in the Finder sidebar/list.</summary>
        public static DrawingImage Folder()
        {
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(V("#5FB4F5", "#3D9BE9"), null, FolderBack(6, 14, 88, 72)));
            g.Children.Add(new GeometryDrawing(V("#8FD0FF", "#62B6F7"), null, new RectangleGeometry(new Rect(6, 30, 88, 56), 5, 5)));
            g.Children.Add(new GeometryDrawing(B("#40FFFFFF"), null, new RectangleGeometry(new Rect(6, 30, 88, 1.6))));
            return Img(g);
        }

        static Color Shade(Color c, double t)
        {
            // t > 0 lightens towards white, t < 0 darkens towards black
            Color to = t >= 0 ? Colors.White : Colors.Black;
            double a = Math.Abs(t);
            return Color.FromRgb((byte)(c.R + (to.R - c.R) * a), (byte)(c.G + (to.G - c.G) * a), (byte)(c.B + (to.B - c.B) * a));
        }

        static LinearGradientBrush V(Color top, Color bottom)
        {
            var g = new LinearGradientBrush(top, bottom, new Point(0, 0), new Point(0, 1));
            g.Freeze();
            return g;
        }

        /// <summary>The same folder shape in any color (folder colors chosen by the user).</summary>
        public static DrawingImage Folder(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return Folder();
            Color c = C(hex);
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(V(Shade(c, -0.06), Shade(c, -0.22)), null, FolderBack(6, 14, 88, 72)));
            g.Children.Add(new GeometryDrawing(V(Shade(c, 0.28), Shade(c, 0.02)), null, new RectangleGeometry(new Rect(6, 30, 88, 56), 5, 5)));
            g.Children.Add(new GeometryDrawing(B("#40FFFFFF"), null, new RectangleGeometry(new Rect(6, 30, 88, 1.6))));
            return Img(g);
        }

        public static DrawingImage FinderApp()
        {
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(V("#6CCBFF", "#1172E8"), null, Squircle()));
            g.Children.Add(new GeometryDrawing(B("#22FFFFFF"), null, new RectangleGeometry(new Rect(4, 4, 92, 46), 21, 21)));
            // white folder
            g.Children.Add(new GeometryDrawing(B("#E6F3FF"), null, FolderBack(20, 26, 60, 48)));
            g.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(20, 37, 60, 37), 4, 4)));
            // little magnifier
            var pen = new Pen(B("#1E7FEA"), 4.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            g.Children.Add(new GeometryDrawing(null, pen, new EllipseGeometry(new Point(47, 54), 8.5, 8.5)));
            g.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(53.5, 60.5), new Point(60, 67))));
            return Img(g);
        }

        public static DrawingImage LaunchpadApp()
        {
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(V("#F4F4F6", "#CFCFD6"), null, Squircle()));
            string[] colors = { "#FF5F57", "#FFBD2E", "#28C840", "#0A84FF", "#BF5AF2", "#FF9F0A", "#64D2FF", "#FF375F", "#30D158" };
            for (int i = 0; i < 9; i++)
            {
                double x = 24 + (i % 3) * 19, y = 24 + (i / 3) * 19;
                g.Children.Add(new GeometryDrawing(B(colors[i]), null, new RectangleGeometry(new Rect(x, y, 14, 14), 4, 4)));
            }
            return Img(g);
        }

        static DrawingImage trashFull, trashEmpty;
        public static DrawingImage TrashApp(bool full)
        {
            if (full) return trashFull ?? (trashFull = DrawTrash(true));
            return trashEmpty ?? (trashEmpty = DrawTrash(false));
        }

        static DrawingImage DrawTrash(bool full)
        {
            var g = new DrawingGroup();
            // bin body (slightly tapered)
            var body = new StreamGeometry();
            using (var c = body.Open())
            {
                c.BeginFigure(new Point(20, 24), true, true);
                c.LineTo(new Point(80, 24), true, false);
                c.LineTo(new Point(75, 90), true, false);
                c.QuadraticBezierTo(new Point(74.5, 95), new Point(69, 95), true, false);
                c.LineTo(new Point(31, 95), true, false);
                c.QuadraticBezierTo(new Point(25.5, 95), new Point(25, 90), true, false);
            }
            body.Freeze();
            if (full)
            {
                g.Children.Add(new GeometryDrawing(B("#F2F2F2"), new Pen(B("#B0B0B0"), 0.8), new RectangleGeometry(new Rect(28, 8, 26, 30), 2, 2) { Transform = new RotateTransform(-14, 41, 23) }));
                g.Children.Add(new GeometryDrawing(B("#FAFAFA"), new Pen(B("#B0B0B0"), 0.8), new RectangleGeometry(new Rect(44, 6, 28, 30), 2, 2) { Transform = new RotateTransform(10, 58, 21) }));
                g.Children.Add(new GeometryDrawing(B("#E8E8E8"), new Pen(B("#A8A8A8"), 0.8), new EllipseGeometry(new Point(50, 19), 13, 7)));
            }
            g.Children.Add(new GeometryDrawing(V("#D0D6DCE2", "#D09AA4AE"), new Pen(B("#E0FFFFFF"), 1.2), body));
            // rim
            g.Children.Add(new GeometryDrawing(V("#F7F9FB", "#C9D0D6"), new Pen(B("#90A0AA"), 0.8), new RectangleGeometry(new Rect(17, 20, 66, 7), 3.5, 3.5)));
            // ribs
            var rib = new Pen(B("#70FFFFFF"), 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            for (int i = 0; i < 5; i++)
            {
                double xt = 30 + i * 10, xb = 33 + i * 8.5;
                g.Children.Add(new GeometryDrawing(null, rib, new LineGeometry(new Point(xt, 33), new Point(xb, 88))));
            }
            return Img(g);
        }

        /// <summary>The top-bar logo: a 2x2 grid of soft tiles.</summary>
        public static DrawingImage Logo(Brush fill)
        {
            var g = new DrawingGroup();
            for (int i = 0; i < 4; i++)
            {
                double x = 12 + (i % 2) * 40, y = 12 + (i / 2) * 40;
                g.Children.Add(new GeometryDrawing(fill, null, new RectangleGeometry(new Rect(x, y, 35, 35), 9, 9)));
            }
            return Img(g);
        }

        public static DrawingImage AppLogo()
        {
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(V("#3A3A3C", "#1C1C1E"), null, Squircle()));
            string[] colors = { "#FF5F57", "#FFBD2E", "#28C840", "#0A84FF" };
            for (int i = 0; i < 4; i++)
            {
                double x = 25 + (i % 2) * 26, y = 25 + (i / 2) * 26;
                g.Children.Add(new GeometryDrawing(B(colors[i]), null, new RectangleGeometry(new Rect(x, y, 22, 22), 6, 6)));
            }
            return Img(g);
        }

        public static DrawingImage GenericApp()
        {
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(V("#8E8E93", "#5A5A5F"), null, Squircle(8)));
            g.Children.Add(new GeometryDrawing(B("#DDFFFFFF"), null, new RectangleGeometry(new Rect(30, 32, 40, 36), 5, 5)));
            return Img(g);
        }

        public static DrawingImage Drive()
        {
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(V("#E9E9EE", "#B9B9C0"), new Pen(B("#8A8A90"), 1), new RectangleGeometry(new Rect(8, 30, 84, 40), 7, 7)));
            g.Children.Add(new GeometryDrawing(B("#30D158"), null, new EllipseGeometry(new Point(80, 58), 3, 3)));
            g.Children.Add(new GeometryDrawing(B("#9A9AA0"), null, new RectangleGeometry(new Rect(16, 56, 36, 3), 1.5, 1.5)));
            return Img(g);
        }
    }
}
