using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchPack
{
    static class Safe
    {
        public const long MiB = 1048576L;
        public static readonly StringComparer Ignore = StringComparer.OrdinalIgnoreCase;
        public static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        static readonly Regex Reserved = new Regex(@"^(CON|PRN|NUL|AUX|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³])\s*(\.|$)|[\u202a-\u202e\u2066-\u2069]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static void Need(bool ok, string message)
        {
            if (!ok)
                throw new InvalidDataException(message);
        }

        public static string Size(long bytes)
        {
            return bytes >= 1024 * MiB ? (bytes / (1024.0 * MiB)).ToString("0.0") + " GiB" : bytes >= MiB ? (bytes / (double)MiB).ToString("0.0") + " MiB" : bytes >= 1024 ? (bytes / 1024.0).ToString("0.0") + " KiB" : bytes + " B";
        }

        public static string Hex(byte[] a)
        {
            return BitConverter.ToString(a).Replace("-", "").ToLowerInvariant();
        }

        public static string Hash(byte[] a)
        {
            using (var sha = SHA256.Create())
                return Hex(sha.ComputeHash(a));
        }

        public static string HashFile(string p)
        {
            using (var fs = File.OpenRead(p))
            using (var sha = SHA256.Create())
                return Hex(sha.ComputeHash(fs));
        }

        public static string HashText(string s)
        {
            return Hash(Utf8.GetBytes(s));
        }

        public static void Plain(string p)
        {
            Need((File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0, "检测到链接或重解析点，已停止。请使用普通本地文件。");
        }

        public static string Member(string s)
        {
            Need(!String.IsNullOrEmpty(s) && s.Length <= 600, "归档路径为空或过长。");
            s = s.Replace('\\', '/');
            while (s.StartsWith("./", StringComparison.Ordinal))
                s = s.Substring(2);
            Need(s.Length > 0 && !s.StartsWith("/"), "拒绝绝对路径。");
            s = s.TrimEnd('/');
            foreach (string part in s.Split('/'))
            {
                Need(part.Length > 0 && part.Length <= 220 && part == part.Trim() && !part.EndsWith(".") && part.IndexOf((char)0xfffd) < 0 && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !Reserved.IsMatch(part) && !Regex.IsMatch(part, @"~[0-9]{1,6}(?:\.|$)"), "路径含有越界、设备名或非法字符。");
            }

            return s;
        }

        public static string Join(string folder, string relative)
        {
            var root = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
            string rel = Member(relative);
            string full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', '\\')));
            Need(full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && full.Length < 248, "路径越界或过长，请使用更短的目录或文件名。");
            var p = root;
            Plain(root);
            foreach (string bit in rel.Split('/'))
            {
                p = Path.Combine(p, bit);
                try
                {
                    Plain(p);
                }
                catch (FileNotFoundException)
                {
                    break;
                }
                catch (DirectoryNotFoundException)
                {
                    break;
                }
            }

            return full;
        }

        public static string FixedPath(string p)
        {
            var full = Path.GetFullPath(p);
            var root = Path.GetPathRoot(full);
            Need(Regex.IsMatch(root, @"^[A-Za-z]:\\$") && new DriveInfo(root).DriveType == DriveType.Fixed, "请选择电脑本地硬盘上的路径，不要使用目标卡或网络路径。");
            if (full.Length > root.Length)
                Join(root, full.Substring(root.Length));
            return full;
        }

        public static byte[] Read(Stream s, int size)
        {
            byte[] b = new byte[size];
            int pos = 0, n;
            while (pos < size && (n = s.Read(b, pos, size - pos)) != 0)
                pos += n;
            Need(pos == size, "压缩包或文件内容不完整。");
            return b;
        }

        public static void Skip(Stream s, long size)
        {
            if (size <= 0)
                return;
            byte[] b = new byte[Math.Min(65536, size)];
            while (size > 0)
            {
                int n = s.Read(b, 0, (int)Math.Min(size, b.Length));
                Need(n > 0, "归档提前结束。");
                size -= n;
            }
        }

        public static void WriteNew(string file, byte[] b)
        {
            using (var f = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough))
            {
                f.Write(b, 0, b.Length);
                f.Flush(true);
            }
        }

        public static string SmallText(string file, int max)
        {
            Need(new FileInfo(file).Length <= max, "记录或配置过大。");
            return File.ReadAllText(file, Utf8);
        }

        public static string MaskError(Exception e)
        {
            if (e is UnauthorizedAccessException)
                return "访问被拒绝。请检查设备状态，勿强行写入。";
            if (e is FileNotFoundException || e is DirectoryNotFoundException)
                return "所需文件或目录不存在，请重新选择。";
            if (e is IOException && !(e is InvalidDataException))
                return "文件读写异常：" + e.Message;
            return e.Message;
        }
    }

    enum Group
    {
        Protected,
        Core,
        Hekate,
        Module,
        Homebrew,
        Config,
        Overclock,
        Graphics,
        Game,
        Theme
    }

    enum Policy
    {
        Skip,
        Keep,
        Replace
    }

    sealed class Options
    {
        public bool OnlyCore, Quiet;
        public readonly Dictionary<Group, Policy> Rules = new Dictionary<Group, Policy>();
        public Options()
        {
            Rules[Group.Hekate] = Policy.Skip;
            Rules[Group.Module] = Policy.Skip;
            foreach (var g in new[]
            {
                Group.Homebrew,
                Group.Config,
                Group.Overclock,
                Group.Graphics,
                Group.Game,
                Group.Theme
            }

            )
                Rules[g] = Policy.Keep;
        }

        public Policy For(Group g)
        {
            if (g == Group.Core)
                return Policy.Replace;
            if (g == Group.Protected || OnlyCore || (Quiet && g == Group.Module))
                return Policy.Skip;
            return Rules[g];
        }

        public Options Copy()
        {
            var o = new Options
            {
                OnlyCore = OnlyCore,
                Quiet = Quiet
            };
            foreach (var pair in Rules)
                o.Rules[pair.Key] = pair.Value;
            return o;
        }
    }

    static class Layout
    {
        public static readonly string[] Names =
        {
            "永久保护 / 范围外",
            "大气层核心",
            "Hekate 运行组件",
            "第三方常驻模块",
            "自制软件与悬浮菜单",
            "个人配置",
            "超频参数",
            "帧率与显示设置",
            "金手指和 romfs MOD",
            "主题素材"
        };
        static readonly Regex Private = new Regex(@"(^|/)(?:automatic_backups|crash_reports|fatal_errors|fatal_reports|dumps?|erpt_reports|log[s]?|cache|cache_data|secrets?|accounts?|credentials?|auth|tokens?|cookies?|keys?|backup[s]?|restore|save(?:s|data|games?)?|userdata|game[s]?|nand|emummc|nintendo|checkpoint/saves|album|dcim|screenshots?|prodinfo|private|personal|\.git)(?:/|$)|(?:^|/)[^/]*(?:password|secret|access_token|refresh_token|privkey|cookie|credentials|profile_cache|savegame|savedata|save_data)[^/]*$|\.(?:bak|key|keys|pfx|pem|nca|sav|save|log|db|db3|sqlite|zip|7z|rar|url|ps1|bat|cmd|vbs|exe|msi|com|dll|lnk|sys|enc|reg|dump|dmp|vhd|img|iso)$", RegexOptions.CultureInvariant);
        static readonly Regex SavePath = new Regex(@"^(?:jksv/|switch/(?:checkpoint/(?:saves|extdata)|edizon/saves|jksv/(?:saves|backups)|dbi/saves)/)");
        public static bool IsSaveExport(string lower)
        {
            return SavePath.IsMatch(lower);
        }

        public static bool Flag(string p)
        {
            return Regex.IsMatch(p, @"^atmosphere/contents/[a-f0-9]{16}/flags/boot2\.flag$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        public static bool PrivatePath(string lower)
        {
            return Private.IsMatch(lower) || IsSaveExport(lower);
        }

        public static Group Classify(string path)
        {
            string n = path.ToLowerInvariant();
            if (PrivatePath(n) || Regex.IsMatch(n, @"(^|/)(?:(?:save|backup|savedata|player|account|auth|password|login|session|secrets?|server|wifi|wlan|credentials?|personal|keys?|device|prodinfo|network|cookies?|profiles?)s?)(?:\.|/|$)") && !n.StartsWith("config/horizon-oc/profiles/"))
                return Group.Protected;
            if (n == "atmosphere/package3" || n == "atmosphere/stratosphere.romfs" || n == "atmosphere/hbl.nsp" || n.StartsWith("atmosphere/hbl_html/") || Regex.IsMatch(n, @"^atmosphere/config_templates/[^/]+\.ini$"))
                return Group.Core;
            if (n == "bootloader/update.bin" || Regex.IsMatch(n, @"^bootloader/(?:sys/(?:[^/]+/)*[^/]+\.(?:bin|bso|kipm|pak)|res/[^/]+\.(bmp|bin))$"))
                return Group.Hekate;
            if (n == "hbmenu.nro" || Regex.IsMatch(n, @"^switch/(?:[^/]+/)?[^/]+\.nro$") || Regex.IsMatch(n, @"^switch/\.overlays/(?:[^/]+\.ovl|lang/(?:[^/]+/)*[^/]+\.json)$"))
                return Group.Homebrew;
            if (n == "config/nx-fancontrol/config.dat" || n == "config/nx-ovlloader/heap_size.bin")
                return Group.Config;
            if (Regex.IsMatch(n, @"^config/(?:horizon-oc|sys-clk|sys-clk-oc|oc-suite|nx-venom|sys-clk-plus)/.+\.(?:ini|json|conf|cfg|template|migrated)$"))
                return Group.Overclock;
            if (Regex.IsMatch(n, @"^saltysd/saltynx_(?:core|bootstrap)(?:32)?\.elf$"))
                return Group.Module;
            if (Regex.IsMatch(n, @"^saltysd/(?:exceptions\.txt|plugins/(?:fpslocker|reversenx-rt)/.+\.(?:yaml|yml|dat|json|ini))$"))
                return Group.Graphics;
            if (Regex.IsMatch(n, @"^themes/(?:[^/]+/)*[^/]+\.nxtheme$"))
                return Group.Theme;
            if (Regex.IsMatch(n, @"^switch/[^/]+/(?:config|settings|preferences|options)\.(?:ini|cfg|toml|json)$") || n == "switch/edizon/seconfig.dat")
                return Group.Config;
            if (Regex.IsMatch(n, @"^config/(?!sys-patch/|.*(?:/|^)(?:auth|tokens?|account|secrets?|server|network|hosts|wifi|keys?)\.)[^/]+/(?:[^/]+/)*[^/]+\.(?:ini|json|cfg|template|conf|toml)$"))
                return Group.Config;
            if (Regex.IsMatch(n, @"^atmosphere/contents/0100(?!0000)[0-9a-f]{12}/(?:cheats/[^/]+\.txt|romfs/.+)$"))
                return Group.Game;
            if (Regex.IsMatch(n, @"^atmosphere/contents/(?!420000000000000b/)[0-9a-f]{16}/(?:exefs\.nsp|flags/boot2\.flag|toolbox\.json|mitm\.lst)$"))
                return Group.Module;
            return Group.Protected;
        }

        public static string Scope(string path)
        {
            string n = path.ToLowerInvariant();
            if (n.StartsWith("emummc/") || n.StartsWith("nintendo/") || IsSaveExport(n) || n.Contains("/save/"))
                return "存档、游戏或虚拟系统";
            if (n == "exosphere.ini" || n.StartsWith("bootloader/") || n.StartsWith("atmosphere/config/") || n.StartsWith("atmosphere/hosts/") || n.EndsWith(".bin"))
                return "主机专属引导或敏感设置";
            return "不在允许清单内";
        }
    }
}
