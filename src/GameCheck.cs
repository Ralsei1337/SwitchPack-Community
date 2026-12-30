using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SwitchPack
{
    // A finding describes what was seen, not a probability. The PC cannot reproduce a console launch.
    sealed class GameCheck
    {
        internal static readonly string[] Symptoms = { "启动黑屏", "卡死 / 无响应", "闪退 / 意外关闭", "读档时崩溃", "无法启动 / 提示损坏", "联机失败", "画面异常 / 严重掉帧" };
        internal static readonly string[] Contexts = { "只在这一款出现", "多款游戏都异常", "游戏更新后", "更换整合包后", "加装 MOD / 插件后", "暂时不确定" };
        internal static readonly string[] Tests = { "原样复现", "该作不加载 MOD", "该作不加载金手指", "原厂频率", "不加载第三方模块及悬浮插件", "其他正常游戏对照", "手持模式对照" };
        static readonly string[] Steps = {
            "先确认黑屏时 HOME 菜单是否响应、是否还有声音。手持模式正常而仅电视黑屏时，先对照底座、HDMI 和显示设备，不要先改游戏文件。",
            "记录卡死场景和运行时长。确认没有系统更新或写入后重启，测试同一场景。若明显过热，停止测试，检查通风和供电。",
            "记录闪退时刻、版本和触发动作，核对最近一次对应的 Program ID 与错误码。先检查软件损坏，再一次只改变一个条件。",
            "先保护可备份的存档。不要删除或覆盖原存档。核对 DLC 和更新版本；游戏允许时，用另一个本地用户测试新进度，区分读档与启动故障。",
            "在主机「设置 → 数据管理 → 软件管理」检查该作是否有损坏数据。核对正版卡带、虚拟游戏卡和使用资格，不要初始化主机。",
            "先判断能否离线进入主菜单，再确认服务维护状态、版本、会员要求和主机网络测试。不要更改账号或公开网络信息。",
            "用手持与底座模式分别测试同一场景，核对供电、散热和显示设置。优先恢复原厂频率和默认画质，不用超频来掩盖故障。"
        };
        static readonly string[] Scope = {
            "优先核对该作更新、DLC、专属附加文件与软件数据；不要因此重装整个系统。",
            "优先考虑共同因素：存储介质、环境核心、全局插件、供电或温度。先对照不同存储位置的正常软件。",
            "记录更新前后版本，核对附加内容和 MOD 声明支持的版本。Title ID 相同不意味着 Build ID 相同。",
            "先做环境体检，再用双包对比查看旧版和新版的核心、模块和设置。未随包更新的旧文件可能仍在。",
            "从最近一次新增项开始，按其作者说明在已有安全备份的环境做单变量对照。不要整目录删除 contents。",
            "先记录另一个已知正常游戏在相同环境中的表现，再缩小范围。"
        };

        internal sealed class Clue
        {
            internal readonly string Title, Detail;
            internal readonly bool Attention;
            internal Clue(string title, string detail, bool attention) { Title = title; Detail = detail; Attention = attention; }
        }

        internal readonly List<Clue> Findings = new List<Clue>();
        internal readonly Dictionary<int, bool> Trials = new Dictionary<int, bool>();
        internal readonly string Id, Code;
        internal readonly int Symptom, Context, Matched;
        internal readonly bool Scanned, Linked;
        internal readonly string LocalTime;
        internal readonly bool Blocked;
        internal readonly string Label;

        void Add(string title, string detail, bool warning = false) { Findings.Add(new Clue(title, detail, warning)); }

        internal GameCheck(string label, string title, string code, int symptom, int context, GameSnapshot snapshot, CrashEvidence manual, bool blocked)
        {
            Label = label.Trim();
            Id = CrashEvidence.IdOf(title);
            Safe.Need(Id != null || String.IsNullOrWhiteSpace(title), "Title ID 应是 16 位十六进制字符。游戏名请填在上方，未知 ID 可留空。");
            Safe.Need(symptom >= 0 && symptom < Symptoms.Length && context >= 0 && context < Contexts.Length, "请选择现象和发生范围。");
            Symptom = symptom;
            Context = context;
            Blocked = blocked;
            if (blocked)
            {
                Add("先停止主机测试", "当前目标有告警、中断记录或尚未就绪。请先在环境体检核对原因，保留现场。未使用该设备上的游戏文件和日志。", true);
                return;
            }
            Scanned = snapshot != null;
            var matches = snapshot == null || Id == null ? new CrashEvidence[0] : snapshot.Logs.Where(l => l.Id == Id).ToArray();
            Matched = matches.Length;
            bool mismatch = manual != null && manual.Id != null && manual.Id != Id;
            var chosen = manual != null && !mismatch ? manual : matches.FirstOrDefault();
            Linked = chosen != null && Id != null && chosen.Id == Id;
            Code = ErrorBook.Code(code);
            Safe.Need(Code != null || String.IsNullOrWhiteSpace(code), "请填写 2xxx-xxxx 或 0x 开头的 Horizon Result。没有错误码可以留空。");
            if (chosen != null)
            {
                if (Code == null) Code = chosen.Code;
                LocalTime = chosen.Modified.ToString("yyyy-MM-dd HH:mm");
                var origin = chosen == manual ? "手动导入" : "扫描匹配 " + Matched + " 份，采用最近修改的一份";
                Add(Linked ? "报告与目标 ID 一致" : "报告没有 ID · 仅作参考", origin + "。报告错误码：" + (chosen.Code ?? "未识别") +
                    (chosen.Fault == null ? "" : "，异常：" + chosen.Fault) + "。文件修改时间不一定是崩溃时间，请对照实际发生时刻。" +
                    (chosen.Code != null && chosen.Code != Code ? " 手填码与报告不同，下方按手填码解释。" : ""));
            }
            if (mismatch) Add("手动报告不属于当前目标", "Program ID 不一致或没有指定目标，未将这份日志归因给当前游戏。", true);
            if (Code != null)
            {
                var note = ErrorBook.Lookup(Code);
                Add(Code + "  ·  " + (note == null ? "本地库暂未收录" : note.Title),
                    note == null ? "保留完整编号，在任天堂支持查询。不能根据相近号码推断故障。" : note.Advice, true);
            }
            if (Id == null) Add("尚未关联游戏 ID", "游戏名只作本次标记，不能定位文件。输入 16 位 Title ID 或导入含有 Program ID 的报告。当前只做现象和环境排查。");
            else if (snapshot == null) Add("尚未扫描环境", "可选择电脑上的 SD 副本后点「扫描环境」。未扫描不代表没有 MOD 或崩溃日志。");
            if (snapshot != null)
            {
                if (snapshot.CoreIncomplete) Add("核心文件需要核对", "未识别核心版本或未找到非空的配套 romfs 文件。先打开环境体检核实，不能据此判定固件版本。", true);
                if (Id != null)
                {
                    GameFiles files;
                    if (snapshot.Titles.TryGetValue(Id, out files))
                    {
                        Add("同 ID 目录  ·  " + files.Name, "仅确认目录或文件存在，不能证明已启用或冲突。" +
                            (files.Romfs || files.Exefs ? " 核对该作版本与 MOD 适配性，按作者方法对照不加载该作 MOD 的状态。" : "") +
                            (files.Cheats ? " 单独对照不加载金手指的状态，核对游戏更新后的 Build ID。" : ""), true);
                    }
                    else Add("未见同 ID 附加项", "本次范围内没找到同 ID 的 RomFS、ExeFS 或金手指文本。不表示游戏未安装，也不排除全局插件影响。");
                    if (Matched == 0) Add("扫描未匹配到崩溃日志", "卡死或断电可能没有文本报告。其他进程的报告不会被当成本作的错误。");
                }
                if (snapshot.Flags > 0 || snapshot.Overlays > 0 || snapshot.Tuning)
                    Add("全局环境  ·  需实机对照", "自启标志 " + snapshot.Flags + " 个，悬浮组件 " + snapshot.Overlays + " 个。" +
                        (snapshot.Tuning ? "发现调频配置目录，可先对照原厂频率。" : "") + " 存在不等于运行中；先记录当前状态，再逐项排除。");
                if (snapshot.Skipped > 0 || snapshot.Limited) Add("扫描覆盖有限", "有未能识别的文本或达到了扫描上限，未把缺少证据视作正常。", true);
            }
            Add("主机复测  ·  " + Symptoms[Symptom], Steps[Symptom]);
            Add("缩小范围  ·  " + Contexts[Context], Scope[Context]);
        }

        internal void Record(int test, bool normal)
        {
            Safe.Need(!Blocked && test >= 0 && test < Tests.Length, "当前不可记录该项复测。");
            Trials[test] = normal;
        }

        internal string Comparison()
        {
            if (Blocked) return "目标未就绪，不建议继续复测。";
            bool baseline;
            if (!Trials.TryGetValue(0, out baseline)) return "先记录原样复现结果。每次只改变一个条件，并保持同一场景。";
            if (baseline) return "原样未复现。暂时不能判断哪个条件有影响，请记录触发场景。";
            var changed = Trials.Where(t => t.Value && t.Key != 5).OrderBy(t => t.Key).Select(t => Tests[t.Key]).ToArray();
            bool other;
            var scope = Trials.TryGetValue(5, out other) ? (other ? "另一款正常，优先核对本作。" : "另一款也异常，优先检查共同环境。") : "";
            return scope + (changed.Length == 0 ? "原样异常，尚无恢复正常的单变量对照。" : "以下条件下恢复正常：" + String.Join("、", changed) + "。这是相关线索，建议重复同场景确认，不是确定根因。");
        }

        // Deliberately omit free text, file paths, Title IDs, timestamps, device IDs and raw logs.
        internal string Report()
        {
            var result = new StringBuilder("SwitchPack · 游戏排障单（只读分析，不代表实机结论）\r\n");
            result.AppendLine(Symptoms[Symptom] + " / " + Contexts[Context]);
            result.AppendLine((Scanned ? "已扫描" : "未扫描") + "，同 ID 报告 " + Matched + " 份。");
            foreach (var clue in Findings) result.AppendLine("\r\n" + clue.Title + "\r\n" + clue.Detail);
            foreach (var item in Trials.OrderBy(x => x.Key)) result.AppendLine(Tests[item.Key] + "：" + (item.Value ? "正常" : "仍异常"));
            result.AppendLine(Comparison());
            return result.ToString();
        }
    }
}
