using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace SwitchPack
{
    sealed class PairRow
    {
        public PackageFile Left, Right;
        public string Path { get { return (Left ?? Right).Path; } }
        public Group Kind { get { return (Left ?? Right).Kind; } }
        public string Category { get { return Layout.Names[(int)Kind]; } }
        public string SizeA { get { return Left == null ? "—" : Safe.Size(Left.Length); } }
        public string SizeB { get { return Right == null ? "—" : Safe.Size(Right.Length); } }
        public string State
        {
            get { return Left == null ? "仅 B" : Right == null ? "仅 A" : Left.Digest == Right.Digest ? "相同" : "有变化"; }
        }
        public bool Config
        {
            get
            {
                return State == "有变化" && (Kind == Group.Config || Kind == Group.Graphics || Kind == Group.Overclock) &&
                    Regex.IsMatch(Path, @"\.(ini|cfg|json|toml|conf|ya?ml|template|txt)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
        }
    }

    sealed class PairComparison
    {
        public readonly Package A, B;
        public readonly List<PairRow> Rows;
        public readonly int OnlyA, OnlyB, Changed, Same;
        public string Summary
        {
            get { return String.Format("仅 A {0}   ·   仅 B {1}   ·   有变化 {2}   ·   相同 {3}", OnlyA, OnlyB, Changed, Same); }
        }

        public PairComparison(Package a, Package b)
        {
            A = a; B = b;
            var paths = new Dictionary<string, PairRow>(Safe.Ignore);
            foreach (var f in a.Files.Where(x => x.Kind != Group.Protected))
                paths.Add(f.Path, new PairRow { Left = f });
            foreach (var f in b.Files.Where(x => x.Kind != Group.Protected))
            {
                PairRow row;
                if (!paths.TryGetValue(f.Path, out row)) paths.Add(f.Path, row = new PairRow());
                row.Right = f;
            }
            Rows = paths.Values.OrderByDescending(x => x.Config).ThenBy(x => x.State == "相同").ThenBy(x => x.Path, Safe.Ignore).ToList();
            OnlyA = Rows.Count(x => x.Right == null);
            OnlyB = Rows.Count(x => x.Left == null);
            Changed = Rows.Count(x => x.State == "有变化");
            Same = Rows.Count - Changed - OnlyA - OnlyB;
        }

        // Re-open just the requested entries and check their preview hashes before displaying text.
        public List<LineChange> Lines(PairRow row, CancellationToken token)
        {
            Safe.Need(Rows.Contains(row) && row.Config, "请选择两边均有且内容不同的文本配置。");
            return LineChange.Align(Text(A, row.Left, token), Text(B, row.Right, token), token);
        }

        static string[] Text(Package p, PackageFile file, CancellationToken token)
        {
            Safe.Need(file.Length <= 128 * 1024, "配置超过 128 KiB，仅提供文件级比较。");
            string text = null;
            p.Replay(new[] { file }, (f, data) =>
            {
                try { text = Safe.Utf8.GetString(data); }
                catch (System.Text.DecoderFallbackException) { throw new InvalidDataException("不是有效的 UTF-8 文本，仅提供文件级比较。"); }
            }, token);
            Safe.Need(text != null && !text.Any(c => Char.IsControl(c) && c != '\n' && c != '\t' && c != '\r'), "包含非文本内容，仅提供文件级比较。");
            string[] lines = text.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            Safe.Need(lines.Length <= 1200 && lines.All(s => s.Length <= 4096), "配置行数或单行长度超限，仅提供文件级比较。");
            return lines;
        }
    }

    sealed class LineChange
    {
        public string Side { get; private set; }
        public string LineA { get; private set; }
        public string LineB { get; private set; }
        public string Content { get; private set; }

        // Bounded longest common subsequence; a new line does not shift the rest of the file.
        internal static List<LineChange> Align(string[] a, string[] b, CancellationToken token)
        {
            var ids = a.Concat(b).Distinct(StringComparer.Ordinal).Select((text, i) => new { text, i }).ToDictionary(x => x.text, x => x.i, StringComparer.Ordinal);
            var left = a.Select(x => ids[x]).ToArray();
            var right = b.Select(x => ids[x]).ToArray();
            var table = new int[a.Length + 1, b.Length + 1];
            for (int i = a.Length - 1; i >= 0; --i)
            {
                token.ThrowIfCancellationRequested();
                for (int j = b.Length - 1; j >= 0; --j)
                    table[i, j] = left[i] == right[j] ? 1 + table[i + 1, j + 1] : Math.Max(table[i + 1, j], table[i, j + 1]);
            }
            var lines = new List<LineChange>();
            int x1 = 0, x2 = 0;
            while (x1 < a.Length || x2 < b.Length)
            {
                if (x1 < a.Length && x2 < b.Length && left[x1] == right[x2])
                    lines.Add(new LineChange { Side = "相同", Content = a[x1], LineA = (++x1).ToString(), LineB = (++x2).ToString() });
                else if (x2 == b.Length || (x1 < a.Length && table[x1 + 1, x2] >= table[x1, x2 + 1]))
                    lines.Add(new LineChange { Side = "− A", Content = a[x1], LineA = (++x1).ToString() });
                else
                    lines.Add(new LineChange { Side = "+ B", Content = b[x2], LineB = (++x2).ToString() });
            }
            return lines;
        }
    }
}
