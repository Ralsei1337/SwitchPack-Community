using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchPack
{
    // Pixel processing is confined to local bitmaps; the original is immutable and never edited in place.
    sealed class WallpaperEdit
    {
        BitmapSource original, result;
        int light, saturation;

        // Weighted RGB histogram over a small grid. Ignore transparent pixels and prefer saturated colors.
        internal static Color Swatch(BitmapSource image)
        {
            var bitmap = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            var weights = new int[512];
            var red = new int[512];
            var green = new int[512];
            var blue = new int[512];
            int width = bitmap.PixelWidth, height = bitmap.PixelHeight, best = 0;
            int dx = (width + 63) / 64, dy = (height + 63) / 64;
            var row = new byte[width * 4];
            for (int y = dy / 2; y < height; y += dy)
            {
                bitmap.CopyPixels(new Int32Rect(0, y, width, 1), row, row.Length, 0);
                for (int x = dx / 2; x < width; x += dx)
                {
                    int i = x * 4;
                    if (row[i + 3] < 110) continue;
                    int r = row[i + 2], g = row[i + 1], b = row[i];
                    int chroma = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
                    if (chroma < 20) continue;
                    int bin = (r >> 5) * 64 + (g >> 5) * 8 + (b >> 5);
                    weights[bin] += chroma;
                    red[bin] += r * chroma;
                    green[bin] += g * chroma;
                    blue[bin] += b * chroma;
                    if (weights[bin] > weights[best]) best = bin;
                }
            }
            int total = weights[best];
            if (total == 0) return ThemeDesign.Hex("5994DC");
            return Color.FromRgb((byte)(red[best] / total), (byte)(green[best] / total), (byte)(blue[best] / total));
        }

        static byte Clamp(int value) { return (byte)(value < 0 ? 0 : value > 255 ? 255 : value); }

        // Keep one filtered frame. Panning, zooming, glass adjustments and resizing never reprocess the pixels.
        internal BitmapSource Filter(BitmapSource source, int brightness, int color)
        {
            if (original == source && brightness == light && color == saturation) return result;
            BitmapSource next = source;
            if (source != null && (brightness != 100 || color != 100))
            {
                var bitmap = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
                int stride = source.PixelWidth * 4;
                var pixels = new byte[stride * source.PixelHeight];
                bitmap.CopyPixels(pixels, stride, 0);
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    int gray = (pixels[i] * 29 + pixels[i + 1] * 150 + pixels[i + 2] * 77 + 128) >> 8;
                    int baseValue = gray * (100 - color);
                    for (int k = 0; k < 3; k++)
                        pixels[i + k] = Clamp(((baseValue + pixels[i + k] * color) * brightness + 5000) / 10000);
                }
                next = BitmapSource.Create(source.PixelWidth, source.PixelHeight, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
                next.Freeze();
            }
            original = source;
            light = brightness;
            saturation = color;
            result = next;
            return result;
        }

        // The editor uses the same travel vector as the main composition. A full-bleed picture cannot expose empty edges.
        internal static Rect Frame(Size canvas, BitmapSource image, ThemeProfile theme, double axis, double gallery, out Vector travel)
        {
            double w = canvas.Width, h = canvas.Height, zoom = theme.Zoom / 100.0;
            if (theme.Picture != null)
            {
                double scale = Math.Max(w / image.PixelWidth, h / image.PixelHeight) * zoom;
                double width = image.PixelWidth * scale, height = image.PixelHeight * scale;
                travel = new Vector(Math.Max(0, (width - w) / 2), Math.Max(0, (height - h) / 2));
                return new Rect(travel.X * (theme.PanX / 100.0 - 1), travel.Y * (theme.PanY / 100.0 - 1), width, height);
            }
            double aspect = (double)image.PixelWidth / image.PixelHeight;
            double baseHeight = gallery > 0 ? Math.Min(h * .88, gallery * 1.07 / aspect) : h * 1.38;
            double ph = baseHeight * zoom, pw = aspect * ph;
            double top = gallery > 0 ? (h * .905 - ph) / 2 : -h * .05 - (ph - baseHeight) * .18;
            travel = new Vector(gallery > 0 ? gallery * .48 : w * .57, Math.Max(h * .38, (ph - h) * .85));
            return new Rect(axis - pw * .51 + travel.X * theme.PanX / 100, top + travel.Y * theme.PanY / 100, pw, ph);
        }
    }
}
