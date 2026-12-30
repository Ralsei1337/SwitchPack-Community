using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SwitchPack
{
    static class StationArt
    {
        // One height field for both polarities and all cover sizes. The zero border
        // closes every contour off the page, including those cropped by the cover.
        const int Columns = 121, Rows = 129, Pitch = 8;
        static readonly StreamGeometry MinorContours = new StreamGeometry();
        static readonly StreamGeometry IndexContours = new StreamGeometry();
        internal static readonly Geometry TerrainRings; // Single-pen view used by ThemeDesign.

        static StationArt()
        {
            var heights = new float[Columns * Rows];
            var visited = new int[heights.Length];
            var loop = new List<Point>(384);
            float peak = 0;
            for (int y = 1; y < Rows - 1; ++y)
                for (int x = 1; x < Columns - 1; ++x)
                {
                    int i = y * Columns + x;
                    heights[i] = (float)Elevation(GridPoint(i));
                    peak = Math.Max(peak, heights[i]);
                }

            using (var fine = MinorContours.Open())
            using (var bold = IndexContours.Open())
                for (int level = 1; level <= peak; ++level)
                {
                    var target = level % 4 == 0 ? bold : fine;
                    // Every closed loop has at least one rising horizontal edge.
                    for (int i = Columns; i < heights.Length - Columns; ++i)
                        if (heights[i] < level && heights[i + 1] >= level && visited[i] != level)
                            TraceContour(target, heights, visited, loop, i, level);
                }

            var plate = new GeometryGroup();
            plate.Children.Add(MinorContours);
            plate.Children.Add(IndexContours);
            plate.Freeze(); // Recursively freezes both shared StreamGeometry instances.
            TerrainRings = plate;
        }

        static Point GridPoint(int i)
        {
            return new Point((i % Columns - Columns / 2) * Pitch, (i / Columns - Rows / 2) * Pitch);
        }

        // Fixed lattice gradients: no random state or texture tables.
        static double Gradient(int i, int j, double x, double y)
        {
            unchecked
            {
                uint hash = (uint)(i * 12583 ^ j * 46271);
                hash = (hash ^ (hash >> 11)) * 28429u;
                hash ^= hash >> 16;
                return ((hash & 1) == 0 ? x : -x) + ((hash & 2) == 0 ? y : -y);
            }
        }

        static double Noise(double x, double y)
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
            x -= i; y -= j;
            double u = x * x * (3 - 2 * x), v = y * y * (3 - 2 * y);
            double a = Gradient(i, j, x, y) * (1 - u) + Gradient(i + 1, j, x - 1, y) * u;
            double b = Gradient(i, j + 1, x, y - 1) * (1 - u) + Gradient(i + 1, j + 1, x - 1, y - 1) * u;
            return a * (1 - v) + b * v;
        }

        static double Hill(double x, double y) { return Math.Exp(-x * x - y * y); }

        static double Elevation(Point point)
        {
            // Broad folds, then shorter lateral faults. Two staggered ranges leave
            // a quiet diagonal through the subject, with passes between summits.
            double x = point.X, y = point.Y;
            double a = x + 52 * Noise(x / 170 + 8.35, y / 170);
            double b = y + 50 * Noise(x / 170, y / 170 - 4.27);
            double p = a + 22 * Noise(a / 71 + 1.8, b / 71 - 7);
            double q = b + 18 * Noise(a / 71, b / 71 + 1.6);
            double u = .8 * p - .6 * q, v = .6 * p + .8 * q;
            double mass = 8 * Hill((u + 12) / 250, (v + 244) / 118)
                + 8 * Hill((u + 128) / 94, (v + 215) / 79) + 7 * Hill((u - 85) / 74, (v + 280) / 83)
                + 4 * Hill((u + 224) / 134, (v + 128) / 68) + 7.6 * Hill((u - 16) / 234, (v - 246) / 131)
                + 7.3 * Hill((u - 155) / 140, (v - 165) / 70) + 8.6 * Hill((u + 64) / 103, (v - 245) / 118)
                + 4 * Hill((u + 160) / 92, (v - 288) / 65);

            // Rotate and double the frequency at each octave; taper scree in the valley.
            double r = p / 122 + .5, s = q / 122, gain = 2.6, relief = 0;
            for (int octave = 0; octave < 5; ++octave)
            {
                double n = Noise(r, s);
                relief += gain * (.21 - Math.Abs(n - .03) + .52 * n);
                gain *= .56;
                double next = 1.6 * r + 1.2 * s;
                s = 1.6 * s - 1.2 * r;
                r = next;
            }
            return mass + relief * Math.Min(1, mass / 4) - 1; // Leave the lowest band unprinted.
        }

        // Marching squares, following the oriented low -> high edge instead of
        // emitting separate line segments and then matching their endpoints.
        static void TraceContour(StreamGeometryContext draw, float[] heights, int[] visited,
            List<Point> loop, int start, int level)
        {
            loop.Clear();
            int low = start, high = start + 1;
            do
            {
                int edge = high - low;
                if (edge == 1) visited[low] = level;
                double drop = level - heights[low], rise = heights[high] - level;
                Point a = GridPoint(low);
                loop.Add(a + (GridPoint(high) - a) * (drop / (drop + rise)));

                int step = Math.Abs(edge) == 1 ? edge * Columns : -edge / Columns;
                int left = low + step, right = high + step;
                double l = heights[left] - level, r = heights[right] - level;
                if (l >= 0 && r < 0)
                {
                    // In a saddle the bilinear determinant selects the connected pair.
                    if (l * rise >= -r * drop) high = left;
                    else low = right;
                }
                else if (l >= 0) high = left;
                else if (r < 0) low = right;
                else { low = left; high = right; }
            } while (low != start || high != start + 1);

            if (loop.Count < 6) return; // Suppress single-sample flecks.
            Point last = loop[loop.Count - 1];
            draw.BeginFigure(last + (loop[0] - last) * .5, false, true);
            for (int i = 0; i < loop.Count; ++i)
            {
                Point p = loop[i], next = loop[(i + 1) % loop.Count];
                draw.QuadraticBezierTo(p, p + (next - p) * .5, true, true);
            }
        }

        internal static void DrawTerrain(DrawingContext dc, Rect area, Color ink, bool light)
        {
            // Crop extreme aspect ratios rather than stretching the ridges flat.
            double sx = Math.Max(area.Width / 600, area.Height / 880);
            double sy = Math.Max(area.Height / 680, area.Width / 780);
            double unit = 2 / (sx + sy);
            dc.PushTransform(new MatrixTransform(sx, 0, 0, sy, area.Width / 2, area.Height / 2));
            dc.DrawGeometry(null, new Pen(ThemeDesign.Tint(ink, light ? .09 : .075), .88 * unit), MinorContours);
            dc.DrawGeometry(null, new Pen(ThemeDesign.Tint(ink, light ? .14 : .125), 1.42 * unit), IndexContours);
            dc.Pop();
        }

        static readonly Brush Magenta = ThemeDesign.Tint(ThemeDesign.Hex("FF00F0"), 1);
        static readonly Brush Signal = ThemeDesign.Tint(ThemeDesign.Hex("FFFA00"), 1);
        static readonly Brush Mint = ThemeDesign.Tint(ThemeDesign.Hex("00FFA2"), 1);

        internal static void DrawRegistration(DrawingContext dc, Rect area, Color ink, bool left)
        {
            // Keep the print mark at the outside edge, clear of the inner fade.
            double origin = left ? 28 : area.Width - 28, direction = left ? 1 : -1;
            var tick = new Pen(ThemeDesign.Tint(ink, .42), 1);
            dc.DrawLine(tick, new Point(origin - 6, 56.5), new Point(origin + 7, 56.5));
            dc.DrawLine(tick, new Point(origin + .5, 50), new Point(origin + .5, 63));
            for (int i = 0; 100 + 12 * i < area.Height - 132; ++i)
            {
                double y = 100.5 + 12 * i;
                dc.DrawLine(tick, new Point(origin - 5 * direction, y), new Point(origin + (i % 5 == 0 ? 10 : 2) * direction, y));
            }
            const double unit = 10;
            double x = left ? origin + 16 : origin - 16 - 6 * unit;
            dc.DrawRectangle(Magenta, null, new Rect(x, 55, unit, 3));
            dc.DrawRectangle(Signal, null, new Rect(x + unit, 55, unit, 3));
            dc.DrawRectangle(Mint, null, new Rect(x + 2 * unit, 55, 4 * unit, 3));
        }

        // The exploded view is independent of the theme. Don't build it on the
        // illustration path, or reparse its outlines when the gallery resizes.
        static readonly Lazy<DrawingGroup> Handheld = new Lazy<DrawingGroup>(MakeHandheld);

        internal static void DrawHardware(DrawingContext dc, Rect area)
        {
            double scale = Math.Min(area.Width / 625, area.Height / 523);
            dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, area.Width * .5, area.Height * .45));
            dc.DrawDrawing(Handheld.Value);
            dc.Pop();
        }

        static DrawingGroup MakeHandheld()
        {
            var drawing = new DrawingGroup();
            var dark = ThemeDesign.Tint(ThemeDesign.Hex("202020"), 1);
            var metal = new LinearGradientBrush(ThemeDesign.Hex("C7C7C7"), ThemeDesign.Hex("858585"), 90);
            var shell = new LinearGradientBrush(Colors.White, ThemeDesign.Hex("D7D7D7"), 78);
            var key = new LinearGradientBrush(ThemeDesign.Hex("505050"), ThemeDesign.Hex("222222"), 90);
            var edge = new Pen(dark, 2);
            var rim = new Pen(ThemeDesign.Tint(Colors.White, .42), 1);
            var guide = new Pen(ThemeDesign.Tint(ThemeDesign.Hex("828282"), .85), 1) { DashStyle = DashStyles.Dash };
            var casing = Geometry.Parse("M183,-100 H217 Q268,-100 268,-51 V58 Q268,100 217,100 H183 Z");
            var pads = new[] { new Point(-15, 0), new Point(15, 0), new Point(0, 15), new Point(0, -15) };
            using (var dc = drawing.Open())
            {
                dc.PushTransform(new RotateTransform(-17));
                dc.PushTransform(new SkewTransform(8, 0));
                var shade = new RadialGradientBrush(Color.FromArgb(72, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));
                dc.DrawEllipse(shade, null, new Point(0, 36), 306, 146);
                foreach (double y in new[] { -82, 82 }) dc.DrawLine(guide, new Point(-300, y), new Point(300, y));

                for (int i = 3; i > 0; --i)
                    dc.DrawRoundedRectangle(metal, edge, new Rect(-158, -100 + 5.6 * i, 316, 200), 11, 11);
                dc.DrawRoundedRectangle(dark, edge, new Rect(-158, -100, 316, 200), 11, 11);
                dc.DrawRoundedRectangle(null, rim, new Rect(-156, -98, 312, 196), 9, 9);
                var glass = new LinearGradientBrush(ThemeDesign.Hex("4A4A4A"), ThemeDesign.Hex("161616"), 34);
                glass.GradientStops.Add(new GradientStop(ThemeDesign.Hex("3D3D3D"), .33));
                glass.GradientStops.Add(new GradientStop(ThemeDesign.Hex("303030"), .33));
                dc.DrawRoundedRectangle(glass, rim, new Rect(-143, -85, 286, 170), 4, 4);
                dc.DrawGeometry(Signal, null, Geometry.Parse("M-47,-29 H15 V-42 L50,-20 15,2 V-11 H-56 Z"));
                dc.DrawGeometry(Brushes.White, null, Geometry.Parse("M47,29 H-15 V42 L-50,20 -15,-2 V11 H56 Z"));

                for (int dir = -1; dir <= 1; dir += 2)
                {
                    dc.PushTransform(new ScaleTransform(dir, 1));
                    dc.PushTransform(new TranslateTransform(0, 14));
                    dc.DrawGeometry(metal, edge, casing);
                    dc.Pop();
                    dc.DrawGeometry(shell, edge, casing);
                    dc.DrawRectangle(dark, null, new Rect(182, -91, 5, 182));
                    dc.DrawRectangle(metal, null, new Rect(187, -91, 2, 182));
                    dc.DrawRectangle(dark, null, new Rect(201, -84, 15, 4));
                    var stick = new Point(224, -39 * dir - 4);
                    dc.DrawEllipse(dark, null, new Point(224, -39 * dir), 25, 25);
                    dc.DrawEllipse(key, rim, stick, 20, 19);
                    dc.DrawEllipse(null, edge, stick, 15, 14);
                    foreach (Point p in pads)
                    {
                        double x = 224 + p.X, y = 39 * dir + p.Y;
                        dc.DrawEllipse(dark, null, new Point(x, y + 2), 8, 8);
                        dc.DrawEllipse(key, edge, new Point(x, y), 7, 7);
                    }
                    dc.Pop();
                }
                dc.Pop(); dc.Pop();
            }
            drawing.Freeze();
            return drawing;
        }
    }

    partial class Shell
    {
        static double StationLane(double width)
        {
            return width < 855 ? 0 : Math.Max(0, Math.Min(width * .477, width - 524));
        }

        // The editor and the hub use the same two immutable planes. Keep only the
        // current plate: never retain an HD image per gallery entry or per zoom step.
        sealed class StationPlate
        {
            internal Brush Back, Front;
            internal ThemeDesign Design;
            internal Size Size;
            internal bool Day, Left;
            internal int Zoom, X, Y, Opacity;
            internal System.Windows.Media.Imaging.BitmapSource Source;
            internal Vector Travel;
        }
        StationPlate stationPlate;

        Brush StationImage(double width, double height)
        {
            var plate = ComposeStation(width, height);
            depth.Atlas.Fill = plate.Back;
            var image = plate.Source;
            bool illustration = image != null && theme.Picture == null;
            Text("CoverLabel", image != null ? "THEME   /   " + theme.Style.ToString("00") : "SWITCHPACK   /   FIELD KIT");
            Text("CoverTitle", illustration ? Design.Palette : Decorated ? Design.Title : "整备终端");
            string source = theme.Style == 5 ? "KEI" : theme.Style == 6 ? "Vsinger" : "ZipZipPipe";
            Text("CoverDetail", illustration ? Design.Title + "    /    ILLUST.  " + source : image != null ? "本地图片    /    主题工坊" : "NS 维护工具箱    /    COMMUNITY");
            if (illustration && Design.IsOperator)
            {
                int index = theme.Style - ThemeProfile.FirstOperator + 1;
                Text("CoverLabel", "OP. " + index.ToString("00") + "   /   " + Design.Code);
                Text("CoverTitle", Design.Title);
                Text("CoverDetail", Design.Palette + "    /    明日方舟：终末地");
            }
            return plate.Front;
        }

        Brush StationMap(Rect area, Color paper, bool hasImage)
        {
            var ink = ((SolidColorBrush)ColorOf("Ink")).Color;
            var baseTone = ThemeDesign.Mix(paper, ink, .125);
            if (Decorated) baseTone = ThemeDesign.Mix(baseTone, Design.Sky, hasImage ? .045 : .18);
            double width = area.Width, height = area.Height;
            var map = new DrawingGroup();
            var bleed = Rect.Inflate(area, MouseDepth.Bleed, MouseDepth.Bleed);
            using (var dc = map.Open())
            {
                dc.DrawRectangle(new LinearGradientBrush(baseTone, paper, 57), null, bleed);
                StationArt.DrawTerrain(dc, area, ink, theme.Light);
                var ghost = new FormattedText("SP", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Arial"), FontStyles.Italic, FontWeights.Bold, FontStretches.Normal),
                    width * .63, ThemeDesign.Tint(Colors.White, theme.Light ? .38 : .05), 1.0);
                dc.DrawText(ghost, new Point(-width * .04, height * .07));
                StationArt.DrawRegistration(dc, area, ink, theme.Left);
            }
            return MouseDepth.Plate(map, bleed);
        }

        StationPlate ComposeStation(double width, double height)
        {
            var area = new Rect(0, 0, width, height);
            var image = wallpaperFilter.Filter(Original, theme.Brightness, theme.Saturation);
            var paper = ((SolidColorBrush)ColorOf("Canvas")).Color;
            var plate = stationPlate;
            if (plate == null || plate.Design != Design || plate.Size != area.Size || plate.Day != theme.Light ||
                plate.Left != theme.Left || (plate.Source == null) != (image == null))
            {
                plate = new StationPlate { Design = Design, Day = theme.Light, Left = theme.Left, Size = area.Size,
                    Back = StationMap(area, paper, image != null) };
            }
            else if (plate.Source == image && plate.Zoom == theme.Zoom && plate.X == theme.PanX &&
                plate.Y == theme.PanY && plate.Opacity == theme.Opacity) return plate;

            var group = new DrawingGroup();
            var pan = new Vector();
            using (var dc = group.Open())
            {
                dc.PushClip(new RectangleGeometry(area));
                if (image == null) StationArt.DrawHardware(dc, area);
                else
                {
                    dc.PushOpacity(theme.Opacity / 100.0);
                    Rect dest;
                    if (Design.IsOperator)
                    {
                        dest = Design.OperatorFrame(area.Size, image, theme, width * .495, width, true, out pan);
                    }
                    else if (theme.Picture != null)
                    {
                        dest = WallpaperEdit.Frame(area.Size, image, theme, width / 2, width, out pan);
                    }
                    else
                    {
                        double h = Math.Min(height * 2.02, width * 1.26 * image.PixelHeight / image.PixelWidth) * theme.Zoom / 100;
                        double w = h * image.PixelWidth / image.PixelHeight;
                        pan = new Vector(width * 100 / 210, height * 100 / 150);
                        dest = new Rect((width - w) / 2 + pan.X * theme.PanX / 100,
                            height * .02 + pan.Y * theme.PanY / 100 - h * (theme.Style == 6 ? .04 : 0), w, h);
                    }
                    dc.DrawImage(image, dest);
                    dc.Pop();
                }
                var fade = new LinearGradientBrush(Color.FromArgb(0, paper.R, paper.G, paper.B), paper, theme.Left ? 0 : 180);
                dc.DrawRectangle(fade, null, new Rect(theme.Left ? width * .88 : 0, 0, width * .12, height));
                dc.Pop();
            }
            plate.Front = MouseDepth.Plate(group, area);
            plate.Source = image;
            plate.Zoom = theme.Zoom;
            plate.X = theme.PanX;
            plate.Y = theme.PanY;
            plate.Opacity = theme.Opacity;
            plate.Travel = pan;
            stationPlate = plate;
            return plate;
        }
    }
}
