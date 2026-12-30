using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchPack
{
    // No track paths or device context are persisted. Dialogue is always plain text, never markup or commands.
    sealed class CompanionProfile
    {
        internal const string FileName = "companion.dat";
        internal const int Personal = 7;
        internal string Name = "星澜", Greeting = "", Chatter = "", Completed = "";
        internal int Avatar, Frequency, Mode, Volume = 35;
        internal bool Enabled = true, Formal, PauseMinimized = true, Alerts, ShowSpectrum = true;
        internal WallpaperImage Portrait;

        internal CompanionProfile Copy() { return (CompanionProfile)MemberwiseClone(); }

        internal static WallpaperImage AvatarFrom(string path)
        {
            var picture = WallpaperImage.Open(path, true).Source;
            int w = picture.PixelWidth, h = picture.PixelHeight, side = Math.Min(w, h);
            var cropped = new CroppedBitmap(picture, new System.Windows.Int32Rect((w - side) / 2, (h - side) / 2, side, side));
            double scale = Math.Min(1, 192.0 / side);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(new TransformedBitmap(cropped, new ScaleTransform(scale, scale))));
            using (var output = new MemoryStream())
            {
                encoder.Save(output);
                output.Position = 0;
                return WallpaperImage.Read(output, false);
            }
        }

        static void CheckLine(string text, int length)
        {
            Safe.Need(text != null && text.Length <= length && !text.Any(c => Char.IsControl(c) ||
                (c >= 0x202a && c <= 0x202e) || (c >= 0x2066 && c <= 0x2069)), "请使用单行文字，不要包含控制字符。");
        }

        internal void Check()
        {
            CheckLine(Name, 12);
            CheckLine(Greeting, 60);
            CheckLine(Chatter, 60);
            CheckLine(Completed, 60);
            Safe.Need(!String.IsNullOrWhiteSpace(Name) && Avatar >= 0 && Avatar <= Personal && (Avatar == Personal) == (Portrait != null) &&
                Frequency >= 0 && Frequency <= 2 && Mode >= 0 && Mode <= 2 && Volume >= 0 && Volume <= 100,
                "请检查助手昵称和播放设置。");
        }

        internal void Save(string folder)
        {
            Check();
            Safe.Need(!String.IsNullOrWhiteSpace(folder), "应用数据目录不可用。");
            var dir = Safe.FixedPath(folder);
            Directory.CreateDirectory(dir);
            string file = Safe.Join(dir, FileName);
            int flags = (Enabled ? 1 : 0) | (Formal ? 2 : 0) | (PauseMinimized ? 4 : 0) | (Alerts ? 8 : 0) | (ShowSpectrum ? 16 : 0);
            using (var bytes = new MemoryStream())
            {
                foreach (int n in new[] { 83, 80, 67, 1, Avatar, Frequency, Mode, Volume, flags }) bytes.WriteByte((byte)n);
                foreach (var text in new[] { Name, Greeting, Chatter, Completed })
                {
                    var data = Safe.Utf8.GetBytes(text);
                    bytes.WriteByte((byte)data.Length);
                    bytes.Write(data, 0, data.Length);
                }
                if (Portrait != null) Portrait.Write(bytes);
                Safe.Need(bytes.Length <= 512 * 1024, "头像尺寸过大。");
                var temp = Safe.Join(dir, "companion-" + Guid.NewGuid().ToString("N") + ".partial");
                bool created = false;
                try
                {
                    using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        created = true;
                        bytes.WriteTo(stream);
                        stream.Flush(true);
                    }
                    if (File.Exists(file)) File.Replace(temp, file, null);
                    else File.Move(temp, file);
                }
                finally { if (created && File.Exists(temp)) File.Delete(temp); }
            }
        }

        internal static CompanionProfile Load(string folder, out bool damaged)
        {
            damaged = false;
            try
            {
                if (String.IsNullOrEmpty(folder) || !Directory.Exists(Safe.FixedPath(folder))) return new CompanionProfile();
                var file = Safe.Join(folder, FileName);
                if (!File.Exists(file)) return new CompanionProfile();
                using (var input = File.OpenRead(file))
                {
                    Safe.Need(input.Length <= 512 * 1024, "陪伴设置过大。");
                    var b = Safe.Read(input, 9);
                    Safe.Need(b[0] == 83 && b[1] == 80 && b[2] == 67 && b[3] == 1 && b[8] < 32, "无效的陪伴设置。");
                    var lines = new string[4];
                    for (int i = 0; i < lines.Length; ++i)
                    {
                        int count = input.ReadByte();
                        Safe.Need(count >= 0, "陪伴设置不完整。");
                        lines[i] = Safe.Utf8.GetString(Safe.Read(input, count));
                    }
                    var result = new CompanionProfile { Name = lines[0], Greeting = lines[1], Chatter = lines[2], Completed = lines[3],
                        Avatar = b[4], Frequency = b[5], Mode = b[6], Volume = b[7], Enabled = (b[8] & 1) != 0,
                        Formal = (b[8] & 2) != 0, PauseMinimized = (b[8] & 4) != 0, Alerts = (b[8] & 8) != 0, ShowSpectrum = (b[8] & 16) != 0 };
                    if (result.Avatar == Personal)
                    {
                        result.Portrait = WallpaperImage.Read(input, true);
                        Safe.Need(result.Portrait.Source.PixelHeight <= 192 && result.Portrait.Source.PixelWidth <= 192, "头像尺寸无效。");
                    }
                    Safe.Need(input.Position == input.Length, "陪伴设置长度不符。");
                    result.Check();
                    return result;
                }
            }
            catch (Exception) { damaged = true; return new CompanionProfile(); }
        }

        internal string Say(string line, int hour)
        {
            string time = hour < 5 ? "夜深了" : hour < 11 ? "早上好" : hour < 14 ? "中午好" : hour < 18 ? "下午好" : "晚上好";
            return line.Replace("{时段}", time).Replace("{昵称}", Name);
        }

        internal string Hello(int hour)
        {
            return Say(Greeting.Length != 0 ? Greeting : Formal ? "{时段}。请先确认备份，再核对操作清单。" :
                "{时段}，我是{昵称}。今天想排查什么问题？", hour);
        }

        internal string Tip(int index, int hour)
        {
            if (Chatter.Length > 0) return Say(Chatter, hour);
            string[] tips = Formal ? new[] { "双包对比无需连接设备。", "电脑演练只核对文件，不验证实机启动。", "请在其他介质上保留独立备份。" } :
                new[] { "想比较两套包？把它们一起拖到双包对比页吧。", "给喜欢的壁纸取个名字，收藏在主题工坊里吧。", "先把重要存档备份到电脑，再开始折腾吧。" };
            return tips[index % tips.Length];
        }

        internal string Reaction(Operation op, bool success, bool cancelled, int hour)
        {
            if (!Enabled || Frequency == 2 || cancelled) return null;
            bool major = op == Operation.Backup || op == Operation.Verify || op == Operation.Export || op == Operation.Compare || op == Operation.Audit;
            if (Frequency == 1 && !major) return null;
            if (!success) return "任务未完成，请查看工具给出的具体原因。";
            if (major && Completed.Length > 0 && op != Operation.Audit && op != Operation.Compare) return Say(Completed, hour);
            switch (op)
            {
                case Operation.Backup: return Formal ? "电脑备份已完成，请保管好备份文件。" : "备份完成啦！记得妥善保管这份副本。";
                case Operation.Verify: return "演练已完成。实际启动仍需实机验证。";
                case Operation.Export: return "已另存选中的文件，没有写回原卡。";
                case Operation.Compare: return Formal ? "已读取所选包，可继续核对差异。" : "包读好啦，需要对比的话记得选齐两份哦。";
                case Operation.Import: return "已读取整合包，请核对文件来源和版本。";
                case Operation.Audit: return "备份已读取，校验结果以备份中心为准。";
                default: return null;
            }
        }
    }
}
