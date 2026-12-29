using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SwitchPack
{
    sealed class PackageFile
    {
        public string Member, Path, Digest;
        public Group Kind;
        public long Length;
    }

    sealed class Package
    {
        public string Source, Name, Version, Build, Signature;
        public readonly List<PackageFile> Files = new List<PackageFile>();
        public long Length;
        const int MaxCount = 48000;
        const long MaxTotal = 8L * 1024 * 1024 * 1024;
        const long MaxSingle = 192L * 1024 * 1024;
        static readonly string[] Roots =
        {
            "atmosphere/",
            "bootloader/",
            "switch/",
            "config/",
            "saltysd/",
            "themes/"
        };
        static bool Possible(string name)
        {
            string n = name.ToLowerInvariant();
            if (n == "hbmenu.nro" || n.EndsWith("/hbmenu.nro"))
                return true;
            foreach (string root in Roots)
            {
                int pos = n.StartsWith(root) ? 0 : n.IndexOf("/" + root, StringComparison.Ordinal) + 1;
                if ((pos > 0 || n.StartsWith(root)) && Layout.Classify(n.Substring(pos)) != Group.Protected)
                    return true;
            }

            return false;
        }

        static bool Core(string s)
        {
            return s.Equals("atmosphere/package3", StringComparison.OrdinalIgnoreCase) || s.EndsWith("/atmosphere/package3", StringComparison.OrdinalIgnoreCase);
        }

        public static Package Load(string source, Action<int, string> progress, CancellationToken cancel)
        {
            var pkg = new Package();
            pkg.Source = Safe.FixedPath(source).TrimEnd('\\');
            Safe.Need(pkg.Source.Length > 3, "请选择整合包目录，不要选择整个磁盘。");
            pkg.Name = Path.GetFileName(pkg.Source);
            var entries = new List<PackageFile>();
            string prefix = null;
            int coreCount = 0;
            pkg.Visit(Possible, (name, len, data) =>
            {
                if (name.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase))
                    return;
                var entry = new PackageFile
                {
                    Member = name,
                    Length = len,
                    Digest = data == null ? null : Safe.Hash(data)
                };
                if (Core(name))
                {
                    coreCount++;
                    prefix = name.Substring(0, name.Length - "atmosphere/package3".Length);
                    Safe.Need(data != null && data.Length >= 1048576 && Encoding.ASCII.GetString(data, 0, 4) == "PK31" && Encoding.ASCII.GetString(data, 32, 4) == "FSS0", "package3 的格式无法识别，请使用支持 package3 的 Atmosphère 发行包。");
                    pkg.Version = data[59] + "." + data[58] + "." + data[57];
                    pkg.Build = BitConverter.ToUInt32(data, 60).ToString("x8");
                }

                entries.Add(entry);
                if (entries.Count % 100 == 0)
                    progress(-1, "正在识别整合包 · " + entries.Count + " 项");
            }, cancel);
            Safe.Need(coreCount == 1, coreCount == 0 ? "未找到 atmosphere/package3。请选择解压后的整合包根目录或压缩包。" : "找到多套启动核心，请分开解压后选择其中一套。");
            var used = new HashSet<string>(Safe.Ignore);
            foreach (var e in entries)
            {
                if (!e.Member.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    continue;
                e.Path = e.Member.Substring(prefix.Length);
                e.Kind = Layout.Classify(e.Path);
                if (e.Kind != Group.Protected && e.Length == 0 && !Layout.Flag(e.Path))
                    e.Kind = Group.Protected;
                if (e.Kind != Group.Protected)
                {
                    Safe.Need(e.Digest != null && e.Path.Length <= 168, "所选文件路径过长或无法读取。");
                    Safe.Need(used.Add(e.Path), "存在同名文件，未进行合并。");
                    pkg.Length += e.Length;
                }

                pkg.Files.Add(e);
            }

            foreach (string path in used)
            {
                string s = path;
                while (s.IndexOf('/') >= 0)
                {
                    s = s.Substring(0, s.LastIndexOf('/'));
                    Safe.Need(!used.Contains(s), "文件与文件夹重名。");
                }
            }

            Safe.Need(pkg.Files.Any(x => x.Kind == Group.Core && Safe.Ignore.Equals(x.Path, "atmosphere/stratosphere.romfs") && x.Length > 0), "缺少核心文件 atmosphere/stratosphere.romfs，不能使用这种不完整的包。");
            Safe.Need(pkg.Length <= 3L * 1024 * Safe.MiB, "选中的运行文件超过 3 GiB，请精简包内大文件后重试。");
            pkg.Signature = Safe.HashText(String.Join("\n", pkg.Files.Where(f => f.Kind != Group.Protected).OrderBy(f => f.Path, StringComparer.Ordinal).Select(f => f.Path + "\t" + f.Digest)));
            return pkg;
        }

        public void Replay(ICollection<PackageFile> files, Action<PackageFile, byte[]> use, CancellationToken cancel)
        {
            var selected = files.ToDictionary(f => f.Member, Safe.Ignore);
            Visit(selected.ContainsKey, (path, len, bytes) =>
            {
                PackageFile file;
                if (!selected.TryGetValue(path, out file))
                    return;
                Safe.Need(bytes != null && len == file.Length && Safe.Hash(bytes) == file.Digest, "整合包文件已变化，请重新选择并核对。");
                use(file, bytes);
                selected.Remove(path);
            }, cancel);
            Safe.Need(selected.Count == 0, "整合包文件消失，请重新预览。");
        }

        delegate void Receiver(string path, long len, byte[] data);
        void Visit(Func<string, bool> pick, Receiver receiver, CancellationToken cancel)
        {
            var unique = new HashSet<string>(Safe.Ignore);
            long total = 0;
            int count = 0;
            Action<string, long, Func<byte[]>> consume = (raw, len, read) =>
            {
                cancel.ThrowIfCancellationRequested();
                string name = Safe.Member(raw);
                Safe.Need(++count <= MaxCount && len >= 0 && len <= MaxTotal && total <= MaxTotal - len, "归档过大，已停止。");
                total += len;
                Safe.Need(unique.Add(name), "归档存在重复的相对路径。");
                byte[] b = null;
                if (pick(name))
                {
                    Safe.Need(len <= MaxSingle, "单个运行文件超过 192 MiB，已停止。");
                    b = read();
                    Safe.Need(b.LongLength == len, "文件长度变化。");
                }

                receiver(name, len, b);
            };
            Safe.FixedPath(Source);
            if (Directory.Exists(Source))
            {
                var dirs = new Stack<string>();
                dirs.Push(Source);
                int dirCount = 0;
                while (dirs.Count > 0)
                {
                    string dir = dirs.Pop();
                    Safe.Plain(dir);
                    Safe.Need(++dirCount <= MaxCount, "子目录过多。");
                    foreach (var path in Directory.EnumerateFileSystemEntries(dir))
                    {
                        cancel.ThrowIfCancellationRequested();
                        Safe.Plain(path);
                        string name = Safe.Member(path.Substring(Source.Length + 1));
                        if (Directory.Exists(path))
                        {
                            if (!Layout.PrivatePath(name.ToLowerInvariant() + "/") && !name.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                                dirs.Push(path);
                            continue;
                        }

                        var item = new FileInfo(path);
                        long len = item.Length;
                        consume(name, len, () =>
                        {
                            using (var file = File.OpenRead(Safe.Join(Source, name)))
                            {
                                Safe.Need(file.Length == len, "文件已变化。");
                                return Safe.Read(file, (int)len);
                            }
                        });
                    }
                }

                return;
            }

            using (var input = File.Open(Source, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Safe.Need(input.Length > 0 && input.Length <= 4L * 1024 * Safe.MiB, "请选择非空、4 GiB 以内的压缩包。");
                var ext = Path.GetExtension(Source).ToLowerInvariant();
                if (ext == ".zip")
                {
                    using (var zip = new ZipArchive(input, ZipArchiveMode.Read, true, Encoding.GetEncoding(936)))
                    {
                        Safe.Need(zip.Entries.Count <= MaxCount, "条目过多，已停止。");
                        foreach (var entry in zip.Entries)
                        {
                            int type = (entry.ExternalAttributes >> 16) & 0xF000;
                            Safe.Need((type == 0 || type == 0x8000 || type == 0x4000) && (entry.ExternalAttributes & 1024) == 0, "不接收链接或特殊文件。");
                            string raw = entry.FullName;
                            if (raw == "./")
                                continue;
                            if (raw.EndsWith("/") || raw.EndsWith("\\"))
                            {
                                Safe.Member(raw);
                                Safe.Need(entry.Length == 0, "ZIP 目录异常。");
                                continue;
                            }

                            consume(raw, entry.Length, () =>
                            {
                                using (var f = entry.Open())
                                {
                                    var b = Safe.Read(f, (int)entry.Length);
                                    Safe.Need(f.ReadByte() == -1, "ZIP 长度不符。");
                                    return b;
                                }
                            });
                        }
                    }
                }
                else
                {
                    Safe.Need(ext == ".7z" && BitConverter.ToString(Safe.Read(input, 6)) == "37-7A-BC-AF-27-1C", "仅支持普通文件夹、ZIP 和未加密的 7Z。");
                    PaxReader.Read(Source, consume, cancel);
                }
            }
        }
    }

    // Windows bsdtar is only a decoder. No extraction, script or binary from the input runs.
    static class PaxReader
    {
        static string Text(byte[] h, int pos, int len)
        {
            int end = pos;
            while (end < pos + len && h[end] != 0)
                end++;
            return Safe.Utf8.GetString(h, pos, end - pos);
        }

        static long Number(byte[] h, int start, int len)
        {
            long n = 0;
            for (int i = start; i < start + len; i++)
            {
                if (h[i] == 0 || h[i] == 32)
                    continue;
                Safe.Need(h[i] >= 48 && h[i] <= 55, "不支持的归档字段。");
                n = checked(n * 8 + h[i] - 48);
            }

            return n;
        }

        static string Extension(byte[] data)
        {
            string path = null;
            for (int pos = 0; pos < data.Length;)
            {
                int sp = Array.IndexOf(data, (byte)32, pos);
                Safe.Need(sp > pos && sp - pos < 10, "归档元数据错误。");
                int len = Int32.Parse(Encoding.ASCII.GetString(data, pos, sp - pos), CultureInfo.InvariantCulture);
                Safe.Need(len > sp - pos + 2 && len <= data.Length - pos && data[pos + len - 1] == 10, "归档元数据不完整。");
                string piece = Safe.Utf8.GetString(data, sp + 1, pos + len - sp - 2);
                pos += len;
                Safe.Need(!piece.StartsWith("linkpath=") && !piece.StartsWith("size=") && !piece.Contains("sparse"), "不支持稀疏文件或链接。");
                if (piece.StartsWith("path="))
                    path = piece.Substring(5);
            }

            return path;
        }

        static void Pump(Stream input, Action<string, long, Func<byte[]>> consume, CancellationToken cancel)
        {
            string next = null;
            int count = 0;
            while (true)
            {
                cancel.ThrowIfCancellationRequested();
                var h = Safe.Read(input, 512);
                if (h.All(x => x == 0))
                {
                    int n;
                    long remain = 0;
                    var tmp = new byte[4096];
                    while ((n = input.Read(tmp, 0, tmp.Length)) > 0)
                    {
                        remain += n;
                        Safe.Need(remain < 1048576 && tmp.Take(n).All(b => b == 0), "归档尾部异常。");
                    }

                    break;
                }

                int check = 0;
                for (int i = 0; i < 512; i++)
                    check += i >= 148 && i < 156 ? 32 : h[i];
                Safe.Need(check == Number(h, 148, 8) && ++count <= 96000, "归档头部无效或条目过多。");
                long len = Number(h, 124, 12);
                char type = (char)h[156];
                if (type == 'x' || type == 'g' || type == 'L')
                {
                    Safe.Need(len < 131072, "归档元数据过长。");
                    var b = Safe.Read(input, (int)len);
                    var p = type == 'L' ? Safe.Utf8.GetString(b).TrimEnd('\0') : Extension(b);
                    if (p != null)
                        next = p;
                }
                else
                {
                    Safe.Need(type == '0' || type == '\0' || type == '5', "不接收链接或特殊文件。");
                    var parent = Text(h, 345, 155);
                    var name = next ?? ((parent.Length > 0 ? parent + "/" : "") + Text(h, 0, 100));
                    next = null;
                    if (type == '5')
                    {
                        Safe.Need(len == 0, "目录数据无效。");
                        if (name != "./" && name != ".")
                            Safe.Member(name);
                    }
                    else
                    {
                        bool read = false;
                        consume(name, len, () =>
                        {
                            read = true;
                            return Safe.Read(input, (int)len);
                        });
                        if (!read)
                            Safe.Skip(input, len);
                    }
                }

                Safe.Skip(input, (512 - len % 512) % 512);
            }
        }

        public static void Read(string file, Action<string, long, Func<byte[]>> consume, CancellationToken cancel)
        {
            string path = Path.Combine(Environment.SystemDirectory, "tar.exe");
            Safe.Need(File.Exists(path), "此系统不支持 7Z，请导入 ZIP 或已解压文件夹。");
            var info = new ProcessStartInfo(path, "--format pax -cf - \"@" + file + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Environment.SystemDirectory,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true
            };
            using (var proc = Process.Start(info))
            {
                proc.StandardInput.Close();
                proc.ErrorDataReceived += (s, e) =>
                {
                };
                proc.BeginErrorReadLine();
                Action stop = () =>
                {
                    try
                    {
                        if (!proc.HasExited)
                            proc.Kill();
                    }
                    catch (InvalidOperationException)
                    {
                    }
                };
                using (var limit = new Timer(_ => stop(), null, 240000, Timeout.Infinite))
                using (cancel.Register(stop))
                {
                    try
                    {
                        Pump(proc.StandardOutput.BaseStream, consume, cancel);
                        proc.WaitForExit();
                        Safe.Need(proc.ExitCode == 0, "无法解析 7Z，请尝试 ZIP 或已解压目录。");
                    }
                    finally
                    {
                        stop();
                    }
                }
            }
        }
    }
}
