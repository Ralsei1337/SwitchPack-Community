using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SwitchPack
{
    // Only recognized fields are retained. Never read process dumps, screenshots, save data or game binaries.
    sealed class CrashEvidence
    {
        internal string Id, Code, Fault;
        internal DateTime Modified;
        static readonly Regex Label = new Regex(@"^\s*(program\s*id|title\s*id|program|result(?:\s*code)?|error(?:\s*code)?|exception(?:\s*type)?|type)\s*[:：=]\s*(.*?)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly string[] Types = { "Data Abort", "Instruction Abort", "Undefined Instruction", "Alignment Fault", "User Break", "Memory System Error", "Undefined System Call", "Break Point", "Debugger Break", "Debugger Attached" };

        internal static string IdOf(string input)
        {
            var text = (input ?? "").Trim();
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text.Substring(2);
            return Regex.IsMatch(text, @"\A[0-9a-fA-F]{16}\z") ? text.ToUpperInvariant() : null;
        }

        static void Set(ref string field, string value)
        {
            if (value == null) return;
            Safe.Need(field == null || field == value, "报告里有冲突的编号或多个故障，请只提供一次崩溃的记录。");
            field = value;
        }

        internal static CrashEvidence Parse(string text)
        {
            Safe.Need(text != null && text.Length <= 32768 && text.IndexOf('\0') < 0, "不是受支持的文本报告。");
            var crash = new CrashEvidence();
            foreach (var line in text.Split('\n'))
            {
                if (line.Length > 300) continue;
                Match field = Label.Match(line);
                if (!field.Success) continue;
                string key = field.Groups[1].Value.ToLowerInvariant(), value = field.Groups[2].Value;
                if (key.StartsWith("program") || key.StartsWith("title")) Set(ref crash.Id, IdOf(value));
                else if (key.StartsWith("error") || key.StartsWith("result"))
                {
                    // Only inspect a result field, never a stack address, process ID or arbitrary hex token.
                    var pair = Regex.Match(value, @"\A(0[xX][a-fA-F0-9]{1,8})\s*\((2[0-9]{3}-[0-9]{4})\)\z");
                    bool reversed = !pair.Success;
                    if (reversed) pair = Regex.Match(value, @"\A(2[0-9]{3}-[0-9]{4})\s*\((0[xX][a-fA-F0-9]{1,8})\)\z");
                    if (pair.Success)
                    {
                        var decoded = ErrorBook.Code(pair.Groups[reversed ? 2 : 1].Value);
                        Safe.Need(decoded != null && decoded == pair.Groups[reversed ? 1 : 2].Value, "报告中的 Result 无效或与显示码不一致。");
                        Set(ref crash.Code, decoded);
                    }
                    else Set(ref crash.Code, ErrorBook.Code(value));
                }
                else Set(ref crash.Fault, Types.FirstOrDefault(t => Safe.Ignore.Equals(t.Replace(" ", ""), value.Replace(" ", ""))));
            }
            Safe.Need(crash.Code != null || crash.Fault != null, "未识别 Result、错误码或异常类型。仅支持单份文本报告，也可手动输入错误码。");
            return crash;
        }

        internal static CrashEvidence OpenLocal(string path) { return Read(Safe.FixedPath(path)); }
        internal static CrashEvidence Read(string file)
        {
            var ext = Path.GetExtension(file);
            Safe.Need(Safe.Ignore.Equals(ext, ".log") || Safe.Ignore.Equals(ext, ".txt"), "只接受 .log 或 .txt 文本，不读取二进制转储。");
            Safe.Plain(file);
            using (var stream = File.OpenRead(file))
            {
                Safe.Need(stream.Length > 0 && stream.Length <= 4 * Safe.MiB, "报告为空或超过 4 MiB。");
                var bytes = Safe.Read(stream, (int)Math.Min(32768, stream.Length));
                int length = bytes.Length;
                if (length < stream.Length) length = Array.LastIndexOf(bytes, (byte)'\n') + 1;
                string data;
                try { data = Safe.Utf8.GetString(bytes, 0, length).TrimStart('\uFEFF'); }
                catch (DecoderFallbackException) { throw new InvalidDataException("请使用 UTF-8 文本报告。"); }
                var crash = Parse(data);
                crash.Modified = File.GetLastWriteTime(file);
                return crash;
            }
        }
    }

    sealed class GameFiles
    {
        internal bool Romfs, Exefs, Cheats;
        internal string Name { get { return String.Join("、", new[] { Romfs ? "RomFS" : null, Exefs ? "ExeFS" : null, Cheats ? "金手指文本" : null }.Where(x => x != null)); } }
    }

    sealed class GameSnapshot
    {
        internal readonly Dictionary<string, GameFiles> Titles = new Dictionary<string, GameFiles>(Safe.Ignore);
        internal readonly List<CrashEvidence> Logs = new List<CrashEvidence>();
        internal int Skipped;
        internal bool Limited;
        internal bool CoreIncomplete, Tuning;
        internal int Flags, Overlays;
        internal string[] Ids
        {
            get { return Logs.Select(l => l.Id).Where(id => id != null).Concat(Titles.Keys.OrderBy(s => s)).Distinct(Safe.Ignore).ToArray(); }
        }

        static bool ContainsFile(Medium target, string relative, string mask, CancellationToken stop)
        {
            var path = target.At(relative);
            if (!Directory.Exists(path)) return false;
            foreach (var entry in Directory.EnumerateFiles(path, mask))
            {
                stop.ThrowIfCancellationRequested();
                Safe.Plain(entry);
                if (mask == "*" || Safe.Ignore.Equals(Path.GetExtension(entry), ".txt")) return true;
            }
            return false;
        }

        internal static GameSnapshot Scan(Medium target, History history, Inventory inv, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested();
            Safe.Need(target != null && (target.IsCopy || target.Writable) && history != null && history.Pending == null && inv != null,
                "目标未就绪或有告警、中断记录，不能扫描。请先回到环境体检。");
            target.Check(false);
            var check = Store.Read(target);
            Safe.Need(check.Pending == null && check.Key == history.Key, "目标记录有变化，请重新检查设备。");
            var result = new GameSnapshot { CoreIncomplete = !inv.Romfs || inv.Version == null, Flags = inv.Flags, Overlays = inv.Overlays, Tuning = inv.Overclock };
            var root = target.At("atmosphere/contents");
            if (Directory.Exists(root))
            {
                int visited = 0;
                foreach (var path in Directory.EnumerateDirectories(root))
                {
                    stop.ThrowIfCancellationRequested();
                    if (++visited > 1024) { result.Limited = true; break; }
                    string name = Path.GetFileName(path), id = CrashEvidence.IdOf(name);
                    if (id == null || name.Length != 16) continue;
                    Safe.Plain(path);
                    string prefix = "atmosphere/contents/" + id + "/";
                    var row = new GameFiles {
                        Romfs = Directory.Exists(target.At(prefix + "romfs")) || File.Exists(target.At(prefix + "romfs.bin")),
                        Exefs = Directory.Exists(target.At(prefix + "exefs")) || File.Exists(target.At(prefix + "exefs.nsp")),
                        Cheats = ContainsFile(target, prefix + "cheats", "*.txt", stop)
                    };
                    if (row.Romfs || row.Exefs || row.Cheats) result.Titles[id] = row;
                }
            }
            var reports = target.At("atmosphere/crash_reports");
            if (Directory.Exists(reports))
            {
                var paths = new List<FileInfo>();
                int visited = 0;
                foreach (var path in Directory.EnumerateFiles(reports))
                {
                    stop.ThrowIfCancellationRequested();
                    if (++visited > 2048) { result.Limited = true; break; }
                    if (!Safe.Ignore.Equals(Path.GetExtension(path), ".log") && !Safe.Ignore.Equals(Path.GetExtension(path), ".txt")) continue;
                    Safe.Plain(path);
                    paths.Add(new FileInfo(target.At("atmosphere/crash_reports/" + Path.GetFileName(path))));
                }
                if (paths.Count > 64) result.Limited = true;
                foreach (var info in paths.OrderByDescending(p => p.LastWriteTimeUtc).Take(64))
                {
                    stop.ThrowIfCancellationRequested();
                    try { result.Logs.Add(CrashEvidence.Read(info.FullName)); }
                    catch (InvalidDataException) { result.Skipped++; }
                    catch (IOException) { result.Skipped++; }
                    catch (UnauthorizedAccessException) { result.Skipped++; }
                }
            }
            stop.ThrowIfCancellationRequested();
            target.Check(false);
            var after = Store.Read(target);
            Safe.Need(after.Pending == null && after.Key == history.Key, "扫描期间目标有变化，已丢弃结果。");
            return result;
        }
    }
}
