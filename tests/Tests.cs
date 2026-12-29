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

        public override void Check(bool write)
        {
            if (!Connected)
                throw new IOException("Detached");
            if (write && !Writable)
                throw new InvalidDataException(Block);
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

        static void Health()
        {
            Assert(WindowsCard.Assess(false, 0, new ushort[] { 2 }) == null, "healthy status");
            Assert(WindowsCard.Assess(true, 0, new ushort[] { 2 }) != null, "dirty volume stays read-only");
            Assert(WindowsCard.Assess(true, 1, new ushort[] { 53263 }) != null, "repair status cannot unlock");
            Assert(WindowsCard.Assess(false, 0, new ushort[] { 2, 6 }) != null, "mixed status blocks");
            Assert(WindowsCard.Assess(false, null, new ushort[] { 2 }) != null && WindowsCard.Assess(null, 0, null) != null, "unknown status blocks");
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
            Backup.Export(clean, pc, true, true, true, Log, none);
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
                Assert(arc.Entries.Count == 2, "selected saves-only read-only export");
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

        public static int Main()
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
                var temp = Safe.FixedPath(AppDomain.CurrentDomain.BaseDirectory);
                home = Safe.Join(temp, "fixture-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Safe.Need(!Directory.Exists(home), "scratch collision");
                Directory.CreateDirectory(home);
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
