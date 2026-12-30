using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SwitchPack
{
    sealed class BackupFile
    {
        public string Path { get; set; }
        public string Category { get; set; }
        public long Length;
        public string Digest;
        public string Size { get { return Safe.Size(Length); } }
    }

    // A digest inventory detects accidental damage. It is not an authenticity signature.
    sealed class BackupAudit
    {
        public const string Index = "SwitchPack.Backup.v1.tsv";
        const int MaxIndex = 32 * 1024 * 1024;
        public readonly List<BackupFile> Files = new List<BackupFile>();
        public string Source { get; private set; }
        public bool Verified { get; private set; }

        public static void AddIndex(ZipArchive archive, IDictionary<string, string> hashes)
        {
            byte[] data = Safe.Utf8.GetBytes(String.Join("\n", hashes.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Value + "\t" + p.Key)));
            Safe.Need(data.Length <= MaxIndex, "备份清单过大，请分批导出。");
            using (var stream = archive.CreateEntry(Index, CompressionLevel.Fastest).Open()) stream.Write(data, 0, data.Length);
        }

        static Dictionary<string, string> ReadIndex(ZipArchiveEntry index)
        {
            var entries = new Dictionary<string, string>(Safe.Ignore);
            Safe.Need(index.Length > 0 && index.Length <= MaxIndex, "备份清单长度异常。");
            using (var stream = index.Open())
            {
                var bytes = Safe.Read(stream, (int)index.Length);
                Safe.Need(stream.ReadByte() == -1, "备份清单不完整。");
                using (var lines = new StringReader(Safe.Utf8.GetString(bytes)))
                {
                    string line;
                    while ((line = lines.ReadLine()) != null)
                    {
                        Safe.Need(line.Length > 65 && line[64] == '\t' && entries.Count < 60000 && Regex.IsMatch(line.Substring(0, 64), "^[0-9a-f]{64}$"), "备份清单格式异常。");
                        string name = line.Substring(65);
                        Safe.Need(name == Safe.Member(name) && !entries.ContainsKey(name), "备份清单存在重复或非法路径。");
                        entries.Add(name, line.Substring(0, 64));
                    }
                }
            }
            return entries;
        }

        static string Category(string name)
        {
            var lower = name.ToLowerInvariant();
            if (Layout.IsSaveExport(lower) && !Regex.IsMatch(lower, @"\.(keys?|pfx|pem)$")) return "导出存档";
            var kind = Layout.Classify(name);
            if (kind == Group.Homebrew) return "应用组件";
            if (kind == Group.Config || kind == Group.Overclock || kind == Group.Graphics ||
                (kind == Group.Game && lower.Contains("/cheats/")) || Backup.Settings.Contains(name, Safe.Ignore)) return "个人设置";
            throw new InvalidDataException("发现不属于备份范围的文件。请选择本工具生成的备份 ZIP。");
        }

        static void CheckEntry(ZipArchiveEntry entry)
        {
            var type = (entry.ExternalAttributes >> 16) & 0xf000;
            Safe.Need((type == 0 || type == 0x8000) && (entry.ExternalAttributes & 1024) == 0 &&
                entry.FullName == Safe.Member(entry.FullName), "备份中含有非普通文件或异常路径。");
        }

        static void VerifyBytes(ZipArchiveEntry entry, string expected, byte[] buffer, Stream output, CancellationToken token)
        {
            using (var input = entry.Open())
            using (var hash = SHA256.Create())
            {
                long left = entry.Length;
                int count;
                while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                {
                    token.ThrowIfCancellationRequested();
                    left -= count;
                    Safe.Need(left >= 0, "备份条目长度异常。");
                    hash.TransformBlock(buffer, 0, count, buffer, 0);
                    if (output != null) output.Write(buffer, 0, count);
                }
                hash.TransformFinalBlock(buffer, 0, 0);
                Safe.Need(left == 0 && Safe.Hex(hash.Hash) == expected, "备份文件与 SHA-256 清单不符，请保留原件并检查其他副本。");
            }
        }

        public static BackupAudit Read(string path, Action<int, string> progress, CancellationToken token, IDictionary<string, string> original = null)
        {
            token.ThrowIfCancellationRequested();
            var result = new BackupAudit { Source = Safe.FixedPath(path) };
            Safe.Need(original != null || Safe.Ignore.Equals(Path.GetExtension(path), ".zip"), "仅支持已完成的备份 ZIP。");
            var buffer = new byte[131072];
            using (var archive = ZipFile.OpenRead(result.Source))
            {
                Safe.Need(archive.Entries.Count > 0 && archive.Entries.Count <= 60001, "备份条目数量异常。");
                var index = archive.GetEntry(Index);
                if (index != null) CheckEntry(index);
                var hashes = index == null ? null : ReadIndex(index);
                Safe.Need(hashes == null || archive.Entries.Count == hashes.Count + 1, "备份文件数与清单不一致。");
                Safe.Need(original == null || (hashes != null && original.Count == hashes.Count), "备份数量核对失败。");
                var seen = new HashSet<string>(Safe.Ignore);
                long total = 0;
                foreach (var entry in archive.Entries)
                {
                    token.ThrowIfCancellationRequested();
                    if (entry == index) continue;
                    CheckEntry(entry);
                    var name = entry.FullName;
                    Safe.Need(seen.Add(name), "备份中有同名文件。");
                    Safe.Need(entry.Length >= 0 && entry.Length <= 64L * 1024 * Safe.MiB - total, "单份备份超过 64 GiB，请按类别拆分。");
                    total += entry.Length;
                    var item = new BackupFile { Path = name, Category = Category(name), Length = entry.Length };
                    if (hashes != null)
                    {
                        Safe.Need(hashes.TryGetValue(name, out item.Digest), "备份中存在未登记的文件。");
                        Safe.Need(original == null || (original.ContainsKey(name) && original[name] == item.Digest), "回读清单与导出时不符。");
                        VerifyBytes(entry, item.Digest, buffer, null, token);
                    }
                    result.Files.Add(item);
                    int n = result.Files.Count;
                    if (n % 12 == 0 || n == archive.Entries.Count - 1) progress(n * 100 / archive.Entries.Count, "核对电脑备份 · " + n + " 项");
                }
                Safe.Need(result.Files.Count != 0, "没有可核对的文件。");
                result.Verified = hashes != null;
            }
            token.ThrowIfCancellationRequested();
            return result;
        }

        // Selected files stay inside a new ZIP. Never expand an archive into a live directory.
        public BackupAudit Subset(string dest, IEnumerable<BackupFile> chosen, Action<int, string> progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var selected = new HashSet<BackupFile>(chosen);
            Safe.Need(Verified && selected.Count > 0 && selected.IsSubsetOf(Files), "请先校验备份并选择文件。");
            var output = Safe.FixedPath(dest);
            string partial = Safe.FixedPath(output + ".partial");
            Safe.Need(Safe.Ignore.Equals(Path.GetExtension(output), ".zip") && !File.Exists(output) && !File.Exists(partial), "请另选新的备份 ZIP，不能覆盖已有文件。");
            Safe.Need(new DriveInfo(Path.GetPathRoot(output)).AvailableFreeSpace > selected.Sum(f => f.Length) * 1.05 + Store.Reserve, "电脑可用空间不足。");
            var hashes = new Dictionary<string, string>(Safe.Ignore);
            var buffer = new byte[131072];
            using (var input = ZipFile.OpenRead(Safe.FixedPath(Source)))
            using (var archive = ZipFile.Open(partial, ZipArchiveMode.Create))
            {
                foreach (var f in selected)
                {
                    token.ThrowIfCancellationRequested();
                    var entry = input.GetEntry(f.Path);
                    Safe.Need(entry != null && entry.Length == f.Length, "原备份已更改，请重新校验。");
                    CheckEntry(entry);
                    using (var stream = archive.CreateEntry(f.Path, CompressionLevel.Fastest).Open())
                        VerifyBytes(entry, f.Digest, buffer, stream, token);
                    hashes.Add(f.Path, f.Digest);
                    if (hashes.Count % 12 == 0) progress(70 * hashes.Count / selected.Count, "另存所选文件…");
                }
                AddIndex(archive, hashes);
            }
            return Finish(output, hashes, (n, s) => progress(70 + n * 30 / 100, s), token);
        }

        internal static BackupAudit Finish(string output, IDictionary<string, string> hashes, Action<int, string> progress, CancellationToken token)
        {
            string partial = output + ".partial";
            var check = Read(partial, progress, token, hashes);
            token.ThrowIfCancellationRequested();
            File.Move(Safe.FixedPath(partial), Safe.FixedPath(output));
            check.Source = output;
            return check;
        }
    }
}
