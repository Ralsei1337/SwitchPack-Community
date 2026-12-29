using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Threading;

namespace SwitchPack
{
    // The production target is always a mounted, removable Windows volume.
    abstract class Medium
    {
        public readonly string Root;
        public long Space, Capacity;
        public string Block, Format, Signature, Version;
        public bool Exportable = true;
        public virtual bool IsCopy
        {
            get
            {
                return false;
            }
        }

        public bool Writable
        {
            get
            {
                return String.IsNullOrEmpty(Block);
            }
        }

        public string At(string rel)
        {
            return Safe.Join(Root, rel);
        }

        protected Medium(string root)
        {
            Root = Path.GetFullPath(root).TrimEnd('\\') + "\\";
        }

        public abstract void Check(bool beforeWrite);
        public override string ToString()
        {
            return Root.Substring(0, 2) + "    " + Format + "    " + Safe.Size(Capacity) + (Writable ? "" : "   只读");
        }
    }

    sealed class ReferenceFolder : Medium
    {
        public override bool IsCopy
        {
            get
            {
                return true;
            }
        }

        public ReferenceFolder(string path) : base(Safe.FixedPath(path))
        {
            Safe.Need(Root.Length > 3 && File.Exists(At("atmosphere/package3")), "请选择含有 atmosphere/package3 的本地副本，不能选择磁盘根目录。");
            Exportable = false;
            Format = "本地副本";
            Block = "仅与电脑上的 SD 目录副本对比。不会写入副本或 SD 卡。";
        }

        public override void Check(bool write)
        {
            Safe.Need(!write, "本地副本始终只读。");
            Safe.FixedPath(Root);
        }

        public override string ToString()
        {
            return "本地目录副本 · 只读";
        }
    }

    sealed class WindowsCard : Medium
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetVolumeInformation(string root, StringBuilder v, int len, out uint serial, out uint max, out uint flags, StringBuilder fs, int cap);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetVolumeNameForVolumeMountPoint(string root, StringBuilder name, int size);
        string token;
        WindowsCard(string root) : base(root)
        {
        }

        string Identity()
        {
            uint serial, max, flags;
            var name = new StringBuilder(128);
            var fs = new StringBuilder(32);
            Safe.Need(GetVolumeInformation(Root, null, 0, out serial, out max, out flags, fs, fs.Capacity) && GetVolumeNameForVolumeMountPoint(Root, name, name.Capacity), "设备掉线或卷信息不可用。");
            Safe.Need(new DriveInfo(Root).DriveType == DriveType.Removable, "拒绝固定盘或系统盘。");
            return name.ToString() + ":" + serial.ToString(CultureInfo.InvariantCulture) + ":" + (flags & 0x80000U) + ":" + fs;
        }

        internal static string Assess(bool? dirty, int? health, ushort[] status)
        {
            if (status != null && status.Contains((ushort)53263))
                return "Windows 报告 Full Repair Needed，当前仅可预览。工具不会扫描修复。";
            if (!dirty.HasValue || !health.HasValue || status == null || status.Length == 0)
                return "卷状态信息不完整，已阻止写入。";
            if (health != 0 || status.Any(n => n != 2))
                return "Windows 报告卷状态异常，已阻止写入。";
            if (dirty.Value)
                return "Windows 报告 Dirty 标记。公开版不在此状态下写卡。";
            return null;
        }

        static string Health(char letter)
        {
            bool? dirty = null;
            int? health = null;
            ushort[] status = null;
            int matches = 0;
            using (var q = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT HealthStatus,OperationalStatus FROM MSFT_Volume WHERE DriveLetter='" + letter + "'"))
            using (var rows = q.Get())
            {
                foreach (ManagementObject row in rows)
                {
                    Safe.Need(++matches == 1, "发现多个卷，无法确定目标。");
                    if (row["HealthStatus"] != null)
                        health = Convert.ToInt32(row["HealthStatus"]);
                    status = row["OperationalStatus"] as ushort[];
                }
            }

            matches = 0;
            using (var q = new ManagementObjectSearcher("SELECT DirtyBitSet FROM Win32_Volume WHERE DriveLetter='" + letter + ":'"))
            using (var rows = q.Get())
            {
                foreach (ManagementObject row in rows)
                {
                    Safe.Need(++matches == 1, "盘符不唯一。");
                    if (row["DirtyBitSet"] is bool)
                        dirty = (bool)row["DirtyBitSet"];
                }
            }

            return Assess(dirty, health, status);
        }

        string BootId()
        {
            string dir = At("atmosphere"), core = At("atmosphere/package3");
            bool marker = Directory.Exists(At("switch")) || Directory.Exists(At("Nintendo")) || File.Exists(At("emuMMC/emummc.ini"));
            Safe.Need(Directory.Exists(dir) && marker, "未识别到已有的 Switch SD 卡目录结构。");
            if (!File.Exists(core) && Directory.Exists(At(Store.Area)))
                return "pending";
            Safe.Need(File.Exists(core), "未找到现有 package3。本工具不是空卡制作器。");
            using (var fs = File.OpenRead(core))
            {
                var h = Safe.Read(fs, 64);
                Safe.Need(Encoding.ASCII.GetString(h, 0, 4) == "PK31" && Encoding.ASCII.GetString(h, 32, 4) == "FSS0", "未识别到有效的 Atmosphère 头部。");
                Version = h[59] + "." + h[58] + "." + h[57];
                return Safe.Hash(h) + ":" + fs.Length;
            }
        }

        public override void Check(bool beforeWrite)
        {
            Safe.Need(token != null && token == Identity(), "设备掉线、被替换或写保护状态变化，已停止。");
            if (!beforeWrite)
                return;
            Safe.Need(Writable, Block ?? "只读模式。");
            string fault = Health(Root[0]);
            Safe.Need(fault == null, fault);
            var d = new DriveInfo(Root);
            Safe.Need(d.TotalSize == Capacity && Identity() == token, "设备状态已变化，请刷新。");
            Space = d.AvailableFreeSpace;
        }

        public void CheckFresh()
        {
            Check(true);
            Safe.Need(Signature == BootId(), "引导文件已变化，请刷新后重新预览。");
        }

        public static List<WindowsCard> Detect()
        {
            var result = new List<WindowsCard>();
            foreach (var drive in DriveInfo.GetDrives())
            {
                WindowsCard c = null;
                try
                {
                    if (drive.DriveType != DriveType.Removable || !drive.IsReady || !Regex.IsMatch(drive.Name, @"^[A-Z]:\\$") || Safe.Ignore.Equals(drive.Name, Path.GetPathRoot(Environment.SystemDirectory)))
                        continue;
                    if (!Safe.Ignore.Equals(drive.DriveFormat, "FAT32") && !Safe.Ignore.Equals(drive.DriveFormat, "exFAT"))
                        continue;
                    c = new WindowsCard(drive.Name)
                    {
                        Format = drive.DriveFormat,
                        Space = drive.AvailableFreeSpace,
                        Capacity = drive.TotalSize
                    };
                    c.Exportable = false;
                    c.token = c.Identity();
                    c.Block = Health(drive.Name[0]);
                    bool hasLayout = Directory.Exists(c.At("atmosphere")) && File.Exists(c.At("atmosphere/package3"));
                    c.Exportable = hasLayout && (c.Block == null || c.Block.Contains("Full Repair Needed") || c.Block.Contains("Dirty"));
                    if (c.token.EndsWith(":524288:" + c.Format, StringComparison.OrdinalIgnoreCase))
                        c.Block = "卷已写保护，工具不会尝试解除。";
                    if (c.Block == null)
                    {
                        c.Signature = c.BootId();
                        Safe.Need(c.Signature != "pending" || Store.Read(c).Pending != null, "缺少现有核心文件和有效的中断记录。");
                    }

                    c.Check(false);
                }
                catch (Exception)
                {
                    if (c != null)
                    {
                        c.Exportable = false;
                        c.Block = "无法完整确认卷状态或 SD 卡结构。仅允许预览。";
                    }
                }

                if (c != null)
                    result.Add(c);
            }

            return result.OrderByDescending(c => c.Writable).ThenBy(c => c.Root).ToList();
        }
    }

    sealed class Inventory
    {
        public int Apps, Overlays, Configs, Games, Flags, Exports;
        public bool Overclock, Emu, Redirect;
        public string Description()
        {
            return String.Format("{0} 个自制应用  ·  {1} 个悬浮组件  ·  {2} 个配置目录", Apps, Overlays, Configs);
        }

        public static Inventory Read(Medium card)
        {
            card.Check(false);
            var inv = new Inventory();
            inv.Emu = File.Exists(card.At("emuMMC/emummc.ini"));
            inv.Overclock = Directory.Exists(card.At("config/horizon-oc")) || Directory.Exists(card.At("config/sys-clk"));
            inv.Redirect = Directory.Exists(card.At("atmosphere/save"));
            string apps = card.At("switch");
            if (Directory.Exists(apps))
            {
                inv.Apps = Directory.GetFiles(apps, "*.nro").Length;
                foreach (string dir in Directory.GetDirectories(apps))
                {
                    Safe.Plain(dir);
                    var n = Path.GetFileName(dir);
                    if (Safe.Ignore.Equals(n, ".overlays"))
                        inv.Overlays = Directory.GetFiles(dir, "*.ovl").Length;
                    if (!n.StartsWith(".") && !Layout.PrivatePath(n.ToLowerInvariant()))
                        inv.Apps += Directory.GetFiles(dir, "*.nro").Length;
                }
            }

            string cfg = card.At("config");
            if (Directory.Exists(cfg))
                inv.Configs = Directory.GetDirectories(cfg).Length;
            string contents = card.At("atmosphere/contents");
            if (Directory.Exists(contents))
                foreach (string d in Directory.GetDirectories(contents))
                {
                    string id = Path.GetFileName(d);
                    if (!Regex.IsMatch(id, "^[0-9a-fA-F]{16}$"))
                        continue;
                    Safe.Plain(d);
                    if (File.Exists(card.At("atmosphere/contents/" + id + "/flags/boot2.flag")))
                        inv.Flags++;
                    if (Directory.Exists(Path.Combine(d, "romfs")) || Directory.Exists(Path.Combine(d, "cheats")))
                        inv.Games++;
                }

            foreach (string site in Backup.Exports)
                if (Directory.Exists(card.At(site)))
                    inv.Exports++;
            card.Check(false);
            return inv;
        }
    }

    enum ActionKind
    {
        Add,
        Update,
        Keep,
        Ignore,
        Park
    }

    class Item
    {
        public string Path, Before, After, Why;
        public long Length;
        public PackageFile Source;
        public Group Kind;
        public ActionKind Mode;
        public bool Changes
        {
            get
            {
                return Mode == ActionKind.Add || Mode == ActionKind.Update || Mode == ActionKind.Park;
            }
        }
    }

    class Plan
    {
        public Medium Target;
        public Package Input;
        public string Snapshot;
        public readonly List<Item> Items = new List<Item>();
        public long Needed;
        public bool NoWrite
        {
            get
            {
                return Target == null || !Target.Writable;
            }
        }

        public int Count(ActionKind m)
        {
            return Items.Count(i => i.Mode == m);
        }

        public int Changes
        {
            get
            {
                return Items.Count(x => x.Changes);
            }
        }

        public static Plan Make(Medium target, Package input, Options options, CancellationToken ct)
        {
            var plan = new Plan
            {
                Target = target,
                Input = input
            };
            bool compare = target != null;
            if (compare)
            {
                target.Check(false);
                var h = Store.Read(target);
                plan.Snapshot = h.Key;
                Safe.Need(h.Pending == null, "当前目录有未完成的事务，不能继续换包。请检查中断状态。");
            }

            var flags = new HashSet<string>(Safe.Ignore);
            var includedModules = new HashSet<string>(input.Files.Where(n => n.Kind == Group.Module && n.Path.EndsWith("/exefs.nsp", StringComparison.OrdinalIgnoreCase) && n.Length > 0).Select(n => n.Path.Substring(0, n.Path.LastIndexOf('/'))), Safe.Ignore);
            bool paired = input.Files.Any(f => f.Kind == Group.Hekate && Safe.Ignore.Equals(f.Path, "bootloader/sys/nyx.bin")) && input.Files.Any(f => f.Kind == Group.Hekate && Safe.Ignore.Equals(f.Path, "bootloader/update.bin"));
            foreach (var f in input.Files)
            {
                ct.ThrowIfCancellationRequested();
                var r = new Item
                {
                    Path = f.Path,
                    Kind = f.Kind,
                    Length = f.Length,
                    Source = f,
                    Before = "-",
                    After = f.Digest,
                    Mode = ActionKind.Ignore
                };
                plan.Items.Add(r);
                if (f.Kind == Group.Protected)
                {
                    r.Why = Layout.Scope(f.Path);
                    continue;
                }

                Policy rule = options.For(f.Kind);
                if (rule == Policy.Skip)
                {
                    r.Why = "按选择跳过";
                    continue;
                }

                if (f.Kind == Group.Hekate && !paired)
                {
                    r.Why = "缺少配套引导组件";
                    continue;
                }

                if (Layout.Flag(r.Path))
                {
                    if (!includedModules.Contains(r.Path.Substring(0, r.Path.LastIndexOf("/flags/", StringComparison.OrdinalIgnoreCase))))
                    {
                        r.Why = "自启标志缺少配套模块";
                        continue;
                    }

                    flags.Add(r.Path);
                }

                if (!compare)
                {
                    r.Why = "待连接 SD 卡对比";
                    r.Mode = ActionKind.Add;
                    continue;
                }

                string full = target.At(f.Path);
                Safe.Need(!Directory.Exists(full), "文件与原卡目录冲突，请核对清单。");
                if (File.Exists(full))
                {
                    if (rule == Policy.Keep)
                    {
                        r.Why = "保留原文件";
                        r.Mode = ActionKind.Keep;
                        continue;
                    }

                    Safe.Need(new FileInfo(full).Length <= 192 * Safe.MiB, "目标文件过大，不允许替换。");
                    r.Before = Safe.HashFile(full);
                    if (r.Before == r.After)
                    {
                        r.Why = "内容相同";
                        r.Mode = ActionKind.Keep;
                        continue;
                    }

                    r.Mode = ActionKind.Update;
                    r.Why = "原件进入卡内回退区";
                }
                else
                {
                    r.Mode = ActionKind.Add;
                    r.Why = "补齐缺失文件";
                }

                plan.Needed += ((f.Length + 65535) / 65536) * 65536;
            }

            if (compare && !options.OnlyCore && (options.Quiet || options.For(Group.Module) == Policy.Replace))
            {
                string mods = target.At("atmosphere/contents");
                if (Directory.Exists(mods))
                    foreach (string folder in Directory.GetDirectories(mods))
                    {
                        var name = Path.GetFileName(folder);
                        string rel = "atmosphere/contents/" + name + "/flags/boot2.flag";
                        if (!Layout.Flag(rel) || flags.Contains(rel) || Layout.Classify(rel) != Group.Module)
                            continue;
                        string file = target.At(rel);
                        if (!File.Exists(file))
                            continue;
                        Safe.Need(new FileInfo(file).Length <= 4096, "检测到非标准模块标志，请人工核对。");
                        plan.Items.Add(new Item { Path = rel, Before = Safe.HashFile(file), After = "-", Mode = ActionKind.Park, Kind = Group.Module, Why = "暂存旧自启标志，可恢复" });
                    }
            }

            if (compare)
                target.Check(false);
            return plan;
        }

        public string Summary()
        {
            return String.Format("新增 {0}  ·  替换 {1}  ·  保留 {2}  ·  跳过 {3}  ·  暂存 {4}", Count(ActionKind.Add), Count(ActionKind.Update), Count(ActionKind.Keep), Count(ActionKind.Ignore), Count(ActionKind.Park));
        }
    }
}
