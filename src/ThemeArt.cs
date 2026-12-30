using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchPack
{
    // Each palette is usable without any third-party illustrations. Only built-in local filenames are read.
    sealed class ThemeDesign
    {
        internal readonly string Id, Title, Palette;
        internal readonly Color Sky, Glow, Accent, Deep;
        internal readonly BitmapSource Art;
        readonly double focus;
        internal readonly string Code;
        internal readonly double FaceX, FaceY;
        internal bool IsOperator { get { return Code != null; } }
        internal bool Installed { get { return IsOperator ? portrait != null : Art != null; } }
        readonly BitmapSource portrait;

        // Never decode an entire gallery of print-sized originals during startup.
        // Only fixed asset IDs defined below are accepted, never profile-provided paths.
        ThemeDesign(string id, string title, string code, string palette, Color color, double x, double y)
        {
            Id = id; Title = title; Code = code; Palette = palette; FaceX = x; FaceY = y;
            Accent = color;
            Glow = Mix(color, Colors.White, .21);
            Sky = Mix(color, Hex("181C24"), .66);
            Deep = Mix(color, Hex("111720"), .52);
            try
            {
                if (File.Exists(Safe.FixedPath(StillPath(".png")))) portrait = WallpaperImage.Open(StillPath("-card.png"), false).Source;
            }
            catch (Exception) { /* An optional card must not prevent startup. */ }
        }

        static ThemeDesign Operator(string id, string name, string code, string palette, string swatch, double x, double y)
        {
            return new ThemeDesign(id, name, code, palette, Hex(swatch), x, y);
        }

        string StillPath(string suffix)
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "themes", "operators", Id + suffix);
        }

        internal BitmapSource OpenStill()
        {
            if (!IsOperator || !Installed) return Art;
            try { return WallpaperImage.Open(StillPath(".png"), false).Source; }
            catch (Exception) { return null; }
        }

        internal ThemeDesign(string id, string title, string palette, string sky, string glow,
            string accent, string deep, double focus)
        {
            Id = id;
            Palette = palette;
            Sky = Hex(sky);
            Glow = Hex(glow);
            Accent = Hex(accent);
            Deep = Hex(deep);
            this.focus = focus;
            if (id != null)
            {
                try
                {
                    var file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "themes", id + ".png");
                    Art = WallpaperImage.Open(file, false).Source;
                }
                catch (Exception) { /* Missing or invalid optional artwork: keep the palette, not a broken image. */ }
            }
            Title = Art == null && id != null ? palette : title;
        }

        ThemeDesign(Color sample)
        {
            Title = "我的壁纸";
            Palette = "自动取色";
            Glow = sample;
            Sky = Mix(sample, Hex("142443"), .60);
            Accent = Mix(sample, Colors.White, .68);
            Deep = Mix(sample, Hex("091833"), .66);
        }

        internal static ThemeDesign FromWallpaper(BitmapSource source)
        {
            return new ThemeDesign(WallpaperEdit.Swatch(source));
        }

        internal static ThemeDesign[] Collection()
        {
            return new[] {
                new ThemeDesign(null, "经典纯色", "经典纯色", "344467", "5785DA", "78B6FF", "155FCA", .5),
                new ThemeDesign("deepseek", "DeepSeek 大肥鱼", "深海鲸落", "252262", "468CFA", "86CDFF", "1458B6", .51),
                new ThemeDesign("gpt", "GPT 龙娘", "月白龙鳞", "453576", "AE9BDD", "CEBBFF", "6947B5", .49),
                new ThemeDesign("gemini", "Gemini 猫娘", "双子星云", "282577", "C25ED7", "F1ACFF", "943598", .5),
                new ThemeDesign("claude", "Claude 花娘", "秋日书简", "773545", "EF925A", "FFBF94", "A7421A", .54),
                new ThemeDesign("miku", "初音未来", "青绿声波", "0D4965", "14C9BD", "61F5E2", "006E6A", .47),
                new ThemeDesign("tianyi", "洛天依", "天青流光", "235278", "7BC5E5", "98E5FF", "126093", .41),
                new ThemeDesign(null, "我的壁纸", "自定义", "23345F", "546AAF", "95C7FF", "1655AC", .5),
                Operator("chen", "陈千语", "CHEN QIANYU", "碧海剑心", "5ACAE9", 0.5502, 0.3617),
                Operator("perlica", "佩丽卡", "PERLICA", "极昼航线", "98CAFF", 0.5595, 0.3832),
                Operator("laevatain", "莱万汀", "LAEVATAIN", "熔火余光", "FA694C", 0.4539, 0.2992),
                Operator("yvonne", "伊冯", "YVONNE", "霓虹假日", "F889C9", 0.5029, 0.4203),
                Operator("zhuangfy", "庄方宜", "ZHUANG FANGYI", "青岚入画", "4CD5B8", 0.4501, 0.3504),
                Operator("tangtang", "汤汤", "TANGTANG", "晴空逐浪", "FFAE48", 0.5084, 0.3878),
                Operator("rossi", "洛茜", "ROSSI", "赤狼信标", "EF5C6B", 0.5194, 0.3691),
                Operator("gilberta", "洁尔佩塔", "GILBERTA", "风语回声", "FD9B52", 0.4425, 0.3414),
                Operator("ardelia", "艾尔黛拉", "ARDELIA", "绒云漫游", "FAA2CB", 0.5003, 0.3489),
                Operator("lastrite", "别礼", "LAST RITE", "霜蓝祷告", "71B1FA", 0.4904, 0.3831),
                Operator("lifeng", "黎风", "LIFENG", "丹砂凌峰", "E34C46", 0.4928, 0.3974),
                Operator("wulfgard", "狼卫", "WULFGARD", "暗夜巡猎", "C55768", 0.4874, 0.2219),
                Operator("ember", "余烬", "EMBER", "烬火铁卫", "D86150", 0.5292, 0.3558),
                Operator("arclight", "弧光", "ARCLIGHT", "荒原逐电", "77C1EF", 0.5045, 0.2026),
                Operator("avywenna", "艾维文娜", "AVYWENNA", "绿洲回路", "6BD3CC", 0.5587, 0.3648),
                Operator("pogranichnik", "骏卫", "POGRANICHNIK", "金色誓约", "FFCC67", 0.4498, 0.2854),
                Operator("snowshine", "昼雪", "SNOWSHINE", "雪线以北", "9DC6FB", 0.4554, 0.2526),
                Operator("warfarin", "华法琳", "WARFARIN", "绯夜华幕", "FF614A", 0.5042, 0.3524),
                Operator("endministrator1", "管理员 · 女", "ENDMINISTRATOR", "黑曜终端", "FFF33F", 0.5203, 0.3408),
                Operator("endministrator2", "管理员 · 男", "ENDMINISTRATOR", "云端序列", "ECCA3E", 0.4556, 0.3082),
                Operator("xaihi", "赛希", "XAIHI", "深海微光", "67E4E0", 0.4407, 0.3552),
                Operator("liino", "梨诺", "LIINO", "紫晶脉冲", "AC9BFA", 0.6601, 0.3507),
                Operator("sweetpie", "小刻", "KAY", "向阳而行", "FEC94F", 0.4444, 0.3318),
                Operator("dapan", "大潘", "DA PAN", "竹影青山", "81CCAD", 0.5194, 0.3086)
            };
        }

        internal static Color Hex(string color) { return (Color)ColorConverter.ConvertFromString("#" + color); }

        internal static Color Mix(Color a, Color b, double amount)
        {
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * amount), (byte)(a.G + (b.G - a.G) * amount),
                (byte)(a.B + (b.B - a.B) * amount));
        }

        internal static SolidColorBrush Tint(Color color, double opacity)
        {
            var brush = new SolidColorBrush(color) { Opacity = opacity };
            brush.Freeze();
            return brush;
        }

        static void Halo(DrawingContext dc, Point center, double radius, Color color, double opacity)
        {
            var light = new RadialGradientBrush(color, Color.FromArgb(0, color.R, color.G, color.B)) { Opacity = opacity };
            dc.DrawEllipse(light, null, center, radius, radius);
        }

        void SkyDrawing(DrawingContext dc, Rect area, double axis, bool light, bool small)
        {
            double w = area.Width, h = area.Height;
            var dark = Hex("171717");
            if (!small)
            {
                // Keep the colour of each theme in the stock, away from the work sheet.
                var stock = light ? Hex("E8E8E8") : Hex("262626");
                var backdrop = Mix(stock, light ? Glow : Sky, .16);
                var strokes = new Pen(Tint(light ? Colors.Black : Colors.White, .095), .8);
                dc.DrawRectangle(new LinearGradientBrush(backdrop, stock, 54), null, area);
                dc.PushTransform(new TranslateTransform(axis - 150, h * .28));
                dc.DrawGeometry(null, strokes, StationArt.TerrainRings);
                dc.Pop();
                dc.PushTransform(new TranslateTransform(axis + 186, h * 1.04));
                dc.DrawGeometry(null, strokes, StationArt.TerrainRings);
                dc.Pop();
                return;
            }
            var sky = new LinearGradientBrush(Mix(Sky, dark, .25), dark, 62);
            dc.DrawRectangle(sky, null, area);
            Halo(dc, new Point(axis, h * .35), h * .76, Glow, 1);
            // Fine concentric orbits and a fixed star map. These are drawn only on a resize or palette change.
            var center = new Point(axis, h * .386);
            double unit = h * .57;
            var stroke = Tint(Colors.White, .38);
            foreach (double scale in new[] { .83, 1, 1.05 })
                dc.DrawEllipse(null, new Pen(stroke, .8), center, unit * scale, unit * scale);
            dc.DrawEllipse(Tint(Colors.White, .12), null, center, unit * .81, unit * .81);
            var random = new Random(54);
            for (int i = 0; i < 24; ++i)
            {
                double x = random.NextDouble() * w, y = random.NextDouble() * h;
                double r = .45 + random.NextDouble() * 1.48;
                dc.DrawEllipse(stroke, null, new Point(x, y), r, r);
                if (i % 9 == 0)
                {
                    var pen = new Pen(Tint(Colors.White, .82), .95);
                    dc.DrawLine(pen, new Point(x - 3.5, y), new Point(x + 3.5, y));
                    dc.DrawLine(pen, new Point(x, y - 4.5), new Point(x, y + 4.5));
                }
            }
        }

        internal Brush Poster()
        {
            var group = new DrawingGroup();
            var rect = new Rect(0, 0, 160, 146);
            using (var dc = group.Open())
            {
                dc.PushClip(new RectangleGeometry(rect, 2, 2));
                SkyDrawing(dc, rect, 80, false, true);
                if (portrait != null) dc.DrawImage(portrait, new Rect(0, 0, 160, 160));
                else if (Art != null)
                {
                    const double height = 358;
                    double width = height * Art.PixelWidth / Art.PixelHeight;
                    dc.DrawImage(Art, new Rect(80 - focus * width, Id == "tianyi" ? -15 : 0, width, height));
                }
                dc.Pop();
            }
            var result = new DrawingBrush(group) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
            result.Freeze();
            return result;
        }

        // Keep the face clear of the caption. One placement rule shared by the poster and the editor.
        internal Rect OperatorFrame(Size size, BitmapSource source, ThemeProfile profile, double axis, double lane, bool cover, out Vector travel)
        {
            return OperatorFrame(size, source.PixelWidth, source.PixelHeight, profile, axis, lane, cover, out travel);
        }

        internal Rect OperatorFrame(Size size, int pixelsX, int pixelsY, ThemeProfile profile, double axis, double lane, bool cover, out Vector travel)
        {
            double h = size.Height;
            double scale = h * (cover ? 1.74 : lane > 0 ? 1.23 : 1.38) / Math.Min(pixelsX, pixelsY);
            double w = pixelsX * scale * profile.Zoom / 100;
            double ph = pixelsY * scale * profile.Zoom / 100;
            travel = new Vector(lane > 0 ? lane * .55 : size.Width * .55, Math.Max(h * .42, (ph - h) * .65));
            return new Rect(axis - FaceX * w + travel.X * profile.PanX / 100,
                h * (cover ? .31 : .36) - FaceY * ph + travel.Y * profile.PanY / 100, w, ph);
        }

        internal Brush Wallpaper(Size size, double gallery, double sidebar, ThemeProfile profile, BitmapSource image, out Vector travel)
        {
            var group = new DrawingGroup();
            var rect = new Rect(size);
            double axis = gallery <= 0 ? size.Width * .72 : profile.Left ? sidebar + gallery / 2 : size.Width - gallery / 2;
            travel = new Vector();
            using (var dc = group.Open())
            {
                dc.PushClip(new RectangleGeometry(rect));
                SkyDrawing(dc, rect, axis, profile.Light, false);
                if (image != null)
                {
                    dc.PushOpacity(profile.Opacity / 100.0);
                    dc.DrawImage(image, IsOperator ? OperatorFrame(size, image, profile, axis, gallery, false, out travel) :
                        WallpaperEdit.Frame(size, image, profile, axis, gallery, out travel));
                    dc.Pop();
                }
                dc.Pop();
            }
            var result = new DrawingBrush(group) { Stretch = Stretch.Fill };
            result.Freeze();
            return result;
        }
    }
}
