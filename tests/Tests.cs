using System;
using System.Text;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;

namespace SwitchPack
{
    // No physical drive or device APIs in these tests. Only a unique local scratch directory.
    sealed class FakeMedium : Medium
    {
        internal bool Connected = true;
        internal FakeMedium(string path) : base(path)
        {
            Capacity = 64L * 1024 * Safe.MiB;
            Space = 4L * 1024 * Safe.MiB;
            Format = "FAT32";
        }

        // Keep the observation at selection separate from the one at each write checkpoint.
        internal VolumeReading Current = new VolumeReading(false, 0, new ushort[] { 2 });
        internal void Observe(VolumeReading reading)
        {
            Current = reading;
            Block = reading.Reason;
            OfferWarning(reading);
        }

        public override void Check(bool write)
        {
            if (!Connected)
                throw new IOException("Detached");
            if (write)
                ValidateWriteStatus(Current);
        }
    }

    static class Tests
    {
        static int passed;
        static string home;
        static CancellationToken none = CancellationToken.None;
        static void Log(int n, string s)
        {
        }

        static void Assert(bool check, string label)
        {
            if (!check)
                throw new Exception("FAILED: " + label);
            Console.WriteLine("  ok   " + label);
            passed++;
        }

        static void Refuse(Action action, string label)
        {
            bool stopped = false;
            try
            {
                action();
            }
            catch (Exception ex)
            {
                if (!(ex is InvalidDataException || ex is IOException || ex is OperationCanceledException || ex is UnauthorizedAccessException))
                    throw;
                stopped = true;
            }

            Assert(stopped, label);
        }

        static byte[] B(string s)
        {
            return Encoding.UTF8.GetBytes(s);
        }

        static void Write(string root, string rel, byte[] buf)
        {
            string file = Safe.Join(root, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllBytes(file, buf);
        }

        static string Read(Medium card, string path)
        {
            return File.ReadAllText(card.At(path));
        }

        static byte[] Header(byte sample)
        {
            var b = new byte[1048576];
            B("PK31").CopyTo(b, 0);
            B("FSS0").CopyTo(b, 32);
            b[59] = 1;
            b[58] = 10;
            b[57] = sample;
            b[60] = 42;
            return b;
        }

        static void PackZip(string path, Dictionary<string, byte[]> entries)
        {
            using (var z = ZipFile.Open(path, ZipArchiveMode.Create))
                foreach (var item in entries)
                    using (var o = z.CreateEntry(item.Key).Open())
                        o.Write(item.Value, 0, item.Value.Length);
        }

        static Package Load(string p)
        {
            return Package.Load(p, Log, none);
        }

        static Plan PlanFor(Medium d, Package p, Options o)
        {
            return Plan.Make(d, p, o, none);
        }

        const string OldFlag = "atmosphere/contents/0100000000000123/flags/boot2.flag";
        const string NewFlag = "atmosphere/contents/0100000000000124/flags/boot2.flag";
        static Dictionary<string, byte[]> Fixture()
        {
            return new Dictionary<string, byte[]>
            {
                {
                    "atmosphere/package3",
                    Header(2)
                },
                {
                    "atmosphere/stratosphere.romfs",
                    B("new")
                },
                {
                    "atmosphere/hbl.nsp",
                    B("library")
                },
                {
                    "switch/Tool/Tool.nro",
                    B("new-app")
                },
                {
                    "switch/newapp.nro",
                    B("add")
                },
                {
                    "switch/.overlays/FPS.ovl",
                    B("menu")
                },
                {
                    "config/example/user.ini",
                    B("new-prefs")
                },
                {
                    "config/horizon-oc/kip/current.ini",
                    B("new-freq")
                },
                {
                    "SaltySD/plugins/FPSLocker/display.dat",
                    B("display")
                },
                {
                    "themes/theme.nxtheme",
                    B("theme")
                },
                {
                    "atmosphere/contents/0100111111111111/cheats/test.txt",
                    B("game-settings")
                },
                {
                    NewFlag,
                    new byte[0]
                },
                {
                    "atmosphere/contents/0100000000000124/exefs.nsp",
                    B("optional")
                },
                {
                    "bootloader/update.bin",
                    B("boot")
                },
                {
                    "bootloader/sys/nyx.bin",
                    B("gui")
                },
                {
                    "bootloader/hekate_ipl.ini",
                    B("unwanted boot")
                },
                {
                    "emuMMC/SD00/eMMC/00",
                    B("NEVER")
                },
                {
                    "Nintendo/Contents/test.bin",
                    B("NEVER")
                },
                {
                    "switch/game/assets/game.dat",
                    B("NEVER")
                },
                {
                    "switch/Checkpoint/saves/demo/game.bin",
                    B("NEVER")
                },
                {
                    "JKSV/demo/data.bin",
                    B("NEVER")
                },
                {
                    "config/Example/password.ini",
                    B("NEVER")
                },
                {
                    "switch/prod.keys",
                    B("mock")
                },
                {
                    "boot.dat",
                    B("mock")
                },
                {
                    "tools/run.exe",
                    B("mock")
                },
                {
                    "atmosphere/automatic_backups/secret.bin",
                    B("mock")
                }
            };
        }

        static FakeMedium Card(string name)
        {
            var dir = Safe.Join(home, name);
            Directory.CreateDirectory(dir);
            var disk = new FakeMedium(dir);
            Write(dir, "atmosphere/package3", Header(1));
            Write(dir, "atmosphere/stratosphere.romfs", B("old"));
            Write(dir, OldFlag, new byte[0]);
            Write(dir, "switch/Tool/Tool.nro", B("myapp"));
            Write(dir, "switch/game/assets/game.dat", B("mygame"));
            Write(dir, "switch/Checkpoint/saves/demo/game.bin", B("mysave"));
            Write(dir, "config/horizon-oc/kip/current.ini", B("myfreq"));
            Write(dir, "config/example/user.ini", B("mine"));
            Write(dir, "bootloader/hekate_ipl.ini", B("myboot"));
            Write(dir, "emuMMC/SD00/eMMC/00", B("mydisk"));
            Write(dir, "Nintendo/Contents/test.bin", B("myfiles"));
            Write(dir, "JKSV/demo/data.bin", B("myworld"));
            return disk;
        }

        static void CheckProtected(FakeMedium c)
        {
            Assert(Read(c, "Nintendo/Contents/test.bin") == "myfiles" && Read(c, "emuMMC/SD00/eMMC/00") == "mydisk", "game content and virtual disk untouched");
            Assert(Read(c, "JKSV/demo/data.bin") == "myworld" && Read(c, "switch/Checkpoint/saves/demo/game.bin") == "mysave", "exported saves untouched");
            Assert(Read(c, "switch/game/assets/game.dat") == "mygame" && Read(c, "bootloader/hekate_ipl.ini") == "myboot", "large assets and boot selection untouched");
            Assert(!File.Exists(c.At("switch/prod.keys")) && !File.Exists(c.At("tools/run.exe")), "no foreign secret or executable");
        }

        static void HardBlock(string label, bool? dirty, int? health, params ushort[] status)
        {
            var reading = new VolumeReading(dirty, health, status);
            var disk = new FakeMedium(home);
            disk.Observe(reading); // Even an erroneous offer must not make a hard block optional.
            Assert(!reading.CanAccept && !disk.Writable && !disk.OffersWarning && disk.WarningName == null, label + " stays read-only");
            Refuse(() => disk.AcceptWarning(reading, "fixture-core"), label + " cannot be accepted");
        }

        static void Health()
        {
            var gap = Card("missing-core");
            Assert(WindowsCard.HasWarningLayout(gap), "existing core permits optional warning recheck");
            File.Delete(gap.At("atmosphere/package3"));
            Assert(!WindowsCard.HasWarningLayout(gap), "missing core and no rollback does not offer a recheck");
            Directory.CreateDirectory(gap.At(Store.Area));
            Assert(WindowsCard.HasWarningLayout(gap) && Store.Read(gap).Pending == null, "temporary core gap permits recheck but not recovery without a journal");
            Assert(WindowsCard.Assess(false, 0, new ushort[] { 2 }) == null, "healthy status");
            Assert(WindowsCard.Assess(true, 0, new ushort[] { 2 }) != null, "dirty volume defaults to read-only");
            Assert(WindowsCard.Assess(true, 1, new ushort[] { 53263 }) != null, "repair status defaults to read-only");
            Assert(WindowsCard.Assess(false, 0, new ushort[] { 2, 6 }) != null, "mixed status blocks");
            Assert(WindowsCard.Assess(false, null, new ushort[] { 2 }) != null && WindowsCard.Assess(null, 0, null) != null, "unknown status blocks");

            HardBlock("missing dirty bit", null, 1, 53263);
            HardBlock("missing health", true, null, 53263);
            HardBlock("missing operational status", true, 0, null);
            HardBlock("empty operational status", true, 0);
            HardBlock("unexplained health warning", false, 1, 2);
            HardBlock("unhealthy with repair flag", true, 2, 53263, 2);
            HardBlock("unknown health code", true, 5, 2);
            HardBlock("unknown operational code", true, 0, 2, 0);
            HardBlock("repair plus another fault", true, 1, 53263, 2, 6);

            var normal = new VolumeReading(false, 0, new ushort[] { 2 });
            var dirty = new VolumeReading(true, 0, new ushort[] { 2 });
            var repair = new VolumeReading(false, 1, new ushort[] { 53263 });
            var both = new VolumeReading(true, 1, new ushort[] { 53263, 2 });
            var reordered = new VolumeReading(true, 1, new ushort[] { 2, 53263 });
            var changedHealth = new VolumeReading(true, 0, new ushort[] { 53263, 2 });
            Assert(dirty.CanAccept && dirty.Label == "Dirty" && new VolumeReading(true, 1, new ushort[] { 2 }).CanAccept, "isolated dirty bit with either supported health");
            Assert(repair.CanAccept && repair.Label == "Full Repair Needed" && new VolumeReading(false, 0, new ushort[] { 53263, 2 }).CanAccept, "repair alone or alongside OK without dirty bit");
            Assert(both.Label == "Full Repair Needed / Dirty" && both.SameWarning(reordered), "combined warning ignores status order");
            Assert(changedHealth.CanAccept && both.Label == changedHealth.Label && !both.SameWarning(changedHealth), "same label does not hide changed health");
            Assert(!both.SameWarning(new VolumeReading(false, 1, new ushort[] { 53263, 2 })) && !both.SameWarning(new VolumeReading(true, 1, new ushort[] { 2 })), "dirty and repair bits compared independently");

            var disk = new FakeMedium(home);
            disk.Observe(normal);
            disk.Check(true);
            Assert(!normal.CanAccept && !normal.SameWarning(normal) && !disk.OffersWarning, "normal volume needs no exception");
            Refuse(() => disk.ValidateWriteStatus(null), "missing write-time observation");
            Refuse(() => disk.ValidateWriteStatus(dirty), "new warning blocks a previously normal volume");
            disk.Block = both.Reason;
            Refuse(() => disk.AcceptWarning(both, "fixture-core"), "warning text alone grants nothing");
            disk.Observe(both);
            Refuse(() => disk.AcceptWarning(null, "fixture-core"), "missing warning recheck");
            Refuse(() => disk.AcceptWarning(changedHealth, "fixture-core"), "warning changed before acceptance");
            Refuse(() => disk.AcceptWarning(both, null), "missing core signature");
            Refuse(() => disk.AcceptWarning(both, ""), "empty core signature");
            Assert(!disk.Writable && disk.Signature == null && !disk.IgnoringWarning, "failed acceptance grants no rights");
            disk.AcceptWarning(reordered, "fixture-core");
            disk.Check(true);
            Assert(disk.Writable && disk.IgnoringWarning && disk.Signature == "fixture-core" && disk.Block == both.Reason, "accepted warning retains original block and binds signature");
            var other = new FakeMedium(disk.Root);
            other.Observe(both);
            Assert(disk.IgnoringWarning && !other.Writable && !other.IgnoringWarning && other.OffersWarning, "another connection at the same path inherits no permission");
            Refuse(() => disk.ValidateWriteStatus(new VolumeReading(true, 1, new ushort[] { 53263 })), "loss of OK status invalidates matching warning text");
            Refuse(() => disk.ValidateWriteStatus(normal), "even clearing an accepted warning requires refresh");
            Refuse(() => disk.ValidateWriteStatus(null), "no write on lost reading after acceptance");
            disk.Observe(repair);
            disk.AcceptWarning(repair, "fixture-core");
            disk.Check(true);
            disk.OfferWarning(repair);
            Assert(!disk.Writable && disk.OffersWarning && !disk.IgnoringWarning, "fresh offer resets consent even with identical observations");
            disk.AcceptWarning(repair, "fixture-core");
            disk.Block = "write-protected";
            Assert(!disk.OffersWarning && !disk.IgnoringWarning && !disk.Writable, "write protection supersedes prior consent");
            Refuse(() => disk.AcceptWarning(repair, "fixture-core"), "cannot opt out of write protection");
            Refuse(() => disk.Check(true), "write-protected medium still refuses matching status");
        }

        static void Archives()
        {
            foreach (string name in new[]
            {
                "../foo",
                "inside/../foo",
                "C:/data",
                "//server/file",
                "switch/x.nro:hidden",
                "<bad>",
                "a/CON.txt",
                "test./temp",
                "switch/./hello",
                "a/.. /f",
                "a/\\f",
                "a/????",
                "a/PRN.txt",
                "SWITCH~1/SETTIN~1.INI"
            }

            )
                Refuse(() => Safe.Member(name), "reject invalid path: " + name);
            string bad = Path.Combine(home, "unsafe.zip");
            PackZip(bad, new Dictionary<string, byte[]> { { "../outside", B("bad") } });
            Refuse(() => Load(bad), "refuse unsafe archive");
            string duplicate = Path.Combine(home, "case.zip");
            PackZip(duplicate, new Dictionary<string, byte[]> { { "a", B("x") }, { "A", B("y") } });
            Refuse(() => Load(duplicate), "case folding duplicates");
            string symlink = Path.Combine(home, "links.zip");
            using (var zip = ZipFile.Open(symlink, ZipArchiveMode.Create))
                zip.CreateEntry("atmosphere/package3").ExternalAttributes = unchecked((int)0xa1ff0000);
            Refuse(() => Load(symlink), "symlink rejected");
            string missing = Path.Combine(home, "partial.zip");
            PackZip(missing, new Dictionary<string, byte[]> { { "atmosphere/package3", Header(2) } });
            Refuse(() => Load(missing), "incomplete package rejected");
            var multi = Fixture();
            multi.Add("other/atmosphere/package3", Header(3));
            string two = Path.Combine(home, "two.zip");
            PackZip(two, multi);
            Refuse(() => Load(two), "multiple roots rejected");
            string fake = Path.Combine(home, "fake.zip");
            PackZip(fake, new Dictionary<string, byte[]> { { "atmosphere/package3", B("foo") } });
            Refuse(() => Load(fake), "invalid package header");
            foreach (var file in new[]
            {
                "emuMMC/SD00/eMMC/00",
                "Nintendo/Contents/x.nro",
                "switch/Checkpoint/saves/Tool.nro",
                "switch/JKSV/saves/data.nro",
                "JKSV/Game/progress",
                "config/backup/user.ini",
                "config/app/tokens.json",
                "switch/DBI/saves/data",
                "atmosphere/save/a.dat",
                "atmosphere/automatic_backups/k.bin",
                "exosphere.ini",
                "bootloader/hekate_ipl.ini",
                "bootloader/payloads/next.bin",
                "atmosphere/hosts/default.txt",
                "atmosphere/config/system_settings.ini",
                "switch/anything.exe",
                "switch/a/payload.bin",
                "config/Example/password.ini",
                "config/user/session.ini",
                "switch/abc/save.ini",
                "atmosphere/reboot_payload.bin"
            }

            )
                Assert(Layout.Classify(file) == Group.Protected, "protected " + file);
        }

        static void CompareAndReport(Package baseline)
        {
            var standard = Fixture();
            standard.Remove("switch/newapp.nro");
            standard["switch/brand-new.nro"] = B("brand");
            standard["config/example/user.ini"] = B("alpha\r\nnew-prefs\r\nbeta");
            standard["config/example/demo.cfg"] = B("A");
            standard["config/Example/password.ini"] = B("secret");
            standard["Nintendo/More.bin"] = B("ignored");
            var second = Safe.Join(home, "other.zip");
            PackZip(second, standard);
            var next = Load(second);
            var pair = new PairComparison(baseline, next);
            Assert(pair.OnlyA == 1 && pair.OnlyB == 2 && pair.Changed == 1 && pair.Same + 4 == pair.Rows.Count, "two-package diff by path and content");
            Assert(pair.Rows.All(r => r.Kind != Group.Protected && !r.Path.Contains("password")), "protected names omitted from comparison");
            var flip = new PairComparison(next, baseline);
            Assert(flip.OnlyB == pair.OnlyA && flip.OnlyA == pair.OnlyB && flip.Changed == pair.Changed, "comparison direction");
            var row = pair.Rows.Single(r => r.Config);
            var text = pair.Lines(row, none);
            Assert(text.Count == 3 && text[1].Content == "new-prefs" && text[1].LineA == "1" && text[1].LineB == "2" && text[0].Side == "+ B", "line diff keeps common lines aligned");
            var deleted = flip.Lines(flip.Rows.Single(r => r.Config), none);
            Assert(deleted.Count(c => c.Side == "− A") == 2 && deleted[1].Side == "相同", "line deletion and CRLF normalization");
            Refuse(() => pair.Lines(pair.Rows.First(r => r.Kind == Group.Core), none), "no text preview for binaries");
            Refuse(() => pair.Lines(row, new CancellationToken(true)), "cancel configuration replay");
            var dir = Safe.Join(home, "pair-source");
            Directory.CreateDirectory(dir);
            foreach (var entry in standard) Write(dir, entry.Key, entry.Value);
            var local = Load(dir);
            Assert(new PairComparison(local, next).Same == pair.Same + pair.Changed + pair.OnlyB, "comparison between ZIP and folder");
            var folderPair = new PairComparison(baseline, local);
            Write(dir, "config/example/user.ini", B("changed"));
            Refuse(() => folderPair.Lines(folderPair.Rows.Single(r => r.Config), none), "stale configuration cannot be opened");
            foreach (var content in new[] { new byte[] { 0xff, 0xfe }, new byte[131073], B(new string('\n', 1201)), B("hi\0there") })
            {
                Write(dir, "config/example/user.ini", content);
                var badPair = new PairComparison(baseline, Load(dir));
                Refuse(() => badPair.Lines(badPair.Rows.Single(r => r.Config), none), "bounded UTF-8 config preview " + content.Length);
            }
            Write(dir, NewFlag, new byte[ModuleInfo.MaxFlag + 1]);
            var bigger = Load(dir);
            var withModules = new Options();
            withModules.Rules[Group.Module] = Policy.Replace;
            Assert(!ModuleInfo.From(bigger).Values.Single().Eligible && !PlanFor(null, bigger, withModules).Items.Single(i => i.Path == NewFlag).Changes, "oversize package flag ignored even with modules enabled");
            var disk = Card("report");
            var inv = Inventory.Read(disk);
            var state = Store.Read(disk);
            Assert(inv.Version == "1.10.1" && inv.Romfs && !inv.Update && !inv.Nyx, "inventory reads header and runtime file presence");
            Assert(ModuleInfo.From(next).Values.Single().Eligible && !inv.Modules.Single().Eligible, "separate orphan flag from supported module");
            var report = Finding.Evaluate(disk, inv, state, next);
            Assert(report.Any(f => f.Label == "卷状态" && f.Level == "信息" && f.Detail.Contains("不能据此判断介质健康")), "normal volume report still disclaims a health guarantee");
            Assert(report.Count(r => r.Level == "关注") == 2, "orphan flag and missing package module are separate findings");
            disk.Space = 1;
            Write(disk.Root, "bootloader/update.bin", B("one"));
            var low = Finding.Evaluate(disk, Inventory.Read(disk), state, next);
            Assert(low.Any(f => f.Label == "可用空间") && low.Any(f => f.Label == "Hekate 组件"), "low space and incomplete pair");
            var pc = new ReferenceFolder(disk.Root);
            Assert(!Finding.Evaluate(pc, Inventory.Read(pc), state, next).Any(f => f.Label == "可用空间"), "no fake volume health for a copy");
            Assert(Finding.Evaluate(pc, null, new History { Pending = "private" }, next).Single().Level == "停止", "interrupted state reported separately");
            var acts = new[] { new Activity(Operation.Import, true, false), new Activity(Operation.Config, false, true) };
            var summary = Activity.Report(disk, inv, state, next, pair, acts);
            Assert(summary.Contains(pair.Summary) && summary.Contains("取消") && !summary.Contains(disk.Root) && !summary.Contains("other.zip") && !summary.Contains("0100000000000123") && !summary.Contains("user.ini") && !summary.Contains("new-prefs") && !summary.Contains(acts[0].Time), "report contains only aggregate diagnostics and task outcomes");
            string save = Safe.Join(home, "summary.txt");
            Activity.SaveReport(save, summary);
            Assert(File.ReadAllText(save) == summary, "report preview exactly matches saved text");
            Refuse(() => Activity.SaveReport(save, summary), "no report overwrite");
            Refuse(() => Activity.SaveReport(Safe.Join(home, "summary.cmd"), summary), "report must be TXT");
            disk.Block = "private-device-id";
            Refuse(() => Inventory.Read(disk), "blocked target cannot trigger a deeper scan");
            Assert(!Activity.Report(disk, null, null, null, null, acts).Contains(disk.Block), "report excludes raw device and error strings");
            Write(pc.Root, "atmosphere/package3", B("no-header"));
            Assert(Finding.Evaluate(pc, Inventory.Read(pc), state, next).Any(r => r.Label == "核心文件"), "no invented version from invalid header");
        }

        static bool OriginalFiles(Medium disk, Plan plan)
        {
            return plan.Items.Where(r => r.Changes).All(r => r.Before == "-" ? !File.Exists(disk.At(r.Path)) :
                File.Exists(disk.At(r.Path)) && Safe.HashFile(disk.At(r.Path)) == r.Before);
        }

        static void WarningTransactions(Package package)
        {
            var disk = Card("warn");
            var warning = new VolumeReading(true, 1, new ushort[] { 53263, 2 });
            disk.Observe(warning);
            string drive = disk.Root.Substring(0, 2);
            string wrong = Safe.Ignore.Equals(drive, "X:") ? "Y:" : "X:"; // Confirmation text only.
            var engine = new Store(disk, Log, none);
            var copy = new ReferenceFolder(disk.Root) { Block = warning.Reason };
            copy.OfferWarning(warning);
            Refuse(() => copy.AcceptWarning(warning, "fixture-core"), "even a matching offer cannot unlock a folder copy");
            Assert(disk.OffersWarning && !disk.Writable && disk.WarningName == warning.Label, "optional warning is not consent");
            Refuse(() => Inventory.Read(disk), "no inventory before warning acceptance");
            var stopped = Finding.Evaluate(disk, null, null, package).Single();
            Assert(stopped.Level == "停止" && stopped.Detail.Contains(warning.Label), "read-only finding names the actual warning");

            disk.AcceptWarning(warning, "fixture-core");
            var inv = Inventory.Read(disk);
            var state = Store.Read(disk);
            var summary = Activity.Report(disk, inv, state, package, null, new Activity[0]);
            Assert(summary.Contains("关注 · 已忽略卷告警") && summary.Contains(warning.Label) && summary.Contains("未清除") &&
                !summary.Contains("信息 · 卷状态") && !summary.Contains("未见阻止写入"), "report retains warning instead of suggesting a healthy volume");
            Assert(!summary.Contains(disk.Root) && !summary.Contains(disk.Signature), "accepted warning report excludes path and signature");
            var plan = PlanFor(disk, package, new Options());
            Assert(!plan.NoWrite && plan.Changes > 0, "accepted warning permits preview against the selected medium");
            Refuse(() => engine.Commit(plan, wrong), "warning consent does not confirm the drive");
            var replacement = new FakeMedium(disk.Root);
            replacement.Observe(warning);
            replacement.AcceptWarning(warning, "fixture-core");
            Refuse(() => new Store(replacement, Log, none).Commit(plan, drive), "another authorized connection cannot reuse the old preview");
            replacement.RevokeWarning();
            long free = disk.Space;
            disk.Space = 0;
            var low = Finding.Evaluate(disk, inv, state, package);
            Assert(low.Any(f => f.Label == "已忽略卷告警") && low.Any(f => f.Label == "可用空间" && f.Level == "关注"), "low space does not hide the accepted warning");
            Refuse(() => engine.Commit(plan, drive), "consent does not waive space reserve");
            disk.Space = free;
            disk.Current = new VolumeReading(true, 0, new ushort[] { 53263, 2 });
            Refuse(() => engine.Commit(plan, drive), "changed health blocks commit despite identical displayed warning");
            Assert(!Directory.Exists(disk.At(Store.Area)), "failed warning preflight creates no stage");

            disk.Observe(warning);
            disk.AcceptWarning(warning, "fixture-core");
            plan = PlanFor(disk, package, new Options());
            var revoked = new Store(disk, (n, text) => { if (n < 0) disk.RevokeWarning(); }, none);
            Refuse(() => revoked.Commit(plan, drive), "consent lost during target verification stops staging");
            Assert(plan.NoWrite && !disk.IgnoringWarning && disk.OffersWarning && !Directory.Exists(disk.At(Store.Area)), "revocation disables existing preview without clearing the warning");
            Assert(Finding.Evaluate(disk, inv, state, package).Single().Level == "停止", "revocation overrides cached inventory");
            Refuse(() => engine.Commit(plan, drive), "revoked preview cannot be committed");

            disk.AcceptWarning(warning, "fixture-core");
            plan = PlanFor(disk, package, new Options());
            var changed = new Store(disk, (n, text) =>
            {
                if (n >= 48 && n < 75) disk.Current = new VolumeReading(true, 1, new ushort[] { 53263, 2, 6 });
            }, none);
            Refuse(() => changed.Commit(plan, drive), "new fault during staged read-back prevents exchange");
            state = Store.Read(disk);
            Assert(!disk.Current.CanAccept && state.Number > 0 && state.Last == null && state.Pending == null && OriginalFiles(disk, plan),
                "staged fault leaves no started transaction or changed files");

            disk.Observe(warning);
            disk.AcceptWarning(warning, "fixture-core");
            plan = PlanFor(disk, package, new Options());
            engine.Commit(plan, drive);
            string last = Store.Read(disk).Last;
            Assert(last != null && Inventory.Read(disk).Version == package.Version && Read(disk, "switch/newapp.nro") == "add", "accepted repair and dirty warning permits journaled installation");
            var undo = engine.UndoPlan();
            Refuse(() => engine.Commit(undo, wrong), "undo still requires drive confirmation");
            disk.RevokeWarning();
            Refuse(() => engine.Commit(undo, drive), "revocation also blocks a prepared undo");
            Assert(undo.NoWrite && Store.Read(disk).Last == last && OriginalFiles(disk, undo), "blocked undo leaves the installation intact");
            disk.AcceptWarning(warning, "fixture-updated-core");
            engine.Commit(engine.UndoPlan(), drive);
            state = Store.Read(disk);
            Assert(state.Last != null && state.Last != last && state.Pending == null && OriginalFiles(disk, plan) && disk.Block == warning.Reason,
                "reconfirmed undo restores originals without clearing the volume marker");
            CheckProtected(disk);
        }

        static void WarningRecovery(Package package)
        {
            var disk = Card("warn-drop");
            var dirty = new VolumeReading(true, 0, new ushort[] { 2 });
            disk.Observe(dirty);
            disk.AcceptWarning(dirty, "fixture-core");
            string drive = disk.Root.Substring(0, 2);
            var plan = PlanFor(disk, package, new Options());
            var drop = new Store(disk, (n, text) => { if (n >= 76 && n < 100) disk.Connected = false; }, none);
            Refuse(() => drop.Commit(plan, drive), "disconnect during dirty-volume exchange");
            disk.RevokeWarning();
            var again = new FakeMedium(disk.Root);
            again.Observe(dirty);
            var engine = new Store(again, Log, none);
            var state = Store.Read(again);
            Assert(!disk.Connected && state.Pending != null && state.Last == null && !OriginalFiles(again, plan), "partial exchange leaves a recoverable journal");
            Refuse(() => engine.Commit(null, drive, state.Pending), "reconnected dirty medium requires fresh consent for recovery");
            again.AcceptWarning(dirty, "fixture-core");
            var summary = Activity.Report(again, null, state, package, null, new Activity[0]);
            Assert(summary.Contains("已忽略卷告警") && summary.Contains("Dirty") && summary.Contains("停止 · 回退记录") &&
                !summary.Contains(state.Pending) && !summary.Contains("未见阻止写入"), "warning and interruption both reported without journal ID or false all-clear");
            Refuse(() => PlanFor(again, package, new Options()), "warning exception cannot bypass pending recovery");
            Refuse(() => engine.Commit(null, "?:", state.Pending), "recovery still requires drive confirmation");
            again.Current = null;
            Refuse(() => engine.Commit(null, drive, state.Pending), "lost status blocks interrupted transaction recovery");
            Assert(Store.Read(again).Pending == state.Pending && !OriginalFiles(again, plan), "refused recovery preserves the pending journal");
            again.Observe(dirty);
            again.AcceptWarning(dirty, "fixture-core");
            engine.Commit(null, drive, state.Pending);
            Assert(Store.Read(again).Pending == null && OriginalFiles(again, plan) && again.Block == dirty.Reason, "fresh matching consent allows recovery without clearing dirty bit");
        }

        static void ModuleTransactions()
        {
            var disk = Card("modules");
            string drive = disk.Root.Substring(0, 2);
            var engine = new Store(disk, Log, none);
            var orphan = Inventory.Read(disk).Modules.Single();
            Refuse(() => ModuleInfo.Pause(disk, orphan, none), "orphan module cannot be paused individually");
            Write(disk.Root, orphan.BinaryPath, B("module data"));
            Write(disk.Root, NewFlag, new byte[0]);
            var module = Inventory.Read(disk).Modules.Single(m => m.Eligible);
            var snapshot = new ReferenceFolder(disk.Root);
            Refuse(() => ModuleInfo.Pause(snapshot, module, none), "single pause forbidden for computer copy");
            Refuse(() => ModuleInfo.Pause(disk, new ModuleInfo("420000000000000b") { Flag = true, Binary = true }, none), "excluded module stays protected");
            Refuse(() => ModuleInfo.Pause(disk, module, new CancellationToken(true)), "cancel single pause");
            var plan = ModuleInfo.Pause(disk, module, none);
            Assert(plan.Changes == 1 && plan.Count(ActionKind.Park) == 1 && plan.Input == null, "single pause plan contains no package deployment");
            Refuse(() => engine.Commit(plan, "?:"), "pause requires target confirmation");
            disk.Block = "blocked";
            Refuse(() => engine.Commit(plan, drive), "pause cannot bypass a warning");
            disk.Block = null;
            Write(disk.Root, OldFlag, B("later"));
            Refuse(() => engine.Commit(plan, drive), "user flag change stops commit");
            Write(disk.Root, OldFlag, new byte[4097]);
            Refuse(() => ModuleInfo.Pause(disk, module, none), "oversize boot flag refused");
            Write(disk.Root, OldFlag, new byte[0]);
            var invalid = ModuleInfo.Pause(disk, module, none);
            invalid.Items[0].Path = "config/example/user.ini";
            Refuse(() => engine.Commit(invalid, drive), "pause transaction cannot park arbitrary files");
            Assert(!Directory.Exists(disk.At(Store.Area)), "rejected pause creates no stage");
            var oldHash = Safe.HashFile(disk.At("atmosphere/package3"));
            engine.Commit(ModuleInfo.Pause(disk, module, none), drive);
            Assert(!File.Exists(disk.At(OldFlag)) && File.Exists(disk.At(NewFlag)) && Read(disk, module.BinaryPath) == "module data" && Safe.HashFile(disk.At("atmosphere/package3")) == oldHash, "only selected flag parked");
            engine.Commit(engine.UndoPlan(), drive);
            Assert(File.Exists(disk.At(OldFlag)) && File.Exists(disk.At(NewFlag)), "undo restores a single flag");
            CheckProtected(disk);
            var interrupted = new Store(disk, (n, t) => { if (n >= 76 && n < 100) disk.Connected = false; }, none);
            Refuse(() => interrupted.Commit(ModuleInfo.Pause(disk, module, none), drive), "interrupt single pause");
            disk.Connected = true;
            string pending = Store.Read(disk).Pending;
            Assert(pending != null, "interrupted pause leaves a pending record");
            Refuse(() => ModuleInfo.Pause(disk, module, none), "no second pause until recovery");
            engine.Commit(null, drive, pending);
            Assert(File.Exists(disk.At(OldFlag)) && Store.Read(disk).Pending == null, "recover interrupted single pause");
        }

        static void BackupChecks(string pc)
        {
            var audit = BackupAudit.Read(pc, Log, none);
            string copy = Path.Combine(home, "updated-backup.zip");
            File.Copy(pc, copy);
            var stale = BackupAudit.Read(copy, Log, none);
            using (var z = ZipFile.Open(copy, ZipArchiveMode.Update))
            {
                z.GetEntry("JKSV/demo/data.bin").Delete();
                using (var f = z.CreateEntry("JKSV/demo/data.bin").Open()) f.Write(B("changed"), 0, 7);
            }
            string invalidOutput = Path.Combine(home, "stale-subset.zip");
            Refuse(() => stale.Subset(invalidOutput, stale.Files, Log, none), "recheck selected source after preview");
            Assert(!File.Exists(invalidOutput), "changed source never finalizes a subset");
            Assert(audit.Verified && audit.Files.Count(f => f.Category == "导出存档") == 2 && audit.Files.Count(f => f.Category == "应用组件") == 1 && audit.Files.Any(f => f.Category == "个人设置"), "reopen and verify all export categories");
            var one = audit.Files.First(f => f.Path == "JKSV/demo/data.bin");
            string sub = Path.Combine(home, "subset.zip");
            var result = audit.Subset(sub, new[] { one }, Log, none);
            Assert(result.Verified && result.Files.Single().Digest == Safe.Hash(B("myworld")) && result.Source == sub, "subset ZIP read-back");
            Refuse(() => audit.Subset(pc, new[] { one }, Log, none), "subset cannot overwrite original");
            Refuse(() => audit.Subset(sub, new[] { one }, Log, none), "subset cannot overwrite output");
            Refuse(() => audit.Subset(Path.Combine(home, "wrong.zip"), new[] { result.Files.First() }, Log, none), "refuse unrelated backup selection");
            Refuse(() => BackupAudit.Read(pc, Log, new CancellationToken(true)), "cancel backup verification");
            string legacy = Path.Combine(home, "legacy.zip");
            PackZip(legacy, new Dictionary<string, byte[]> { { one.Path, B("myworld") } });
            var old = BackupAudit.Read(legacy, Log, none);
            Assert(!old.Verified && old.Files.Count == 1, "legacy backups are never marked verified");
            Refuse(() => old.Subset(Path.Combine(home, "old-new.zip"), old.Files, Log, none), "cannot certify legacy items by recopying");
            string damaged = Path.Combine(home, "damaged.zip");
            PackZip(damaged, new Dictionary<string, byte[]> { { one.Path, B("changed") }, { BackupAudit.Index, B(one.Digest + "\t" + one.Path) } });
            Refuse(() => BackupAudit.Read(damaged, Log, none), "changed backup contents fail SHA-256 check");
            string missing = Path.Combine(home, "missing.zip");
            PackZip(missing, new Dictionary<string, byte[]> { { BackupAudit.Index, B(one.Digest + "\t" + one.Path) } });
            Refuse(() => BackupAudit.Read(missing, Log, none), "missing backup file refused");
            foreach (var name in new[] { "../escape", "Nintendo/Contents/bad.bin", "switch/prod.keys", "JKSV/user/private.pem", "JKSV/demo/../bad.bin" })
            {
                string bad = Path.Combine(home, Guid.NewGuid().ToString("N") + ".zip");
                PackZip(bad, new Dictionary<string, byte[]> { { name, B("invalid") } });
                Refuse(() => BackupAudit.Read(bad, Log, none), "reject invalid backup member " + name);
            }
        }

        static void Run()
        {
            Health();
            Archives();
            var standard = Fixture();
            var nested = standard.ToDictionary(o => "资料/整合包/" + o.Key, o => o.Value);
            string zip = Path.Combine(home, "test.zip");
            PackZip(zip, nested);
            var package = Load(zip);
            Assert(package.Version == "1.10.2" && package.Build == "0000002a", "ZIP nested root and version");
            var dir = Path.Combine(home, "source");
            Directory.CreateDirectory(dir);
            foreach (var item in standard)
                Write(dir, item.Key, item.Value);
            var folder = Load(dir);
            Assert(folder.Signature == package.Signature, "folder and archive recognized content identical");
            string tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
            if (File.Exists(tar))
            {
                var seven = Path.Combine(home, "示例 01.7z");
                var psi = new ProcessStartInfo(tar, "--format 7zip -cf \"" + seven + "\" -C \"" + dir + "\" .")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                };
                psi.EnvironmentVariables["TEMP"] = home;
                psi.EnvironmentVariables["TMP"] = home;
                using (var proc = Process.Start(psi))
                {
                    string detail = proc.StandardError.ReadToEnd();
                    proc.WaitForExit();
                    if (proc.ExitCode == 0)
                        Assert(Load(seven).Signature == package.Signature, "Windows tar: 7Z file");
                    else
                        Console.WriteLine("SKIP: OS 7z creation unavailable " + proc.ExitCode + " " + detail);
                }
            }

            CompareAndReport(package);
            WarningTransactions(package);
            WarningRecovery(package);
            ModuleTransactions();
            var only = PlanFor(null, package, new Options());
            Assert(only.NoWrite && only.Count(ActionKind.Add) > 0, "offline preflight");
            var disk = Card("memory");
            string drive = disk.Root.Substring(0, 2);
            var inv = Inventory.Read(disk);
            Assert(inv.Apps == 1 && inv.Exports == 2 && inv.Overclock && inv.Flags == 1, "read-only inventory");
            var pv = PlanFor(disk, package, new Options());
            var engine = new Store(disk, Log, none);
            Assert(pv.Count(ActionKind.Keep) == 3, "defaults keep application, preferences, overclock");
            Assert(!pv.Items.Any(r => r.Changes && r.Kind == Group.Module), "modules not enabled by default");
            Refuse(() => engine.Commit(pv, "?:"), "wrong confirmation");
            disk.Block = "test";
            Refuse(() => engine.Commit(pv, drive), "no writing to warning device");
            disk.Block = null;
            long free = disk.Space;
            disk.Space = 0;
            Refuse(() => engine.Commit(pv, drive), "insufficient space");
            disk.Space = free;
            Assert(!Directory.Exists(disk.At(Store.Area)), "no staging on refused writes");
            engine.Commit(pv, drive);
            Assert(Read(disk, "switch/Tool/Tool.nro") == "myapp" && Read(disk, "config/example/user.ini") == "mine" && Read(disk, "config/horizon-oc/kip/current.ini") == "myfreq", "defaults applied");
            Assert(Read(disk, "switch/newapp.nro") == "add" && Read(disk, "atmosphere/stratosphere.romfs") == "new", "add new files and replace core");
            CheckProtected(disk);
            Refuse(() => engine.Commit(pv, drive), "stale plan refused");
            var rollback = engine.UndoPlan();
            engine.Commit(rollback, drive);
            Assert(!File.Exists(disk.At("switch/newapp.nro")) && Read(disk, "atmosphere/stratosphere.romfs") == "old", "undo preserves old version and removes only additions");
            engine.Commit(engine.UndoPlan(), drive);
            Assert(File.Exists(disk.At("switch/newapp.nro")), "redo via previous transaction");
            var advanced = new Options();
            foreach (var k in advanced.Rules.Keys.ToArray())
                advanced.Rules[k] = Policy.Replace;
            engine.Commit(PlanFor(disk, package, advanced), drive);
            CheckProtected(disk);
            Assert(Read(disk, "switch/Tool/Tool.nro") == "new-app" && Read(disk, "config/example/user.ini") == "new-prefs", "user-authorized replacement");
            Assert(!File.Exists(disk.At(OldFlag)) && File.Exists(disk.At(NewFlag)), "optional module changes are journaled");
            engine.Commit(engine.UndoPlan(), drive);
            Assert(File.Exists(disk.At(OldFlag)) && !File.Exists(disk.At(NewFlag)), "auto-start restored");
            var isolate = PlanFor(disk, package, new Options { Quiet = true });
            Assert(isolate.Count(ActionKind.Park) == 1, "pause existing module only");
            var quietCard = Card("quiet");
            var core = new Options
            {
                OnlyCore = true
            };
            var cp = PlanFor(quietCard, package, core);
            Assert(cp.Items.Where(x => x.Changes).All(x => x.Kind == Group.Core), "core-only policy");
            Write(quietCard.Root, "atmosphere/stratosphere.romfs", B("altered"));
            Refuse(() => new Store(quietCard, Log, none).Commit(cp, drive), "destination changes after preview");
            var recovery = Card("recovery");
            var drop = new Store(recovery, (n, s) =>
            {
                if (n >= 76 && n < 100)
                    recovery.Connected = false;
            }, none);
            Refuse(() => drop.Commit(PlanFor(recovery, package, new Options()), drive), "interruption after first file");
            recovery.Connected = true;
            string pending = Store.Read(recovery).Pending;
            Assert(pending != null, "detect unfinished transaction");
            var fix = new Store(recovery, Log, none);
            Refuse(() => fix.Commit(PlanFor(recovery, package, new Options()), drive), "cannot overwrite pending state");
            fix.Commit(null, drive, pending);
            Assert(Store.Read(recovery).Pending == null && Read(recovery, "atmosphere/stratosphere.romfs") == "old", "pending recovery");
            CheckProtected(recovery);
            var aborted = Card("failed");
            var failure = new Store(aborted, (n, s) =>
            {
                if (n >= 76 && n < 100)
                    throw new InvalidOperationException("simulated");
            }, none);
            Refuse(() => failure.Commit(PlanFor(aborted, package, new Options()), drive), "normal exception reverts");
            Assert(Store.Read(aborted).Pending == null && Read(aborted, "atmosphere/stratosphere.romfs") == "old", "automatic rollback");
            var missing = Card("incoming");
            var stale = PlanFor(missing, folder, new Options());
            Write(dir, "atmosphere/package3", Header(5));
            Refuse(() => new Store(missing, Log, none).Commit(stale, drive), "changed source content refused");
            Assert(Read(missing, "atmosphere/stratosphere.romfs") == "old", "no partial installation");
            var clean = Card("backup");
            string pc = Path.Combine(home, "backup.zip");
            BackupAudit complete = null;
            Backup.Export(clean, pc, true, true, true, Log, none, false, result => complete = result);
            Assert(complete != null && complete.Verified && complete.Source == pc, "backup center only receives a finalized archive");
            BackupChecks(pc);
            using (var arc = ZipFile.OpenRead(pc))
            {
                Assert(arc.GetEntry("JKSV/demo/data.bin") != null && arc.GetEntry("switch/Checkpoint/saves/demo/game.bin") != null, "exported saves in PC backup");
                Assert(arc.GetEntry("switch/Tool/Tool.nro") != null && arc.GetEntry("config/example/user.ini") != null, "app and config in PC backup");
                Assert(!arc.Entries.Any(e => e.FullName.StartsWith("Nintendo/") || e.FullName.StartsWith("emuMMC/") || e.FullName.StartsWith("switch/game/")), "PC backup excludes game disks and game resources");
            }

            Refuse(() => Backup.Export(clean, pc, true, true, true, Log, none), "backup never overwrites another backup");
            Refuse(() => Backup.Export(clean, clean.At("backup.zip"), true, true, true, Log, none), "backup cannot target its own device");
            clean.Block = "warning";
            Refuse(() => Backup.Export(clean, Path.Combine(home, "unsafe-export.zip"), false, true, false, Log, none), "no bulk application export from unhealthy device");
            string saves = Path.Combine(home, "saves-only.zip");
            Refuse(() => Backup.Export(clean, saves, true, false, false, Log, none), "explicit acknowledgement for warning device");
            Backup.Export(clean, saves, true, false, false, Log, none, true);
            using (var arc = ZipFile.OpenRead(saves))
                Assert(arc.Entries.Count == 3 && arc.GetEntry(BackupAudit.Index) != null, "selected saves-only read-only export with verification index");
            var snapshot = new ReferenceFolder(clean.Root);
            var refPlan = PlanFor(snapshot, package, new Options());
            Assert(refPlan.Changes > 0 && refPlan.NoWrite, "local copy comparison read-only");
            Refuse(() => new Store(snapshot, Log, none).Commit(refPlan, drive), "never commit to local copy");
            Refuse(() => Backup.Export(snapshot, Path.Combine(home, "should-not.zip"), true, true, true, Log, none, true), "local preview cannot export");
            var changed = Card("userchange");
            var origEngine = new Store(changed, Log, none);
            origEngine.Commit(PlanFor(changed, package, new Options()), drive);
            Write(changed.Root, "switch/newapp.nro", B("user-edited"));
            Refuse(() => origEngine.UndoPlan(), "refuse undo across newer user changes");
            Assert(Read(changed, "switch/newapp.nro") == "user-edited", "newer file preserved");
            var tamper = Card("tamper");
            var tamperStore = new Store(tamper, Log, none);
            tamperStore.Commit(PlanFor(tamper, package, new Options()), drive);
            var record = Store.Area + "/" + Store.Read(tamper).Last + "/files.tsv";
            Write(tamper.Root, record, B("not a valid record"));
            Refuse(() => tamperStore.UndoPlan(), "corrupt history refused");
            var empty = Fixture();
            empty["switch/newapp.nro"] = new byte[0];
            string emptyZip = Path.Combine(home, "empty.zip");
            PackZip(emptyZip, empty);
            Assert(Load(emptyZip).Files.Single(file => file.Path == "switch/newapp.nro").Kind == Group.Protected, "empty app cannot overwrite user file");
            var cancelled = new CancellationToken(true);
            Refuse(() => Package.Load(zip, Log, cancelled), "preflight cancellation");
        }

        static void ThemeChecks()
        {
            string dir = Safe.Join(home, "look"), file = Path.Combine(dir, ThemeProfile.Name);
            var defaults = new ThemeProfile { Style = 1 };
            bool damaged;
            var chosen = ThemeProfile.Load(dir, defaults, out damaged);
            Assert(!damaged && chosen.SameAs(defaults) && !Directory.Exists(dir), "no preference write on first use");
            string migrate = Safe.Join(home, "old-look");
            Directory.CreateDirectory(migrate);
            string v2 = Safe.Join(migrate, "appearance-v2.dat");
            defaults.WriteFile(v2, false, false);
            string priorHash = Safe.HashFile(v2);
            var first = new ThemeProfile { Style = 8 };
            Assert(ThemeProfile.Load(migrate, first, out damaged).SameAs(defaults) && !damaged, "respect earlier preference before operator defaults");
            first.Save(migrate);
            Assert(ThemeProfile.Load(migrate, defaults, out damaged).SameAs(first) && !damaged && Safe.HashFile(v2) == priorHash, "operator saved without changing previous build");
            var last = new ThemeProfile { Style = 31 };
            string preset = Safe.Join(migrate, "last.sptheme");
            ThemeLibrary.Export(preset, last);
            Assert(ThemeLibrary.Import(preset).SameAs(last) && new FileInfo(preset).Length == ThemeProfile.HeaderSize, "operator export uses ID only");
            var random = new ThemeLibrary(migrate).AtStartup(new ThemeProfile { StartMode = 1 }, new Random(1), new[] { 17 });
            Assert(random.Style == 17, "rotation uses the installed catalog");
            last.Style = 32;
            Refuse(() => last.Save(migrate), "reject unknown operator ID");
            var legacyHeader = File.ReadAllBytes(preset).Take(11).ToArray();
            legacyHeader[3] = 1;
            File.WriteAllBytes(preset, legacyHeader);
            Refuse(() => ThemeLibrary.Import(preset), "legacy SPT1 cannot reference new preset IDs");
            chosen.Style = 5;
            chosen.Light = true;
            chosen.Accent = 3;
            chosen.Speed = 150;
            chosen.Particles = 7;
            chosen.Density = 180;
            chosen.ParticleColor = 4;
            chosen.Left = true;
            chosen.Eco = true;
            chosen.StartMode = 2;
            chosen.Zoom = 250;
            chosen.Saturation = 0;
            chosen.Brightness = 160;
            chosen.PanX = -99;
            chosen.PanY = 80;
            chosen.Showcase = false;
            chosen.Glass = 55;
            chosen.Opacity = 0;
            chosen.Blur = 30;
            chosen.Motion = false;
            chosen.Save(dir);
            Assert(ThemeProfile.Load(dir, defaults, out damaged).SameAs(chosen) && !damaged && defaults.Style == 1,
                "theme settings round trip and preview isolation");
            string digest = Safe.HashFile(file);
            var bad = chosen.Copy();
            bad.Blur = 31;
            Refuse(() => bad.Save(dir), "reject invalid blur");
            bad = chosen.Copy();
            bad.Style = ThemeProfile.Custom;
            Refuse(() => bad.Save(dir), "custom theme requires an image");
            Assert(Safe.HashFile(file) == digest, "invalid preset preserves previous file");
            using (var held = File.OpenRead(file)) Refuse(() => defaults.Save(dir), "locked theme cannot be replaced");
            Assert(Safe.HashFile(file) == digest && Directory.GetFiles(dir).Length == 1, "failed replacement cleaned temporary file");
            var good = File.ReadAllBytes(file);
            foreach (var field in Enumerable.Range(0, ThemeProfile.HeaderSize))
            {
                var wrong = (byte[])good.Clone();
                wrong[field] = 255;
                File.WriteAllBytes(file, wrong);
                Assert(ThemeProfile.Load(dir, defaults, out damaged).Style == 0 && damaged, "invalid theme field " + field + " falls back to classic");
            }
            File.WriteAllBytes(file, good.Concat(B("trailing")).ToArray());
            Assert(ThemeProfile.Load(dir, defaults, out damaged).Style == 0 && damaged, "reject trailing theme bytes");
            File.WriteAllBytes(file, B("broken"));
            Assert(ThemeProfile.Load(dir, defaults, out damaged).Style == 0 && damaged, "truncated preferences are nonfatal");

            string image = Safe.Join(home, "壁纸.png");
            using (var bitmap = new System.Drawing.Bitmap(16, 12))
            {
                bitmap.SetPixel(0, 0, System.Drawing.Color.Purple);
                bitmap.Save(image, System.Drawing.Imaging.ImageFormat.Png);
            }
            File.AppendAllText(image, "private-attachment");
            var custom = new ThemeProfile { Style = ThemeProfile.Custom, Picture = WallpaperImage.Open(image, true) };
            File.Delete(image);
            custom.Save(dir);
            var reloaded = ThemeProfile.Load(dir, defaults, out damaged);
            Assert(!damaged && reloaded.Style == ThemeProfile.Custom && reloaded.Picture.Source.PixelWidth == 16 &&
                reloaded.Picture.Source.IsFrozen, "restart custom wallpaper without original file");
            Assert(!Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains("private-attachment"), "discard image attachments on import");
            var data = File.ReadAllBytes(file);
            data[ThemeProfile.HeaderSize] = 0;
            File.WriteAllBytes(file, data);
            Assert(ThemeProfile.Load(dir, defaults, out damaged).Style == 0 && damaged, "bad saved image safely ignored");
            defaults.Save(dir);
            Assert(new FileInfo(file).Length == ThemeProfile.HeaderSize, "saving a preset removes the custom wallpaper copy");
            string jpg = Safe.Join(home, "sky.JPG");
            using (var bitmap = new System.Drawing.Bitmap(3000, 600)) bitmap.Save(jpg, System.Drawing.Imaging.ImageFormat.Jpeg);
            var photo = WallpaperImage.Open(jpg, true);
            Assert(photo.Source.PixelWidth == 2560 && photo.Source.PixelHeight == 512, "JPEG downsampling preserves aspect ratio");
            using (var bitmap = new System.Drawing.Bitmap(8193, 2)) bitmap.Save(image, System.Drawing.Imaging.ImageFormat.Png);
            Refuse(() => WallpaperImage.Open(image, true), "oversized pixel dimensions rejected");
            Refuse(() => WallpaperImage.Open(file, true), "non-image extension rejected");
            File.WriteAllBytes(image, B("<Window xmlns='not-a-wallpaper' />"));
            Refuse(() => WallpaperImage.Open(image, true), "disguised markup is not an image");
            var fake = new byte[120];
            fake[0] = 255; fake[1] = 216; fake[2] = 255;
            File.WriteAllBytes(image, fake);
            Refuse(() => WallpaperImage.Open(image, true), "image with a forged header rejected");
            using (var f = File.Create(image)) f.SetLength(16 * Safe.MiB + 1);
            Refuse(() => WallpaperImage.Open(image, true), "oversized wallpaper rejected before decoding");
        }

        static void StudioChecks()
        {
            string dir = Safe.Join(home, "themes-test");
            Directory.CreateDirectory(dir);
            string pref = Safe.Join(dir, "appearance.dat");
            bool damaged;
            byte[] legacy = { 83, 80, 84, 1, 3, 2, 76, 66, 7, 110, 31 };
            File.WriteAllBytes(pref, legacy);
            var old = ThemeProfile.Load(dir, new ThemeProfile(), out damaged);
            Assert(!damaged && old.Style == 3 && old.Light && old.Particles == 3 && old.Showcase && old.Motion && old.Zoom == 100 &&
                old.Brightness == 100 && old.Saturation == 100 && old.StartMode == 0, "RC3 settings load without losing previous values");
            Assert(File.ReadAllBytes(pref).SequenceEqual(legacy), "reading an old profile performs no automatic migration write");
            string file = Safe.Join(dir, "sample.png");
            using (var photo = new System.Drawing.Bitmap(160, 80))
            using (var draw = System.Drawing.Graphics.FromImage(photo))
            {
                draw.Clear(System.Drawing.Color.FromArgb(235, 45, 64));
                draw.FillRectangle(System.Drawing.Brushes.White, 0, 0, 120, 80);
                photo.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            }
            legacy[4] = ThemeProfile.Custom;
            File.WriteAllBytes(pref, legacy.Concat(File.ReadAllBytes(file)).ToArray());
            var custom = ThemeProfile.Load(dir, new ThemeProfile(), out damaged);
            Assert(!damaged && custom.Picture.Source.PixelWidth == 160, "RC3 embedded wallpaper remains readable");
            var swatch = custom.Picture.Palette.Glow;
            Assert(swatch.R == 235 && swatch.G == 45 && swatch.B == 64, "auto palette ignores the white border");
            var edit = new WallpaperEdit();
            var source = custom.Picture.Source;
            var mono = edit.Filter(source, 100, 0);
            var pixel = new byte[4];
            mono.CopyPixels(new System.Windows.Int32Rect(145, 0, 1, 1), pixel, 4, 0);
            Assert(pixel[0] == pixel[1] && pixel[1] == pixel[2] && pixel[3] == 255, "saturation adjustment preserves opacity");
            Assert(mono.IsFrozen && mono == edit.Filter(source, 100, 0) && source == edit.Filter(source, 100, 100), "cached nondestructive color correction");
            var light = edit.Filter(source, 160, 100);
            light.CopyPixels(new System.Windows.Int32Rect(145, 0, 1, 1), pixel, 4, 0);
            Assert(pixel[2] == 255 && pixel[1] == 72, "brightness clamps rather than overflowing");
            custom.Zoom = 180;
            foreach (int edge in new[] { -100, 100 })
            {
                custom.PanX = edge;
                custom.PanY = -edge;
                System.Windows.Vector travel;
                var frame = WallpaperEdit.Frame(new System.Windows.Size(1024, 660), source, custom, 900, 0, out travel);
                Assert(frame.Left <= 0 && frame.Top <= 0 && frame.Right >= 1024 && frame.Bottom >= 660 && travel.X > 0 && travel.Y > 0,
                    "custom crop reaches edge without gaps: " + edge);
            }
            custom.StartMode = 2;
            string original = Safe.HashFile(pref);
            custom.Save(dir);
            Assert(Safe.HashFile(pref) == original && File.Exists(Path.Combine(dir, ThemeProfile.Name)), "RC4 saves side by side and leaves RC3 untouched");
            var upgraded = ThemeProfile.Load(dir, new ThemeProfile(), out damaged);
            Assert(!damaged && upgraded.Zoom == 180 && upgraded.PanY == -100 && upgraded.Picture.Source.PixelHeight == 80 && File.ReadAllBytes(Path.Combine(dir, ThemeProfile.Name))[3] == 2,
                "saving commits new format with old wallpaper");
            var library = new ThemeLibrary(dir);
            var random = new Random(85);
            Assert(library.Names().Count == 0 && library.AtStartup(custom, random).SameAs(custom) && !Directory.Exists(Path.Combine(dir, "Looks")),
                "missing library falls back without creating files");
            library.Store("樱花 01", old, false);
            Assert(library.PosterId("樱花 01") == 3, "list reads only the preset identifier");
            Assert(library.Names().Single() == "樱花 01" && library.Open("樱花 01").SameAs(old), "named preset stored and opened");
            var rotated = library.AtStartup(custom, random);
            Assert(rotated.Style == 3 && rotated.StartMode == 2 && custom.Style == ThemeProfile.Custom, "random library choice does not mutate saved default");
            var shuffle = custom.Copy();
            shuffle.StartMode = 1;
            var picked = library.AtStartup(shuffle, random);
            Assert(picked.Style >= 1 && picked.Style <= 6 && picked.Picture == null && picked.Zoom == 100, "built-in rotation clears custom crop on draft only");
            Refuse(() => library.Store("樱花 01", custom, false), "reject duplicate library name");
            Refuse(() => library.Store("../look", custom, false), "reject traversal in preset name");
            Refuse(() => library.Store("nul", old, false), "reject device names in preset");
            Refuse(() => library.Remove("..\\secret"), "reject unsafe removal");
            Refuse(() => library.Store("missing", old, true), "no update of missing preset");
            library.Store("樱花 01", custom, true);
            var saved = library.Open("樱花 01");
            Assert(saved.Style == ThemeProfile.Custom && saved.Picture != null && saved.StartMode == 0 && saved.PanX == 100, "update named copy without startup policy");
            var package = Safe.Join(dir, "share.sptheme");
            ThemeLibrary.Export(package, old);
            Assert(new FileInfo(package).Length == ThemeProfile.HeaderSize && ThemeLibrary.Import(package).SameAs(old), "built-in export has no art");
            Refuse(() => ThemeLibrary.Export(package, custom), "theme export never overwrites a file");
            Refuse(() => ThemeLibrary.Export(pref, old), "export extension enforced");
            Refuse(() => ThemeLibrary.Import(pref), "import extension enforced");
            var external = Safe.Join(dir, "custom.sptheme");
            ThemeLibrary.Export(external, custom);
            File.AppendAllText(external, "extra-payload");
            var clean = ThemeLibrary.Import(external);
            Assert(clean.Picture != null && clean.StartMode == 0 && clean.Zoom == 180, "imported picture and framing restored");
            using (var memory = new MemoryStream())
            {
                clean.Picture.Write(memory);
                Assert(!Encoding.UTF8.GetString(memory.ToArray()).Contains("extra-payload"), "untrusted imported payload re-encoded from pixels");
            }
            File.WriteAllBytes(package, B("<Window Execute='no'/>"));
            Refuse(() => ThemeLibrary.Import(package), "markup cannot be loaded as a theme");
            File.WriteAllBytes(Path.Combine(dir, "Looks", "樱花 01.sptheme"), B("truncated"));
            Assert(library.PosterId("樱花 01") == -1, "unavailable library card can be removed");
            Assert(library.AtStartup(custom, random).SameAs(custom), "broken shuffle target is nonfatal");
            library.Remove("樱花 01");
            Refuse(() => library.Remove("樱花 01"), "do not silently delete missing entry");
            Assert(library.Names().Count == 0 && File.Exists(file) && File.Exists(pref), "remove one preset without deleting original or preferences");
            for (int i = 0; i < ThemeLibrary.Limit; ++i) library.Store("Item" + i, old, false);
            Refuse(() => library.Store("excess", old, false), "preset limit enforced");
            Assert(library.Names().Count == ThemeLibrary.Limit, "full theme library lists only named files");
        }

        static void CompanionChecks()
        {
            bool damaged;
            var folder = Safe.Join(home, "buddy");
            var settings = CompanionProfile.Load(folder, out damaged);
            Assert(!damaged && settings.Enabled && !settings.Alerts && settings.PauseMinimized && !Directory.Exists(folder),
                "buddy defaults are silent, pause on minimize, no implicit save");
            settings.Name = "云朵";
            settings.Greeting = "{时段}，我是{昵称}";
            settings.Chatter = "自定义：<Button/>";
            settings.Completed = "{昵称}的重点任务";
            Assert(settings.Hello(9) == "早上好，我是云朵" && settings.Hello(23).StartsWith("晚上好") &&
                settings.Tip(8, 15) == settings.Chatter, "plain dialogue placeholders and custom manual reply");
            Assert(settings.Reaction(Operation.Verify, true, false, 9) == "云朵的重点任务" &&
                settings.Reaction(Operation.Verify, false, false, 9).Contains("未完成") && settings.Reaction(Operation.Backup, false, true, 9) == null &&
                settings.Reaction(Operation.Write, true, false, 9) == null, "no completion text on errors, cancellations or writes");
            settings.Frequency = 1;
            Assert(settings.Reaction(Operation.Import, true, false, 9) == null && settings.Reaction(Operation.Export, true, false, 9) != null,
                "major task filter");
            settings.Frequency = 2;
            Assert(settings.Reaction(Operation.Backup, true, false, 9) == null, "manual mode suppresses task messages");
            settings.Enabled = false;
            settings.Frequency = 0;
            Assert(settings.Reaction(Operation.Backup, false, false, 10) == null, "disabled buddy stays quiet");
            settings.Formal = settings.Alerts = true;
            settings.ShowSpectrum = settings.PauseMinimized = false;
            settings.Mode = 2;
            settings.Volume = 87;
            var photo = Safe.Join(home, "private-avatar.png");
            using (var image = new System.Drawing.Bitmap(500, 300))
                image.Save(photo, System.Drawing.Imaging.ImageFormat.Png);
            settings.Portrait = CompanionProfile.AvatarFrom(photo);
            settings.Avatar = CompanionProfile.Personal;
            settings.Save(folder);
            File.Delete(photo);
            var loaded = CompanionProfile.Load(folder, out damaged);
            var file = Safe.Join(folder, CompanionProfile.FileName);
            var bytes = File.ReadAllBytes(file);
            Assert(!damaged && loaded.Name == settings.Name && loaded.Chatter == settings.Chatter && !loaded.Enabled && loaded.Formal &&
                loaded.Mode == 2 && loaded.Volume == 87 && !loaded.ShowSpectrum && loaded.Alerts && !loaded.PauseMinimized,
                "buddy settings and dialogue persist independently");
            Assert(loaded.Portrait.Source.PixelWidth == 192 && loaded.Portrait.Source.PixelHeight == 192 &&
                !Encoding.UTF8.GetString(bytes).Contains("private-avatar") && Directory.GetFiles(folder).Length == 1,
                "avatar is a square thumbnail without source path");
            var copy = loaded.Copy();
            copy.Name = "";
            Refuse(() => copy.Save(folder), "empty nickname rejected");
            copy.Name = "invalid\n";
            Refuse(() => copy.Save(folder), "multiline nickname rejected");
            copy.Name = loaded.Name;
            copy.Greeting = new string('A', 61);
            Refuse(() => copy.Save(folder), "long dialogue rejected");
            copy.Greeting = "ok";
            copy.Avatar = 3;
            Refuse(() => copy.Save(folder), "unused portrait cannot be saved accidentally");
            Assert(bytes.SequenceEqual(File.ReadAllBytes(file)), "invalid change preserves saved preferences");
            copy.Portrait = null;
            copy.Save(folder);
            Assert(new FileInfo(file).Length < 250 && CompanionProfile.Load(folder, out damaged).Avatar == 3, "switching back to preset removes thumbnail");
            var clean = File.ReadAllBytes(file);
            foreach (int i in new[] { 0, 3, 4, 5, 6, 7, 8, 9, 10 })
            {
                var corrupt = clean.ToArray();
                corrupt[i] = 255;
                File.WriteAllBytes(file, corrupt);
                Assert(CompanionProfile.Load(folder, out damaged).Name == "星澜" && damaged, "damaged buddy field safely ignored: " + i);
            }
            File.WriteAllBytes(file, clean.Concat(new byte[] { 1 }).ToArray());
            CompanionProfile.Load(folder, out damaged);
            Assert(damaged, "invalid buddy trailer rejected");
            File.WriteAllBytes(file, new byte[0]);
            CompanionProfile.Load(folder, out damaged);
            Assert(damaged, "truncated buddy preferences fall back");
        }

        static void AudioChecks()
        {
            string file = FakeAudio.Signal(home, "测试 波形.wav", false);
            var spectrum = new AudioSpectrum();
            var pcm = File.ReadAllBytes(file).Skip(44).ToArray();
            spectrum.Configure(44100, 1);
            spectrum.Feed(pcm, pcm.Length, none);
            Assert(spectrum.Rows == 20 && spectrum.Level(.30, 18) > 70 && spectrum.Level(.30, 2) < 5,
                "FFT peak at calibration frequency, 20 frames per second");
            Assert(Enumerable.Range(0, AudioSpectrum.Bands).All(i => spectrum.Level(.8, i) == 0 && spectrum.Level(8, i) == 0),
                "silence and missing frames draw no synthetic spectrum");
            Refuse(() => spectrum.Configure(0, 1), "unsupported audio format refused");
            var native = new AudioSpectrum();
            try
            {
                AudioDecoder.Analyze(file, native, none);
                Assert(native.Rows >= 19 && native.Level(.25, 18) > 70 && native.Level(.8, 18) == 0, "Windows decoder: PCM waveform to spectrum");
            }
            catch (DllNotFoundException) { Console.WriteLine("SKIP: Windows Media Foundation not installed"); }
            Refuse(() => AudioDecoder.Analyze(file, native, new CancellationToken(true)), "decoder cancellation");
            var other = Safe.Join(home, "另一个.wav");
            File.Copy(file, other);
            string fake = Safe.Join(home, "假文件.mp3");
            File.WriteAllText(fake, new string('x', 80));
            Refuse(() => Track.Validate(fake), "false MP3 header refused");
            Refuse(() => Track.Validate(other + ".m3u"), "external playlists rejected");
            FakeAudio last = null;
            using (var deck = new MusicDeck(() => last = new FakeAudio()))
            {
                Assert(deck.Add(new[] { file, file.ToUpperInvariant(), other, fake }) == 2 && deck.Count == 2 && last == null,
                    "deduplicate local tracks without autoplay");
                deck.Volume = 28;
                deck.Toggle();
                Assert(deck.Opening && last.Volume == .28 && !last.Active, "opening track applies volume");
                var stale = last;
                deck.Pause();
                stale.Ready();
                Assert(stale.Closed && !deck.Playing && !stale.Active, "pause cancels a pending open");
                deck.Toggle();
                last.Ready();
                deck.Seek(56);
                Assert(deck.Playing && last.Active && deck.Position == 45, "playback and bounded seek");
                deck.Pause();
                deck.Seek(3.2);
                Assert(!deck.Playing && !last.Active && deck.Position == 3.2, "manual pause and seek");
                deck.Toggle();
                var first = last;
                first.Ended();
                last.Ready();
                first.Failed();
                Assert(first.Closed && deck.Index == 1 && deck.Playing && deck.Error == null, "next item ignores callbacks from retired output");
                last.Ended();
                Assert(!deck.Playing && deck.Index == 0, "sequential mode stops at the end");
                deck.Mode = 1;
                deck.Toggle(); last.Ready(); deck.Seek(10); last.Ended();
                Assert(deck.Index == 0 && deck.Position == 0 && deck.Playing, "single repeat restarts");
                deck.Mode = 2; last.Ended(); last.Ready();
                Assert(deck.Index == 1 && deck.Playing, "shuffle avoids immediate repeat");
                deck.Remove(0);
                Assert(deck.Playing && deck.Current.FileName == other && deck.Index == 0, "removing a preceding track preserves the current track");
                last.Failed();
                Assert(!deck.Playing && last.Closed && deck.Error != null, "decode failure closes output");
                File.Delete(other);
                deck.Toggle();
                Assert(!deck.Playing && deck.Error != null && deck.Count == 1, "validate again if source vanishes");
                deck.Clear();
                Assert(deck.Count == 0 && deck.Current == null && deck.Index == -1 && File.Exists(file), "clearing never removes source audio");
            }
        }

        static void ErrorBookChecks()
        {
            Assert(ErrorBook.Code(" ２１６８－０００２ ") == "2168-0002" && ErrorBook.Code("21680002") == "2168-0002" &&
                ErrorBook.Code("2813 — 0055") == "2813-0055", "normalize display codes without imposing Horizon limits");
            Assert(ErrorBook.Code("0X000004a8") == "2168-0002" && ErrorBook.Code("0x1") == "2001-0000" &&
                ErrorBook.Code("0x3FFFFF") == "2511-8191", "Horizon Result module and description boundaries");
            Assert(new[] { null, "", "0x0", "0x200", "0x400001", "0x000000001", "2168-002", "3168-0002", "pc: 0x4A8", "2168-0002!" }
                .All(s => ErrorBook.Code(s) == null), "reject zero module, reserved bits, malformed and embedded codes");
            var exact = ErrorBook.Search("20024153").Single();
            var range = ErrorBook.Lookup("2002-4000");
            Assert(!exact.Range && exact.Code == "2002-4153" && range.Range && range.Matches(exact.Code), "specific entry wins over overlapping range");
            Assert(ErrorBook.Lookup("2002-4263") == range && ErrorBook.Lookup("2002-4264") == null &&
                ErrorBook.Lookup("2002-3999") != range, "inclusive range endpoints without nearest-neighbor guesses");
            Assert(!ErrorBook.Search("2999-9999").Any() && ErrorBook.Lookup(null) == null, "unknown code yields no suggested match");
            Assert(ErrorBook.Search("dAtA aBoRt").Any(n => n.Code == "2168-0002") && ErrorBook.Search("0x4A8").Single().Title.Contains("Data Abort") &&
                ErrorBook.Search("存档").Any(n => n == exact) && !ErrorBook.Search("noSuchKeyword42").Any(), "keyword search includes localized advice and fault names");
        }

        const string GameId = "0100ABCDEF123400";
        const string OtherId = "0100ABCDEF123401";
        const string GameLog = "Atmosphère Crash Report (v1.7)\r\nProgram ID: 0x0100abcdef123400\r\nResult: 0x000004A8 (2168-0002)\r\n" +
            "Exception Info:\r\n    Type: DataAbort\r\nProcess Name: RawProcessMarker\r\nStack Trace: 0xDEADC0DE\r\n";

        static void CrashChecks()
        {
            var parsed = CrashEvidence.Parse(GameLog + "TitleID：" + GameId + "\nError Code = 21680002");
            Assert(parsed.Id == GameId && parsed.Code == "2168-0002" && parsed.Fault == "Data Abort", "Atmosphere CRLF, paired Result and consistent duplicate fields");
            var fault = CrashEvidence.Parse("Process ID: " + GameId + "\nPC: 0x4A8\nException Type: user break");
            Assert(fault.Id == null && fault.Code == null && fault.Fault == "User Break", "exception only: no inference from process ID or address");
            Assert(CrashEvidence.IdOf(" 0X0100abcdef123400 ") == GameId && CrashEvidence.IdOf(GameId + "1") == null &&
                CrashEvidence.IdOf("0100ABCDEG123400") == null, "strict 16 hex digit program identifiers");
            Refuse(() => CrashEvidence.Parse("Program: " + GameId + "\nStack: 0x4A8\nType: unknown"), "no recognized fault or result");
            Assert(CrashEvidence.Parse("Error Code: 2168-0002 (0x4a8)").Code == "2168-0002", "read display code preceding raw result");
            Refuse(() => CrashEvidence.Parse("Result: 0x0 (2168-0002)"), "invalid raw Result cannot borrow a display code");
            Assert(CrashEvidence.Parse("Exception Type: Debugger Attached").Fault == "Debugger Attached", "recognized debugger state without raw strings");
            Refuse(() => CrashEvidence.Parse("Result: 0x4A8 (2168-0001)"), "disagreeing hexadecimal and display results");
            Refuse(() => CrashEvidence.Parse(GameLog + "Program ID: " + OtherId), "conflicting program IDs");
            Refuse(() => CrashEvidence.Parse(GameLog + "Error: 2002-4153"), "conflicting result fields");
            Refuse(() => CrashEvidence.Parse(GameLog + "Exception: Instruction Abort"), "conflicting exceptions");
            Refuse(() => CrashEvidence.Parse(GameLog + "\0"), "embedded NUL in text report");
            Refuse(() => CrashEvidence.Parse(GameLog.PadRight(32769)), "oversize pasted report");

            string file = Safe.Join(home, "bounded.LOG");
            File.WriteAllText(file, GameLog, Encoding.UTF8);
            Assert(CrashEvidence.OpenLocal(file).Id == GameId, "local UTF-8 BOM text report");
            File.WriteAllBytes(file, B(GameLog).Concat(new byte[] { 0xff }).ToArray());
            Refuse(() => CrashEvidence.OpenLocal(file), "invalid UTF-8 after recognized fields");
            File.WriteAllBytes(file, new byte[0]);
            Refuse(() => CrashEvidence.OpenLocal(file), "empty report rejected");
            Write(home, "dump.bin", B(GameLog));
            Refuse(() => CrashEvidence.OpenLocal(Safe.Join(home, "dump.bin")), "binary extension refused even for valid text");
            // The 32 KiB cut splits a valid-looking Result from its suffix. Only complete lines count.
            const string prefix = "Type: Data Abort\n";
            const string tail = "\nResult: 0x4A8";
            File.WriteAllBytes(file, B(prefix.PadRight(32768 - tail.Length) + tail + "bad\n"));
            var partial = CrashEvidence.OpenLocal(file);
            Assert(partial.Fault == "Data Abort" && partial.Code == null, "no interpretation of a truncated final line");
            using (var stream = File.OpenWrite(file)) stream.SetLength(4 * Safe.MiB + 1);
            Refuse(() => CrashEvidence.OpenLocal(file), "refuse reports over 4 MiB before parsing the prefix");
        }

        static void Cancelled(Action action, string label)
        {
            try { action(); }
            catch (OperationCanceledException) { Assert(true, label); return; }
            throw new Exception("FAILED: " + label);
        }

        static void GameScanChecks()
        {
            var disk = Card("rc5-scan");
            const string contents = "atmosphere/contents/";
            const string logs = "atmosphere/crash_reports/";
            const string own = contents + GameId + "/";
            const string other = contents + OtherId + "/";
            const string recent = logs + "PrivateLogName.log";
            Write(disk.Root, own + "romfs/sample.bin", B("fixture"));
            Write(disk.Root, own + "exefs.nsp", B("fixture"));
            Write(disk.Root, own + "cheats/private.txt", B("not inspected"));
            Write(disk.Root, other + "romfs.bin", B("fixture"));
            Write(disk.Root, other + "exefs/main", B("fixture"));
            Write(disk.Root, other + "cheats/ignore.ini", B("fixture"));
            Write(disk.Root, contents + "invalid/romfs.bin", B("fixture"));
            Write(disk.Root, "switch/.overlays/watch.ovl", B("fixture"));
            Write(disk.Root, recent, B(GameLog));
            Write(disk.Root, logs + "old.txt", B("Title ID: " + GameId + "\nError Code: 2002-4153"));
            Write(disk.Root, logs + "foreign.log", B("Program: " + OtherId + "\nResult: 2110-3127"));
            Write(disk.Root, logs + "anonymous.log", B("Result Code: 2005-0003"));
            Write(disk.Root, logs + "broken.log", B("Program ID: " + GameId + "\nPC: 0x4A8"));
            Write(disk.Root, logs + "ignored.bin", B(GameLog));
            Write(disk.Root, logs + "nested/ignored.log", B(GameLog));
            var epoch = new DateTime(2020, 1, 2, 12, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(disk.At(logs + "old.txt"), epoch);
            File.SetLastWriteTimeUtc(disk.At(recent), epoch.AddDays(1));
            File.SetLastWriteTimeUtc(disk.At(logs + "foreign.log"), epoch.AddDays(2));
            var copy = new ReferenceFolder(disk.Root);
            var inv = Inventory.Read(copy);
            var history = Store.Read(copy);
            GameSnapshot scan;
            // Exclusive handles make accidental content reads observable even on a writable fixture.
            using (File.Open(copy.At(own + "exefs.nsp"), FileMode.Open, FileAccess.Read, FileShare.None))
            using (File.Open(copy.At(own + "cheats/private.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
                scan = GameSnapshot.Scan(copy, history, inv, none);
            var files = scan.Titles[GameId];
            var others = scan.Titles[OtherId];
            Assert(scan.Titles.Count == 2 && files.Romfs && files.Exefs && files.Cheats && others.Romfs && others.Exefs && !others.Cheats,
                "observe directory and file variants, ignore non-text cheats and flag-only contents");
            Assert(!scan.CoreIncomplete && scan.Flags == 1 && scan.Overlays == 1 && scan.Tuning, "global observations from inventory");
            Assert(scan.Logs.Count == 4 && scan.Skipped == 1 && !scan.Limited && scan.Ids.SequenceEqual(new[] { OtherId, GameId }),
                "only top-level text reports; unreadable evidence counted, IDs distinct in recency order");
            var check = new GameCheck("PrivateNickname", GameId.ToLowerInvariant(), "", 2, 2, scan, null, false);
            Assert(check.Scanned && check.Linked && check.Matched == 2 && check.Code == "2168-0002" && check.LocalTime != null,
                "newest matching report wins over older same-ID, newer unrelated and anonymous reports");
            Assert(check.Findings.Any(f => f.Attention && f.Title.Contains(files.Name)) && check.Findings.Any(f => f.Title.Contains("全局环境")) &&
                check.Findings.Any(f => f.Attention && f.Title.Contains("覆盖有限")), "add-ons, global context and incomplete coverage are observations");
            var unmatched = new GameCheck("", "0100ABCDEF123402", "", 0, 0, scan, scan.Logs.First(l => l.Id == OtherId), false);
            Assert(!unmatched.Linked && unmatched.Matched == 0 && unmatched.Code == null && !unmatched.Report().Contains(files.Name) &&
                unmatched.Findings.Any(f => f.Attention && f.Title.Contains("不属于")), "foreign manual report and unrelated add-ons not attributed");
            var noId = new GameCheck(GameId, "", "", 1, 1, scan, null, false);
            Assert(!noId.Linked && noId.Matched == 0 && noId.Code == null, "nickname is never an ID and anonymous reports cannot auto-link");
            var manual = new GameCheck("", GameId, "29999999", 1, 1, scan, scan.Logs.Single(l => l.Id == null), false);
            Assert(!manual.Linked && manual.Code == "2999-9999" && manual.Report().Contains("未收录") && manual.Report().Contains("手填码"),
                "anonymous manual log is reference only; typed unknown code takes precedence");
            var report = check.Report();
            var acts = new[] { new Activity(Operation.GameScan, true, false), new Activity(Operation.CrashLog, false, false), new Activity(Operation.Hash, false, true) };
            var summary = Activity.Report(copy, inv, history, null, null, acts);
            Assert(summary.Contains("扫描游戏环境 · 完成") && summary.Contains("解析崩溃报告 · 未完成") && summary.Contains("文件校验 · 取消"), "maintenance activity states");
            Assert(report.Contains("2168-0002") && report.Contains("Data Abort") && new[] { home, disk.Root, "rc5-scan", "PrivateLogName", check.Label,
                GameId, OtherId, "RawProcessMarker", "0xDEADC0DE", "0x000004A8", check.LocalTime, "2110-3127", "2005-0003", "2002-4153" }
                .All(s => (report + summary).IndexOf(s, StringComparison.OrdinalIgnoreCase) < 0), "reports omit paths, nickname, IDs, timestamp, raw and unrelated evidence");
            string saved = Safe.Join(home, "rc5-report.txt");
            Activity.SaveReport(saved, report);
            Refuse(() => Activity.SaveReport(saved, summary), "game report cannot overwrite an existing file");
            Assert(File.ReadAllText(saved) == report && Read(disk, recent) == GameLog && Read(disk, own + "cheats/private.txt") == "not inspected" &&
                !Directory.Exists(disk.At(Store.Area)), "only the requested new report written, no staging or source changes");
            CheckProtected(disk);

            Cancelled(() => GameSnapshot.Scan(copy, history, inv, new CancellationToken(true)), "game scan propagates cancellation");
            Refuse(() => GameSnapshot.Scan(copy, history, null, none), "missing inventory prevents scan");
            Refuse(() => GameSnapshot.Scan(copy, new History { Number = 1 }, inv, none), "stale transaction history prevents scan");
            disk.Block = "SyntheticWarning";
            Refuse(() => GameSnapshot.Scan(disk, history, inv, none), "device warning prevents scan even with previous inventory");
            disk.Block = null;
            Write(disk.Root, Store.Area + "/0000001-abcdef0123/started", B("pending"));
            Refuse(() => GameSnapshot.Scan(copy, history, inv, none), "newly interrupted transaction detected despite cached clean state");
            Refuse(() => GameSnapshot.Scan(copy, Store.Read(copy), inv, none), "known pending transaction blocks even read-only copy");
            var blocked = new GameCheck("", GameId, "", 2, 0, scan, null, true);
            Assert(!blocked.Scanned && !blocked.Linked && blocked.Matched == 0 && blocked.Code == null && !blocked.Report().Contains(files.Name), "warning discards previous scan");
            var stop = new GameCheck("", GameId, "2168-0002", 2, 0, scan, scan.Logs.First(), true);
            Assert(stop.Findings.Count == 1 && stop.Findings[0].Title.Contains("停止") && stop.Code == null, "blocked diagnosis never recommends a restart based on a pasted code");
            Refuse(() => blocked.Record(0, false), "blocked target cannot record console trials");
        }

        static void ScanLimitChecks()
        {
            var disk = Card("rc5-limit");
            Write(disk.Root, "atmosphere/package3", B("incomplete"));
            const string logs = "atmosphere/crash_reports/";
            // Give the one matching report an unambiguous oldest timestamp, independent of enumeration order.
            Write(disk.Root, logs + "oldest.log", B(GameLog));
            File.SetLastWriteTimeUtc(disk.At(logs + "oldest.log"), new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            for (int i = 0; i < 64; ++i)
                Write(disk.Root, logs + i + ".txt", B("Program ID: " + OtherId + "\nResult: 2110-3127"));
            var scan = GameSnapshot.Scan(disk, Store.Read(disk), Inventory.Read(disk), none);
            Assert(scan.Limited && scan.Skipped == 0 && scan.Logs.Count == 64 && scan.Logs.All(l => l.Id == OtherId),
                "retain only newest 64 reports; coverage limit distinct from malformed logs");
            var check = new GameCheck("", GameId, "", 2, 0, scan, null, false);
            Assert(!check.Linked && check.Matched == 0 && check.Code == null && check.Findings.Any(f => f.Attention && f.Title.Contains("覆盖有限")) &&
                check.Findings.Any(f => f.Attention && f.Title.Contains("核心文件")), "limited scan and incomplete core are not a clean bill of health");
            var imported = CrashEvidence.OpenLocal(disk.At(logs + "oldest.log"));
            var manual = new GameCheck("", GameId, "", 2, 0, scan, imported, false);
            Assert(manual.Linked && manual.Matched == 0 && manual.Code == "2168-0002", "matching manual report does not inflate scanned matches");
        }

        static void TrialChecks()
        {
            Refuse(() => new GameCheck("", "invalid", "", 0, 0, null, null, false), "invalid target ID rejected");
            Refuse(() => new GameCheck("", "", "0x400001", 0, 0, null, null, false), "invalid manual code rejected");
            var check = new GameCheck("", "", "", 3, 4, null, null, false);
            Refuse(() => check.Record(GameCheck.Tests.Length, true), "invalid trial index rejected");
            check.Record(1, true);
            Assert(check.Comparison().Contains("先记录"), "no inference before baseline");
            check.Record(0, true);
            Assert(check.Comparison().Contains("未复现"), "normal baseline does not establish a cause");
            check.Record(0, false);
            check.Record(5, true);
            Assert(check.Comparison().Contains("另一款正常") && check.Comparison().Contains(GameCheck.Tests[1]) && !check.Comparison().Contains(GameCheck.Tests[5]) &&
                check.Report().Contains(GameCheck.Tests[1] + "：正常"), "distinguish another game from single-variable recovery and export trials");
            check.Record(1, false);
            check.Record(5, false);
            Assert(check.Trials.Count == 3 && check.Comparison().Contains("共同环境") && check.Comparison().Contains("尚无恢复"), "retest replaces old result and reassesses scope");
        }

        static void DigestChecks()
        {
            var file = Safe.Join(home, "rc5-digest.bin");
            File.WriteAllBytes(file, new byte[0]);
            Assert(FileCheck.Digest(file, Log, none) == "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", "SHA-256 empty file");
            File.WriteAllBytes(file, B("abc"));
            Assert(FileCheck.Digest(file, Log, none) == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", "SHA-256 abc");
            Cancelled(() => FileCheck.Digest(file, Log, new CancellationToken(true)), "cancel before hashing");
            var data = B(new string('a', 1000000));
            File.WriteAllBytes(file, data);
            using (var stop = new CancellationTokenSource())
                Cancelled(() => FileCheck.Digest(file, (n, s) => stop.Cancel(), stop.Token), "cancel SHA-256 during streaming");
            var progress = new List<int>();
            var hash = FileCheck.Digest(file, (n, s) => progress.Add(n), none);
            Assert(hash == "cdc76e5c9914fb9281a1c7e284d73e67f1809a48a497200e046d39ccc7112cd0" && File.ReadAllBytes(file).SequenceEqual(data),
                "SHA-256 million-a vector, cancellation releases stream and input unchanged");
            Assert(progress.Count > 1 && progress.First() >= 0 && progress.Last() == 100 && progress.SequenceEqual(progress.Distinct().OrderBy(n => n)),
                "hash progress increases to 100 without duplicates");
        }

        [STAThread]
        public static int Main()
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
                var temp = Safe.FixedPath(AppDomain.CurrentDomain.BaseDirectory);
                home = Safe.Join(temp, "fixture-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Safe.Need(!Directory.Exists(home), "scratch collision");
                Directory.CreateDirectory(home);
                ErrorBookChecks();
                CrashChecks();
                GameScanChecks();
                ScanLimitChecks();
                TrialChecks();
                DigestChecks();
                CompanionChecks();
                AudioChecks();
                ThemeChecks();
                StudioChecks();
                Run();
                Console.WriteLine("PASS " + passed + " integration checks");
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                return 1;
            }
        }
    }
}
