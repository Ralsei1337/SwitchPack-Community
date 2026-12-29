using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Text;
using System.Linq;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading;

namespace SwitchPack
{
    // Optional on-demand export. No function here can open NAND or interpret game saves.
    static class Backup
    {
        public static readonly string[] Exports =
        {
            "JKSV",
            "switch/Checkpoint/saves",
            "switch/Checkpoint/extdata",
            "switch/EdiZon/saves",
            "switch/JKSV/saves",
            "switch/JKSV/backups",
            "switch/DBI/saves"
        };
        static IEnumerable<string> Files(Medium card, string root, bool saves, CancellationToken token)
        {
            var todo = new Stack<string>();
            todo.Push(root);
            int count = 0;
            while (todo.Count != 0)
            {
                token.ThrowIfCancellationRequested();
                var name = todo.Pop();
                string folder = card.At(name);
                if (!Directory.Exists(folder))
                    continue;
                Safe.Need(++count < 20000, "目录过多，请分开导出。");
                foreach (string p in Directory.EnumerateFileSystemEntries(folder))
                {
                    token.ThrowIfCancellationRequested();
                    Safe.Plain(p);
                    string rel = Safe.Member(name + "/" + Path.GetFileName(p));
                    string lower = rel.ToLowerInvariant();
                    if (Directory.Exists(p))
                    {
                        if (saves || (!Layout.PrivatePath(lower) && (!lower.StartsWith("switch/") || lower == "switch/.overlays" || lower.StartsWith("switch/.overlays/"))))
                            todo.Push(rel);
                    }
                    else if (saves)
                    {
                        Safe.Need(Layout.IsSaveExport(lower), "超出已知存档导出目录。");
                        if (Regex.IsMatch(lower, @"\.(?:keys?|pfx|pem)$"))
                            throw new InvalidDataException("导出目录中存在疑似密钥，已停止而不生成不完整的存档包。");
                        yield return rel;
                    }
                    else if (Layout.Classify(rel) != Group.Protected)
                        yield return rel;
                }
            }
        }

        public static List<string> Collect(Medium disk, bool saves, bool apps, bool settings, CancellationToken token)
        {
            disk.Check(false);
            var names = new HashSet<string>(Safe.Ignore);
            if (saves)
                foreach (var root in Exports)
                    names.UnionWith(Files(disk, root, true, token));
            if (apps)
            {
                var root = disk.At("switch");
                if (Directory.Exists(root))
                {
                    foreach (string top in Directory.EnumerateDirectories(root))
                    {
                        Safe.Plain(top);
                        string n = Path.GetFileName(top);
                        if (n.StartsWith(".") || Layout.PrivatePath(n.ToLowerInvariant()))
                            continue;
                        foreach (string f in Directory.GetFiles(top, "*.nro"))
                        {
                            string rel = "switch/" + n + "/" + Path.GetFileName(f);
                            if (Layout.Classify(rel) == Group.Homebrew)
                                names.Add(rel);
                        }
                    }

                    names.UnionWith(Files(disk, "switch", false, token));
                }

                if (File.Exists(disk.At("hbmenu.nro")))
                    names.Add("hbmenu.nro");
            }

            if (settings)
            {
                foreach (string conf in new[]
                {
                    "bootloader/hekate_ipl.ini",
                    "bootloader/nyx.ini",
                    "atmosphere/config/override_config.ini",
                    "atmosphere/config/system_settings.ini",
                    "atmosphere/config/stratosphere.ini",
                    "config/horizon-oc/config.ini.migrated",
                    "config/horizon-oc/extreme_enabled.flag"
                }

                )
                {
                    if (File.Exists(disk.At(conf)))
                        names.Add(conf);
                }

                var appRoot = disk.At("switch");
                if (Directory.Exists(appRoot))
                    foreach (string dir in Directory.GetDirectories(appRoot))
                    {
                        Safe.Plain(dir);
                        var name = Path.GetFileName(dir);
                        if (name.StartsWith(".") || Layout.PrivatePath(name.ToLowerInvariant()))
                            continue;
                        foreach (var file in Directory.EnumerateFiles(dir))
                        {
                            string rel = "switch/" + name + "/" + Path.GetFileName(file);
                            if (Layout.Classify(rel) == Group.Config)
                            {
                                Safe.Plain(file);
                                names.Add(rel);
                            }
                        }
                    }

                foreach (var dir in new[]
                {
                    "config",
                    "SaltySD/plugins"
                }

                )
                    names.UnionWith(Files(disk, dir, false, token));
                if (File.Exists(disk.At("SaltySD/exceptions.txt")))
                    names.Add("SaltySD/exceptions.txt");
                string ids = disk.At("atmosphere/contents");
                if (Directory.Exists(ids))
                    foreach (string id in Directory.EnumerateDirectories(ids))
                    {
                        var n = Path.GetFileName(id);
                        if (Regex.IsMatch(n, @"^0100(?!0000)[a-fA-F0-9]{12}$"))
                            names.UnionWith(Files(disk, "atmosphere/contents/" + n + "/cheats", false, token));
                    }
            }

            Safe.Need(names.Count <= 60000, "条目过多，请按类别分别备份。");
            disk.Check(false);
            return names.OrderBy(n => n, StringComparer.Ordinal).ToList();
        }

        public static string Export(Medium medium, string dest, bool saves, bool apps, bool preferences, Action<int, string> progress, CancellationToken ct, bool riskAccepted = false)
        {
            var path = Safe.FixedPath(dest);
            Safe.Need(!path.StartsWith(medium.Root, StringComparison.OrdinalIgnoreCase) && Safe.Ignore.Equals(Path.GetExtension(path), ".zip") && !File.Exists(path), "请选择电脑固定盘上的新 ZIP 文件，不能覆盖已有备份。");
            Safe.Need(!medium.IsCopy && medium.Exportable, "当前设备不适合导出。不会读取未确认的存储区域。");
            Safe.Need(medium.Writable || riskAccepted, "有卷告警时，必须明确确认只读导出风险。");
            progress(-1, "统计选定的备份目录…");
            var files = Collect(medium, saves, apps, preferences, ct);
            Safe.Need(files.Count > 0, "所选目录中没有可导出的文件。这不表示系统内没有存档。");
            long size = files.Sum(n => new FileInfo(medium.At(n)).Length);
            var drive = new DriveInfo(Path.GetPathRoot(path));
            Safe.Need(drive.AvailableFreeSpace > size + size / 20 + 128 * Safe.MiB, "电脑上的备份空间不足。");
            var hashes = new Dictionary<string, string>(Safe.Ignore);
            string partial = path + ".partial";
            Safe.FixedPath(partial);
            Safe.Need(!File.Exists(partial), "有同名未完成的备份，请改用新文件名。");
            using (var write = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(write, ZipArchiveMode.Create, false, Encoding.UTF8))
            {
                byte[] buf = new byte[131072];
                int ix = 0;
                foreach (string n in files)
                {
                    ct.ThrowIfCancellationRequested();
                    medium.Check(false);
                    using (var input = File.OpenRead(medium.At(n)))
                    using (var output = zip.CreateEntry(n, CompressionLevel.Fastest).Open())
                    using (var sha = SHA256.Create())
                    {
                        int len;
                        long copied = 0;
                        while ((len = input.Read(buf, 0, buf.Length)) > 0)
                        {
                            ct.ThrowIfCancellationRequested();
                            output.Write(buf, 0, len);
                            copied += len;
                            sha.TransformBlock(buf, 0, len, buf, 0);
                        }

                        Safe.Need(copied == input.Length, "文件读取不完整，未生成正式备份。");
                        sha.TransformFinalBlock(buf, 0, 0);
                        hashes.Add(n, Safe.Hex(sha.Hash));
                    }

                    if (++ix % 12 == 0 || ix == files.Count)
                        progress(65 * ix / files.Count, "导出到电脑  " + ix + " / " + files.Count);
                }
            }

            int k = 0;
            using (var zip = ZipFile.OpenRead(partial))
            {
                Safe.Need(zip.Entries.Count == hashes.Count, "备份数量核对失败。");
                foreach (var entry in zip.Entries)
                {
                    ct.ThrowIfCancellationRequested();
                    using (var stream = entry.Open())
                    using (var sha = SHA256.Create())
                        Safe.Need(hashes[entry.FullName] == Safe.Hex(sha.ComputeHash(stream)), "备份回读校验失败。");
                    if (++k % 12 == 0 || k == files.Count)
                        progress(65 + 35 * k / files.Count, "校验电脑副本  " + k + " / " + files.Count);
                }
            }

            ct.ThrowIfCancellationRequested();
            File.Move(partial, path);
            return "已导出并核对 " + files.Count + " 个文件（原始大小 " + Safe.Size(size) + "）。\n" + path + "\n\n此包不包含 NAND 或整张卡。个人设置和存档请勿公开。";
        }
    }
}
