using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SwitchPack
{
    // Entries are guidance, not a diagnosis. Article IDs refer to Nintendo Support (US); AMS refers to libvapours.
    sealed class ErrorNote
    {
        internal readonly string Code, Title, Advice, Source;
        readonly string last;

        internal ErrorNote(string code, string title, string advice, string reference)
        {
            string[] ends = code.Split('~');
            Code = ends[0];
            last = ends.Last();
            Title = title;
            Advice = advice;
            Source = reference.StartsWith("AMS", StringComparison.Ordinal) ? reference : "任天堂支持 · " + reference;
        }

        internal bool Range { get { return Code != last; } }
        internal string Label { get { return Range ? Code + " ～ " + last : Code; } }
        internal bool Matches(string code) { return String.CompareOrdinal(Code, code) <= 0 && String.CompareOrdinal(last, code) >= 0; }
        internal bool Contains(string text)
        {
            return (Label + Title + Advice + Source).Replace(" ", "").IndexOf(text.Replace(" ", ""), StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    static class ErrorBook
    {
        const string Storage = "先确认没有中断事务，保护存档。到主机「设置 → 数据管理 → 软件管理」选择该作，检查损坏的数据。不要删存档或格式化。";
        const string Restart = "记录发生步骤。确认没有写入或中断任务后正常重启，核对系统与软件版本。若在多款软件或主菜单反复出现，请联系官方支持。";
        const string Network = "在允许联网的正常使用环境检查连接测试和官方服务状态，重启路由器后再试。不要公开账号、IP 或网络设置。";
        static readonly string[] Faults = { "未定义指令 · Undefined Instruction", "指令访问异常 · Instruction Abort", "数据访问异常 · Data Abort",
            "对齐异常 · Alignment Fault", "调试器已附加 · Debugger Attached", "断点 · Break Point", "程序中止 · User Break",
            "调试中断 · Debugger Break", "未定义系统调用 · Undefined System Call", "内存系统异常 · Memory System Error" };
        internal static readonly ErrorNote[] Entries = Build();

        static ErrorNote[] Build()
        {
            var list = new List<ErrorNote> {
                new ErrorNote("2002-0001", "文件系统 · 路径未找到", "对照发生步骤检查相关文件是否缺失或移动。路径未找到不等于 SD 卡损坏。", "AMS · fs"),
                new ErrorNote("2002-0002", "软件启动、归档或删除时异常", Storage, "54201"),
                new ErrorNote("2002-0007~2002-0008", "下载或重新下载异常", Storage, "22753"),
                new ErrorNote("2002-2000~2002-2499", "microSD 访问异常", "优先保护数据；停止写卡，关机后核对卡与读卡器。若读卡反复报错，保留原卡，先寻求数据恢复或售后帮助。", "27693"),
                new ErrorNote("2002-2500~2002-2999", "游戏卡读取异常", "区分实体游戏卡和 microSD。关机后检查卡带和卡槽外观，换一张已知正常的正版卡带对照；不要使用液体或金属工具。", "AMS · fs"),
                new ErrorNote("2002-3500~2002-3999", "系统存储访问异常 · MMC", "不一定是外置卡。停止反复写入，保护现有数据；若重启后仍在开机或多款软件中报错，请联系官方支持。", "AMS · fs / 任天堂 27005"),
                new ErrorNote("2002-4153", "内容校验失败 · 软件数据", Storage + " 如果只在单个游戏发生，先核对更新数据。不能仅凭此码认定存档损坏。", "AMS · fs / 任天堂 27080"),
                new ErrorNote("2002-4000~2002-4263", "软件数据检查异常", Storage, "27080"),
                new ErrorNote("2002-4301~2002-4500", "启动、amiibo 或用户转移异常", "记录具体发生点。若正进行用户或存档转移，请先按任天堂转移指引处理，勿初始化主机或自行清理数据。", "22768"),
                new ErrorNote("2002-4501~2002-4535", "下载内容数据异常", Storage + " 请从官方渠道核对下载与可用空间。", "22629"),
                new ErrorNote("2005-0003", "软件下载或存储异常", "核对可用空间和下载目标。下载期间不要移除 microSD。" + Storage, "22393"),
                new ErrorNote("2005-0004", "启动游戏时读取失败", Storage, "27793"),
                new ErrorNote("2005-0005", "开机或运行时存储异常", "记录是否能进入主菜单，关机后核对 microSD 状态。重复失败请联系官方支持，不要尝试格式化。", "26930"),
                new ErrorNote("2011-0301", "系统运行错误", Restart, "22376"),
                new ErrorNote("2016-0601~2016-0602", "软件无法启动", "核对主机系统、软件更新和使用资格，确认实体卡或虚拟游戏卡状态。" + Storage, "26953"),
                new ErrorNote("2016-0641", "游戏启动检查未通过", "核对主机系统与游戏要求，确认游戏和追加内容版本。" + Storage, "27004"),
                new ErrorNote("2101-0002", "主机使用中报错", Restart, "28090"),
                new ErrorNote("2110-2000~2110-2899", "连接网络失败", "确认无线网络名称、密码与信号。" + Network, "22263"),
                new ErrorNote("2110-2900~2110-2999", "网络连接或地址获取异常", Network, "22277"),
                new ErrorNote("2110-3127", "网络连接 · DNS 解析", "核对 DNS 配置是否适合当前网络。" + Network, "22567"),
                new ErrorNote("2123-1502", "联网、下载或启动下载版软件异常", "确认服务可用后重试下载，检查是否卡在更新。" + Network, "55529"),
                new ErrorNote("2155-8007", "在线功能不可用", Network, "42264"),
                new ErrorNote("2162-0002", "系统异常退出或死机", Restart, "22596"),
                new ErrorNote("2168-0099", "崩溃报告不完整", "保留发生时刻、复现步骤与屏幕上的完整错误码。报告缺失不能排除故障。", "AMS · creport"),
                new ErrorNote("2618-0516", "联机匹配 · NAT 类型", "检查主机连接测试中的 NAT 类型，区分仅和某位玩家失败还是所有联机都失败。请向网络服务商咨询，不要关闭防火墙。", "25855"),
                new ErrorNote("2813-0055", "下载序号未到使用时间或已过期", "检查发售时间、有效期与对应商店地区。保留购买凭证，勿向他人提供兑换码。", "27056")
            };
            for (int i = 0; i < Faults.Length; ++i)
                list.Add(new ErrorNote("2168-000" + i, Faults[i], "此名称是 Atmosphère 崩溃分类，不代表硬件已坏。先对照 Program ID 和复现时刻，再单独测试原厂频率、无该作 MOD 和无第三方插件的状态。" +
                    (i == 2 ? " 若在正常环境也反复闪退，检查软件数据并联系官方支持。" : ""), "AMS · creport" + (i == 2 ? " / 任天堂 22518" : "")));
            return list.ToArray();
        }

        // Horizon Result is module:9 + description:13. An eShop code is NOT necessarily a Horizon Result.
        internal static string Code(string input)
        {
            if (String.IsNullOrWhiteSpace(input) || input.Length > 48) return null;
            var text = input.Trim().Replace('－', '-').Replace('–', '-').Replace('—', '-');
            text = new string(text.Select(c => c >= '０' && c <= '９' ? (char)(c - '０' + '0') : c).ToArray());
            if (Regex.IsMatch(text, @"\A0[xX][0-9a-fA-F]{1,8}\z"))
            {
                uint result = UInt32.Parse(text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                if (result > 0x3fffff || (result & 511) == 0) return null;
                return (2000 + (result & 511)).ToString(CultureInfo.InvariantCulture) + "-" + (result >> 9).ToString("D4", CultureInfo.InvariantCulture);
            }
            Match match = Regex.Match(text, @"\A(2[0-9]{3}) *-? *([0-9]{4})\z");
            return match.Success ? match.Groups[1].Value + "-" + match.Groups[2].Value : null;
        }

        internal static ErrorNote Lookup(string code)
        {
            return code == null || !Regex.IsMatch(code, @"\A2[0-9]{3}-[0-9]{4}\z") ? null : Entries.Where(n => n.Matches(code)).OrderBy(n => n.Range).FirstOrDefault();
        }

        internal static IEnumerable<ErrorNote> Search(string input)
        {
            var code = Code(input);
            if (code == null) return Entries.Where(n => n.Contains(input));
            var item = Lookup(code);
            return item == null ? new ErrorNote[0] : new[] { item };
        }
    }
}
