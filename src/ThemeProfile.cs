using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchPack
{
    // Settings never contain a path or URI. A user wallpaper and its settings are committed together.
    sealed class ThemeProfile
    {
        // Keep the legacy custom slot and all seven original IDs stable.
        internal const int Classic = 0, Custom = 7, FirstOperator = 8, LastOperator = 31;
        internal int Style, Accent, Opacity = 96, Glass = 68, Blur = 8, Speed = 100, Particles = 1;
        internal bool Light, Showcase = true, Motion = true;
        internal WallpaperImage Picture;

        internal int Zoom = 100, PanX, PanY, Brightness = 100, Saturation = 100;
        internal int Density = 100, ParticleColor, StartMode;
        internal bool Left, Eco;
        internal const int LastEffect = 7;
        internal int EffectiveBlur { get { return Eco ? Math.Min(Blur, 5) : Blur; } }
        internal ThemeProfile Copy() { return (ThemeProfile)MemberwiseClone(); }

        internal void ResetFrame()
        {
            PanX = PanY = 0;
            Zoom = Brightness = Saturation = 100;
        }

        internal void Choose(int style, WallpaperImage image = null)
        {
            if (Picture != null) Showcase = true;
            if (image != null) { Showcase = false; Accent = 0; }
            Style = style;
            Picture = image;
            ResetFrame();
        }

        void Validate()
        {
            Safe.Need(Style >= Classic && Style <= LastOperator && (Style == Custom) == (Picture != null) &&
                Accent >= 0 && Accent <= 6 && Opacity >= 0 && Opacity <= 100 && Glass >= 55 && Glass <= 100 &&
                Blur >= 0 && Blur <= 30 && Speed >= 50 && Speed <= 150 && Particles >= 0 && Particles <= LastEffect &&
                Zoom >= (Picture == null ? 50 : 100) && Zoom <= 250 && PanX >= -100 && PanX <= 100 && PanY >= -100 && PanY <= 100 &&
                Brightness >= 40 && Brightness <= 160 && Saturation >= 0 && Saturation <= 200 && Density >= 20 && Density <= 180 &&
                ParticleColor >= 0 && ParticleColor <= 6 && StartMode >= 0 && StartMode <= 2, "主题参数超出范围。");
        }

        internal bool SameAs(ThemeProfile other)
        {
            return Style == other.Style && Accent == other.Accent && Opacity == other.Opacity && Glass == other.Glass &&
                Blur == other.Blur && Speed == other.Speed && Light == other.Light && Showcase == other.Showcase &&
                Motion == other.Motion && Particles == other.Particles && Picture == other.Picture && Zoom == other.Zoom &&
                PanX == other.PanX && PanY == other.PanY && Brightness == other.Brightness && Saturation == other.Saturation &&
                Density == other.Density && ParticleColor == other.ParticleColor && StartMode == other.StartMode &&
                Left == other.Left && Eco == other.Eco;
        }

        // SPT1 = original 11 bytes followed by optional pixels. SPT2 appends nine controls before the pixels.
        // A portable theme never changes startup policy. There are no paths, URLs, XAML or serialized objects.
        internal const string Name = "appearance-motion.dat";
        internal const int HeaderSize = 20;

        internal static ThemeProfile ReadFile(string path, bool portable)
        {
            using (var input = File.OpenRead(Safe.FixedPath(path)))
            {
                var data = Safe.Read(input, 11);
                bool legacy = data[3] == 1;
                Safe.Need(data[0] == 83 && data[1] == 80 && data[2] == 84 && (legacy || data[3] == 2), "不支持的主题文件或版本。");
                int flags = data[10];
                Safe.Need(flags < (legacy ? 32 : 64), "未知的主题选项。");
                var result = new ThemeProfile { Style = data[4], Accent = data[5], Opacity = data[6], Glass = data[7],
                    Blur = data[8], Speed = data[9], Light = (flags & 1) != 0, Showcase = (flags & 2) != 0,
                    Motion = (flags & 4) != 0, Particles = flags >> 3 };
                if (!legacy)
                {
                    var controls = Safe.Read(input, HeaderSize - 11);
                    Safe.Need(controls[8] < 4, "未知的构图选项。");
                    result.Zoom = controls[0];
                    result.PanX = controls[1] - 100;
                    result.PanY = controls[2] - 100;
                    result.Brightness = controls[3];
                    result.Saturation = controls[4];
                    result.Density = controls[5];
                    result.ParticleColor = controls[6];
                    result.StartMode = controls[7];
                    result.Left = (controls[8] & 1) != 0;
                    result.Eco = (controls[8] & 2) != 0;
                }
                Safe.Need(!legacy || result.Style <= Custom, "旧版主题编号无效。");
                if (result.Style == Custom) result.Picture = WallpaperImage.Read(input, portable);
                Safe.Need(input.Position == input.Length, "主题数据长度异常。");
                result.Validate();
                if (portable) result.StartMode = 0;
                return result;
            }
        }

        internal static ThemeProfile Load(string folder, ThemeProfile initial, out bool damaged)
        {
            bool loaded;
            return Load(folder, initial, out damaged, out loaded);
        }

        internal static ThemeProfile Load(string folder, ThemeProfile initial, out bool damaged, out bool loaded)
        {
            damaged = loaded = false;
            try
            {
                string dir = Safe.FixedPath(folder);
                if (!Directory.Exists(dir)) return initial.Copy();
                string file = Safe.Join(dir, Name);
                // Older builds cannot read operator IDs. Import their settings only when no new profile exists.
                if (!File.Exists(file)) file = Safe.Join(dir, "appearance-v2.dat");
                if (!File.Exists(file)) file = Safe.Join(dir, "appearance.dat");
                if (!File.Exists(file)) return initial.Copy();
                var saved = ReadFile(file, false);
                loaded = true;
                return saved;
            }
            catch (Exception)
            {
                damaged = true;
                return new ThemeProfile();
            }
        }

        internal void Save(string folder)
        {
            string dir = Safe.FixedPath(folder);
            Validate();
            Directory.CreateDirectory(dir);
            WriteFile(Safe.Join(dir, Name), true, false);
        }

        internal void WriteFile(string file, bool replace, bool portable)
        {
            Validate();
            string destination = Safe.FixedPath(file);
            string temp = Safe.Join(Path.GetDirectoryName(destination), "look-" + Guid.NewGuid().ToString("N") + ".partial");
            int flags = (Light ? 1 : 0) | (Showcase ? 2 : 0) | (Motion ? 4 : 0) | (Particles << 3);
            bool created = false;
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    foreach (int value in new[] { 83, 80, 84, 2, Style, Accent, Opacity, Glass, Blur, Speed, flags,
                        Zoom, PanX + 100, PanY + 100, Brightness, Saturation, Density, ParticleColor, portable ? 0 : StartMode,
                        (Left ? 1 : 0) | (Eco ? 2 : 0) }) stream.WriteByte((byte)value);
                    if (Picture != null) Picture.Write(stream);
                    stream.Flush(true);
                }
                if (replace && File.Exists(destination)) File.Replace(temp, destination, null);
                else File.Move(temp, destination);
            }
            finally
            {
                if (created && File.Exists(temp)) File.Delete(temp);
            }
        }
    }

    sealed class WallpaperImage
    {
        internal readonly BitmapSource Source;
        readonly byte[] bytes;
        ThemeDesign palette;
        internal ThemeDesign Palette { get { return palette ?? (palette = ThemeDesign.FromWallpaper(Source)); } }
        const int Limit = 16 * 1024 * 1024;

        WallpaperImage(BitmapSource image, byte[] encoded)
        {
            Source = image;
            bytes = encoded;
        }

        internal void Write(Stream destination) { destination.Write(bytes, 0, bytes.Length); }

        internal static WallpaperImage Open(string path, bool import)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            Safe.Need(ext == ".png" || ext == ".jpg" || ext == ".jpeg", "只接受静态 PNG 或 JPEG 图片。");
            using (var file = File.OpenRead(Safe.FixedPath(path))) return Read(file, import);
        }

        internal static WallpaperImage Read(Stream input, bool import)
        {
            long size = input.Length - input.Position;
            Safe.Need(size >= 24 && size <= Limit, "请选择不超过 16 MiB 的 PNG 或 JPEG 图片。");
            var data = Safe.Read(input, (int)size);
            bool png = BitConverter.ToUInt64(data, 0) == 0x0A1A0A0D474E5089UL;
            Safe.Need(png || (data[0] == 255 && data[1] == 216 && data[2] == 255), "图片格式不符。");
            try
            {
                using (var stream = new MemoryStream(data, false))
                {
                    // Inspect dimensions before allocating a decoded buffer. Never pass the source path to WPF.
                    const BitmapCreateOptions options = BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.DelayCreation;
                    BitmapDecoder decoder = png ? (BitmapDecoder)new PngBitmapDecoder(stream, options, BitmapCacheOption.None)
                        : new JpegBitmapDecoder(stream, options, BitmapCacheOption.None);
                    Safe.Need(decoder.Frames.Count == 1, "只接受单帧图片。");
                    int w = decoder.Frames[0].PixelWidth, h = decoder.Frames[0].PixelHeight;
                    Safe.Need(w > 0 && h > 0 && w <= 8192 && h <= 8192 && w * h <= 24000000, "图片最长边限 8192 像素，总像素限 2400 万。");
                    stream.Position = 0;
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    image.StreamSource = stream;
                    if (Math.Max(w, h) > 2560)
                    {
                        if (w >= h) image.DecodePixelWidth = 2560;
                        else image.DecodePixelHeight = 2560;
                    }
                    image.EndInit();
                    image.Freeze();
                    if (!import) return new WallpaperImage(image, data);

                    // Re-encode only pixels, not the original file, EXIF/GPS data or other attachments.
                    var format = png ? PixelFormats.Bgra32 : PixelFormats.Bgr24;
                    var clean = new FormatConvertedBitmap(image, format, null, 0);
                    int stride = clean.PixelWidth * (format.BitsPerPixel / 8);
                    var pixels = new byte[stride * clean.PixelHeight];
                    clean.CopyPixels(pixels, stride, 0);
                    var source = BitmapSource.Create(clean.PixelWidth, clean.PixelHeight, 96, 96, format, null, pixels, stride);
                    source.Freeze();
                    BitmapEncoder encoder = png ? (BitmapEncoder)new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 94 };
                    encoder.Frames.Add(BitmapFrame.Create(source));
                    using (var output = new MemoryStream())
                    {
                        encoder.Save(output);
                        Safe.Need(output.Length <= Limit, "转换后的图片过大，请缩小或改用 JPG。");
                        return new WallpaperImage(source, output.ToArray());
                    }
                }
            }
            catch (InvalidDataException) { throw; }
            catch (Exception e) { throw new InvalidDataException("无法读取壁纸，请尝试其他 PNG 或 JPEG。", e); }
        }
    }
}
