using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Globalization;

namespace SwitchPack
{
    class History
    {
        internal string Pending, Last;
        internal int Number;
        internal string Key
        {
            get
            {
                return Number.ToString(CultureInfo.InvariantCulture) + "/" + Last + "/" + Pending;
            }
        }
    }

    // Same-volume file moves only. Staged files and backups have numeric names and
    // never become an active second configuration or an executable search path.
    sealed class Store
    {
        public const string Area = "SwitchPack.Rollback";
        public const long Reserve = 128 * Safe.MiB;
        readonly Medium disk;
        readonly Action<int, string> report;
        readonly CancellationToken token;
        static readonly Regex IdPattern = new Regex(@"^[0-9]{7}-[0-9a-f]{10}$");
        static bool HashOrEmpty(string s)
        {
            return s == "-" || Regex.IsMatch(s, "^[0-9a-f]{64}$");
        }

        static string Dir(string id)
        {
            Safe.Need(IdPattern.IsMatch(id), "记录编号异常。");
            return Area + "/" + id + "/";
        }

        static string Slot(string id, int ix, bool old)
        {
            return Dir(id) + (old ? "old/" : "new/") + ix.ToString("D5", CultureInfo.InvariantCulture);
        }

        public Store(Medium target, Action<int, string> log, CancellationToken cancel)
        {
            disk = target;
            report = log;
            token = cancel;
        }

        static bool Present(Medium card, string rel)
        {
            string p = card.At(rel);
            Safe.Need(!Directory.Exists(p), "发现同名目录，停止交换。");
            return File.Exists(p);
        }

        string Digest(string rel)
        {
            if (!Present(disk, rel))
                return "-";
            var path = disk.At(rel);
            Safe.Need(new FileInfo(path).Length <= 192L * Safe.MiB, "现有文件过大，不能安全比较。");
            return Safe.HashFile(path);
        }

        void Stage(string rel, byte[] data)
        {
            disk.Check(false);
            Safe.WriteNew(disk.At(rel), data);
        }

        void Step(string from, string to)
        {
            disk.Check(false);
            string source = disk.At(from), target = disk.At(to);
            Safe.Need(File.Exists(source) && !File.Exists(target) && !Directory.Exists(target), "交换期间文件状态改变。");
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            disk.Check(false);
            File.Move(disk.At(from), disk.At(to));
        }

        public static History Read(Medium card)
        {
            var h = new History();
            var home = card.At(Area);
            if (!Directory.Exists(home))
            {
                Safe.Need(!File.Exists(home), "回退目录异常。");
                return h;
            }

            foreach (var path in Directory.GetDirectories(home).OrderBy(x => x, StringComparer.Ordinal))
            {
                Safe.Plain(path);
                var id = Path.GetFileName(path);
                if (!IdPattern.IsMatch(id))
                    continue;
                var prefix = Dir(id);
                h.Number = Math.Max(h.Number, Int32.Parse(id.Substring(0, 7), CultureInfo.InvariantCulture));
                if (!Present(card, prefix + "started"))
                    continue;
                bool done = Present(card, prefix + "committed"), reversed = Present(card, prefix + "reverted");
                Safe.Need(!(done && reversed), "回退记录互相矛盾。");
                if (done)
                    h.Last = id;
                else if (!reversed)
                {
                    Safe.Need(h.Pending == null, "多条未完成记录，请保留现场。");
                    h.Pending = id;
                }
            }

            return h;
        }

        static string Rows(List<Item> list)
        {
            return String.Join("\n", list.Select(r => r.Before + "\t" + r.After + "\t" + r.Path));
        }

        static void ValidateRow(Item row, HashSet<string> keys)
        {
            string p = row.Path;
            Safe.Need(p.Length <= 168 && p == Safe.Member(p) && Layout.Classify(p) != Group.Protected && keys.Add(p), "发现受保护或无效的更改路径。");
            Safe.Need(HashOrEmpty(row.Before) && HashOrEmpty(row.After) && row.Before != row.After, "无效的文件指纹记录。");
        }

        List<Item> ReadRows(string id)
        {
            var raw = Safe.SmallText(disk.At(Dir(id) + "files.tsv"), 16 * 1024 * 1024);
            Safe.Need(Safe.HashText(raw) == Safe.SmallText(disk.At(Dir(id) + "digest"), 72), "回退清单损坏，已停止。");
            var result = new List<Item>();
            var keys = new HashSet<string>(Safe.Ignore);
            foreach (string line in raw.Split('\n'))
            {
                string[] a = line.Split('\t');
                Safe.Need(a.Length == 3 && result.Count < 50000, "回退记录数量或格式异常。");
                var item = new Item
                {
                    Path = a[2],
                    Before = a[0],
                    After = a[1]
                };
                ValidateRow(item, keys);
                result.Add(item);
            }

            return result;
        }

        public Plan UndoPlan()
        {
            disk.Check(false);
            var h = Read(disk);
            Safe.Need(h.Last != null && h.Pending == null, "没有可撤销的已提交操作。");
            var plan = new Plan
            {
                Target = disk,
                Snapshot = h.Key
            };
            var rows = ReadRows(h.Last);
            for (int i = 0; i < rows.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var r = rows[i];
                string backup = Slot(h.Last, i, true);
                Safe.Need(Digest(r.Path) == r.After, "换包后有文件被改动，不自动覆盖。请先保留当前文件：" + r.Path);
                Safe.Need(Digest(backup) == r.Before, "卡内旧副本缺失或损坏，已停止。");
                long len = r.Before == "-" ? 0 : new FileInfo(disk.At(backup)).Length;
                plan.Items.Add(new Item { Path = r.Path, Kind = Layout.Classify(r.Path), Before = r.After, After = r.Before, Length = len, Why = "恢复上一版本", Mode = r.Before == "-" ? ActionKind.Park : r.After == "-" ? ActionKind.Add : ActionKind.Update });
                plan.Needed += ((len + 65535) / 65536) * 65536;
            }

            return plan;
        }

        void RollBack(string id)
        {
            string prefix = Dir(id);
            Safe.Need(Read(disk).Pending == id, "中断状态已经变化。");
            var rows = ReadRows(id);
            // Check every slot before moving anything. External edits must never be lost.
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                string active = Digest(r.Path), old = Digest(Slot(id, i, true)), next = Digest(Slot(id, i, false));
                bool untouched = old == "-" && active == r.Before && next == r.After;
                bool between = old == r.Before && active == "-" && next == r.After;
                bool applied = old == r.Before && active == r.After && next == "-";
                Safe.Need(untouched || between || applied, "文件状态与中断记录不一致，未强制还原：" + r.Path);
            }

            disk.Check(true);
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                var r = rows[i];
                string old = Slot(id, i, true), next = Slot(id, i, false);
                if (r.After != "-" && !Present(disk, next))
                    Step(r.Path, next);
                if (Present(disk, old))
                    Step(old, r.Path);
                Safe.Need(Digest(r.Path) == r.Before, "回退未通过核对，请暂停使用该卡。");
            }

            Stage(prefix + "reverted", new byte[] { 1 });
        }

        public static bool Enough(long free, Plan p)
        {
            return free > p.Needed + Reserve + p.Changes * 4096L;
        }

        public string Commit(Plan plan, string confirmation, string recoveryId = null)
        {
            Safe.Need(disk.Writable && String.Equals(confirmation, disk.Root.Substring(0, 2), StringComparison.OrdinalIgnoreCase), "尚未确认盘符，或当前卷只读。");
            using (var m = new Mutex(false, @"Local\SwitchPackSD00OperationV1"))
            {
                bool held = false;
                try
                {
                    try
                    {
                        held = m.WaitOne(0);
                    }
                    catch (AbandonedMutexException)
                    {
                        held = true;
                    }

                    Safe.Need(held, "另一个换包进程正在运行。");
                    var actual = disk as WindowsCard;
                    if (actual != null)
                        actual.CheckFresh();
                    else
                        disk.Check(true);
                    var state = Read(disk);
                    if (recoveryId != null)
                    {
                        Safe.Need(plan == null && recoveryId == state.Pending, "中断状态已改变。");
                        RollBack(recoveryId);
                        return "已撤销未完成的更改，请安全弹出。";
                    }

                    Safe.Need(state.Pending == null, "上一次事务尚未完成，请先核对回退记录。");
                    Safe.Need(plan != null && plan.Target == disk && plan.Snapshot == state.Key, "预览已过期，请刷新。");
                    return Apply(plan, state);
                }
                finally
                {
                    if (held)
                        m.ReleaseMutex();
                }
            }
        }

        string Apply(Plan plan, History state)
        {
            var rows = plan.Items.Where(r => r.Changes).OrderBy(r => Safe.Ignore.Equals(r.Path, "atmosphere/package3") ? 1 : 0).ToList();
            if (plan.PauseOnly)
                Safe.Need(plan.Input == null && rows.Count == 1 && rows[0].Mode == ActionKind.Park && rows[0].After == "-" &&
                    Layout.Flag(rows[0].Path) && Layout.Classify(rows[0].Path) == Group.Module && new FileInfo(disk.At(rows[0].Path)).Length <= ModuleInfo.MaxFlag,
                    "单项暂停只允许暂存一个已识别的自启标志。");
            // For undo, the journal slot order is already the order of the original commit.
            Safe.Need(rows.Count > 0 && rows.Count < 50000 && state.Number < 9999999, "没有可执行的更改或已达到数量限制。");
            Safe.Need(Enough(disk.Space, plan), "空间不足。需容纳暂存文件，并至少保留 128 MiB。");
            var keys = new HashSet<string>(Safe.Ignore);
            var slots = new Dictionary<string, int>(Safe.Ignore);
            report(-1, "再次核对目标文件…");
            for (int i = 0; i < rows.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var r = rows[i];
                ValidateRow(r, keys);
                slots[r.Path] = i;
                Safe.Need(Digest(r.Path) == r.Before, "原卡内容已改变，请刷新重新预览：" + r.Path);
            }

            disk.Check(true);
            token.ThrowIfCancellationRequested();
            foreach (var r in rows)
            {
                Safe.Join(disk.Root, r.Path);
            }

            var id = (state.Number + 1).ToString("D7", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 10);
            var dir = Dir(id);
            Safe.Need(!Directory.Exists(disk.At(dir)), "回退目录名称冲突。");
            Directory.CreateDirectory(disk.At(dir + "new"));
            Directory.CreateDirectory(disk.At(dir + "old"));
            string raw = Rows(rows);
            Stage(dir + "files.tsv", Safe.Utf8.GetBytes(raw));
            Stage(dir + "digest", Safe.Utf8.GetBytes(Safe.HashText(raw)));
            Safe.Need(Rows(ReadRows(id)) == raw, "暂存清单校验失败。");
            int wrote = 0;
            if (plan.Input != null)
            {
                var wanted = rows.Where(r => r.After != "-").Select(r => r.Source).ToList();
                plan.Input.Replay(wanted, (item, b) =>
                {
                    Stage(Slot(id, slots[item.Path], false), b);
                    if (++wrote % 8 == 0 || wrote == wanted.Count)
                        report(8 + wrote * 39 / wanted.Count, "暂存并保护原件  " + wrote + " / " + wanted.Count);
                }, token);
            }
            else if (!plan.PauseOnly)
            {
                Safe.Need(state.Last != null, "没有回退来源。");
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i].After != "-")
                    {
                        token.ThrowIfCancellationRequested();
                        var from = disk.At(Slot(state.Last, i, true));
                        Safe.Need(new FileInfo(from).Length <= 192L * Safe.MiB, "旧副本过大。");
                        Stage(Slot(id, i, false), File.ReadAllBytes(from));
                    }
            }

            for (int i = 0; i < rows.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var r = rows[i];
                disk.Check(false);
                Safe.Need(Digest(Slot(id, i, false)) == r.After && Digest(r.Path) == r.Before, "回读不一致，原文件尚未交换。");
                if (i % 8 == 0)
                    report(48 + i * 26 / rows.Count, "核对写入副本  " + (i + 1) + " / " + rows.Count);
            }

            disk.Check(true);
            token.ThrowIfCancellationRequested();
            report(75, "正在提交，请不要断开设备…");
            Stage(dir + "started", new byte[] { 1 });
            try
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    Safe.Need(Digest(r.Path) == r.Before, "数据在提交时发生变化。");
                    if (r.Before != "-")
                        Step(r.Path, Slot(id, i, true));
                    if (r.After != "-")
                        Step(Slot(id, i, false), r.Path);
                    Safe.Need(Digest(r.Path) == r.After && Digest(Slot(id, i, true)) == r.Before, "提交校验不符，请检查介质。");
                    if (i % 8 == 0)
                        report(76 + i * 22 / rows.Count, "交换文件  " + (i + 1) + " / " + rows.Count);
                }

                disk.Check(true);
                Stage(dir + "committed", new byte[] { 1 });
            }
            catch (IOException ex)
            {
                throw new IOException("设备写入中断。先保留现场，不要启动主机或移除回退目录。", ex);
            }
            catch (Exception err)
            {
                try
                {
                    disk.Check(true);
                    RollBack(id);
                }
                catch
                {
                    throw new InvalidDataException("提交中止。请先保留卡上文件，重新检测后核对中断记录。", err);
                }

                throw new InvalidDataException("未完成，已回退本次更改。" + err.Message, err);
            }

            report(100, "完成");
            return "已核对并交换 " + rows.Count + " 个文件。旧文件保存在卡内 " + Area + "/" + id + "，请安全弹出。";
        }
    }
}
