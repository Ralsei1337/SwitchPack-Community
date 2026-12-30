using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace SwitchPack
{
    // Presence of a flag is not evidence that a third-party process is actually running.
    sealed class ModuleInfo
    {
        public const int MaxFlag = 4096;
        public readonly string Id;
        public bool Flag, Binary, Standard = true;
        public string FlagPath { get { return "atmosphere/contents/" + Id + "/flags/boot2.flag"; } }
        public string BinaryPath { get { return "atmosphere/contents/" + Id + "/exefs.nsp"; } }
        public bool Eligible { get { return Flag && Binary && Standard; } }
        public string State
        {
            get { return !Standard ? "标志异常" : !Flag ? "未见自启标志" : !Binary ? "仅有标志" : "有自启标志"; }
        }

        public ModuleInfo(string id) { Id = id; }

        public static Dictionary<string, ModuleInfo> From(Package p)
        {
            var found = new Dictionary<string, ModuleInfo>(Safe.Ignore);
            if (p == null) return found;
            foreach (var file in p.Files.Where(f => f.Kind == Group.Module))
            {
                bool flag = Layout.Flag(file.Path);
                if (!flag && !file.Path.EndsWith("/exefs.nsp", StringComparison.OrdinalIgnoreCase)) continue;
                string id = file.Path.Split('/')[2];
                ModuleInfo m;
                if (!found.TryGetValue(id, out m)) found.Add(id, m = new ModuleInfo(id));
                if (flag) { m.Flag = true; m.Standard = file.Length <= MaxFlag; }
                else m.Binary = true;
            }
            return found;
        }

        public static Plan Pause(Medium target, ModuleInfo module, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Safe.Need(target != null && !target.IsCopy && target.Writable && module != null && module.Eligible, "当前目标或模块不支持单独暂停。");
            string relative = module.FlagPath;
            Safe.Need(Layout.Flag(relative) && Layout.Classify(relative) == Group.Module, "该标志不在支持范围内。");
            target.Check(false);
            var h = Store.Read(target);
            Safe.Need(h.Pending == null, "请先处理未完成的事务。");
            string path = target.At(relative);
            Safe.Need(File.Exists(path) && new FileInfo(path).Length <= MaxFlag && File.Exists(target.At(module.BinaryPath)) && new FileInfo(target.At(module.BinaryPath)).Length > 0,
                "模块或自启标志已改变，请刷新后重新核对。");
            var result = new Plan { Target = target, Snapshot = h.Key, PauseOnly = true };
            result.Items.Add(new Item { Kind = Group.Module, Path = relative, Before = Safe.HashFile(path), After = "-",
                Mode = ActionKind.Park, Why = "仅暂停这一项自启，不换包" });
            target.Check(false);
            return result;
        }
    }

    sealed class Finding
    {
        public string Level { get; private set; }
        public string Label { get; private set; }
        public string Detail { get; private set; }

        Finding(string level, string label, string detail)
        {
            Level = level; Label = label; Detail = detail;
        }

        // A closed set of messages: no file names, device identifiers, IDs or exception text.
        public static List<Finding> Evaluate(Medium disk, Inventory inv, History history, Package package)
        {
            var rows = new List<Finding>();
            if (disk == null) return rows;
            if (!disk.IsCopy && !disk.Writable)
            {
                rows.Add(new Finding("停止", "卷状态", disk.OffersWarning ? "Windows 报告 " + disk.WarningName + "。未继续扫描，默认禁止写入。" :
                    "设备有其他告警、写保护或状态不明确。未继续扫描；勿尝试换包或修复。"));
                return rows;
            }
            if (disk.IgnoringWarning)
                rows.Add(new Finding("关注", "已忽略卷告警", disk.WarningName + " · 本次连接允许读写，卷标记未清除。请先做独立备份。"));
            if (history != null && history.Pending != null)
            {
                rows.Add(new Finding("停止", "回退记录", "上次交换未完成。保留现场，不要启动主机或移除记录。"));
                return rows;
            }
            if (inv == null || history == null)
            {
                rows.Add(new Finding("停止", "读取未完成", "无法确认目录或回退记录，请先核对介质和所选目录。"));
                return rows;
            }
            if (!disk.IsCopy && (!disk.IgnoringWarning || disk.Space < 1024 * Safe.MiB))
                rows.Add(disk.Space < 1024 * Safe.MiB ? new Finding("关注", "可用空间", "剩余空间不足 1 GiB；写入前需另计暂存和回退空间。") :
                    new Finding("信息", "卷状态", "上次检测未见阻止写入的卷告警，不能据此判断介质健康。"));
            else if (disk.IsCopy) rows.Add(new Finding("信息", "本地副本", "只检查所选目录。无法判断原卡的空间、健康状态或实际启动情况。"));
            rows.Add(inv.Version == null || !inv.Romfs ? new Finding("关注", "核心文件", "未识别有效的 package3 头部或缺少非空 stratosphere.romfs。请核对来源。") :
                new Finding("已识别", "Atmosphère", "版本 " + inv.Version + "，已找到配套 romfs 文件。未验证固件兼容性。"));
            Version oldVersion, nextVersion;
            if (package != null && Version.TryParse(inv.Version, out oldVersion) && Version.TryParse(package.Version, out nextVersion) && nextVersion < oldVersion)
                rows.Add(new Finding("关注", "版本倒退", "工作台的整合包版本较低，请先确认系统兼容性。"));
            if (inv.Update != inv.Nyx)
                rows.Add(new Finding("关注", "Hekate 组件", "仅找到 update.bin 和 nyx.bin 中的一项，可能是定制布局，请人工核对。"));
            else rows.Add(new Finding("信息", "Hekate 组件", inv.Update ? "两个运行文件均存在。未推断版本或启动方式。" : "未发现标准运行文件，不代表无法启动。"));
            rows.Add(new Finding("信息", "虚拟系统配置", inv.Emu ? "检测到配置文件，未读取或验证虚拟系统内容。" : "未发现标准配置文件。未判断系统类型。"));
            rows.Add(new Finding("信息", "应用与配置", inv.Description() + (inv.Overclock ? "；有调频相关目录。" : "。")));
            int unusual = inv.Modules.Count(m => m.Flag && !m.Eligible);
            rows.Add(new Finding(unusual > 0 ? "关注" : "信息", "模块自启", inv.Flags + " 个受支持的自启标志，" + unusual + " 个缺少配套主文件或大小异常。可在插件排查核对。"));
            if (package != null)
            {
                var provided = ModuleInfo.From(package);
                int retained = inv.Modules.Count(m => m.Flag && !provided.ContainsKey(m.Id));
                if (retained > 0) rows.Add(new Finding("关注", "原有自启", retained + " 个带标志的模块不在工作台的包内。默认保留，不代表冲突。"));
            }
            rows.Add(new Finding("信息", "导出目录", "找到 " + inv.Exports + " 个已知存档导出目录。目录存在不代表存档完整。"));
            rows.Add(new Finding("信息", "回退记录", history.Last == null ? "未见已提交的记录。" : "有已提交记录，尚未验证回退文件。卡内回退不是独立备份。"));
            return rows;
        }
    }

    enum Operation { Detect, Inspect, Import, Plan, Verify, Compare, Config, Pause, Backup, Audit, Undo, Write, Export, GameScan, CrashLog, Hash }

    sealed class Activity
    {
        static readonly string[] Names = { "设备检测", "环境体检", "导入整合包", "生成预览", "电脑演练", "双包对比", "配置差异", "核对自启标志", "备份到电脑", "校验备份", "核对回退", "提交事务", "另存备份副本", "扫描游戏环境", "解析崩溃报告", "文件校验" };
        public string Time { get; private set; }
        public string Name { get; private set; }
        public string Result { get; private set; }

        public Activity(Operation kind, bool success, bool cancelled)
        {
            Time = DateTime.Now.ToString("HH:mm:ss");
            Name = Names[(int)kind];
            Result = success ? "完成" : cancelled ? "取消" : "未完成";
        }

        public static string Report(Medium disk, Inventory inv, History history, Package pack, PairComparison pair, IEnumerable<Activity> log)
        {
            var b = new StringBuilder("SwitchPack Community 3.0.0-rc.5 · 本地诊断摘要\n");
            b.AppendLine("仅代表上次检测，未验证实机启动或存档完整性。\n");
            if (disk == null) b.AppendLine("未选择设备或副本。");
            foreach (var row in Finding.Evaluate(disk, inv, history, pack))
                b.AppendLine(row.Level + " · " + row.Label + "：" + row.Detail);
            if (pack != null) b.AppendLine("工作台可识别文件：" + pack.Files.Count(f => f.Kind != Group.Protected));
            if (pair != null) b.AppendLine("双包对比：" + pair.Summary);
            b.AppendLine("\n本次会话（最近在前）");
            foreach (var item in log) b.AppendLine(item.Name + " · " + item.Result);
            return b.ToString();
        }

        public static void SaveReport(string file, string preview)
        {
            var path = Safe.FixedPath(file);
            Safe.Need(Safe.Ignore.Equals(Path.GetExtension(path), ".txt") && !File.Exists(path), "请选择电脑上的新 TXT 文件，不能覆盖已有文件。");
            Safe.WriteNew(path, Safe.Utf8.GetBytes(preview));
        }
    }
}
