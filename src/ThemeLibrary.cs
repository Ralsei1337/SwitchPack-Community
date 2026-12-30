using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SwitchPack
{
    // The directory is private, never scanned recursively. Listing does not decode wallpapers.
    sealed class ThemeLibrary
    {
        internal const int Limit = 24;
        internal const string Extension = ".sptheme";
        readonly string root;

        internal ThemeLibrary(string folder) { root = folder; }

        string Folder()
        {
            Safe.Need(!String.IsNullOrEmpty(root), "未找到本机主题目录。");
            return Safe.FixedPath(Path.Combine(root, "Looks"));
        }

        static bool ValidName(string name)
        {
            return name != null && Regex.IsMatch(name, @"\A[\p{L}\p{N} _-]{1,24}\z") && name.Trim() == name;
        }

        string Item(string name)
        {
            Safe.Need(ValidName(name), "名称限 1–24 个字，仅限文字、数字、空格、下划线或短横线。");
            return Safe.FixedPath(Path.Combine(Folder(), Safe.Member(name + Extension)));
        }

        internal List<string> Names()
        {
            string folder = Folder();
            if (!Directory.Exists(folder)) return new List<string>();
            return Directory.EnumerateFiles(folder, "*" + Extension, SearchOption.TopDirectoryOnly)
                .Where(path => Safe.Ignore.Equals(Path.GetExtension(path), Extension))
                .Select(Path.GetFileNameWithoutExtension).Where(ValidName).Take(Limit).OrderBy(n => n, Safe.Ignore).ToList();
        }

        // A list row may use a built-in poster, but reading the grid never decodes the user's private bitmaps.
        internal int PosterId(string name)
        {
            try
            {
                using (var input = File.OpenRead(Item(name)))
                {
                    var header = Safe.Read(input, 5);
                    if (header[0] == 83 && header[1] == 80 && header[2] == 84 && header[3] == 2 && header[4] <= ThemeProfile.LastOperator)
                        return header[4];
                }
            }
            catch (Exception) { /* Keep an unavailable entry visible so it can be removed. */ }
            return -1;
        }

        internal void Store(string name, ThemeProfile profile, bool replace)
        {
            string file = Item(name);
            if (replace) Safe.Need(File.Exists(file), "收藏已不存在，请刷新主题库。");
            else
            {
                Safe.Need(!File.Exists(file), "已经有同名收藏，请换个名称或选择更新。");
                Safe.Need(Names().Count < Limit, "已达到 24 套收藏上限，请先导出并整理收藏。");
            }
            Directory.CreateDirectory(Folder());
            profile.WriteFile(file, replace, true);
        }

        internal ThemeProfile Open(string name) { return ThemeProfile.ReadFile(Item(name), false); }
        internal void Remove(string name)
        {
            var file = Item(name);
            Safe.Need(File.Exists(file), "收藏已不存在，请刷新主题库。");
            File.Delete(file);
        }

        internal static ThemeProfile Import(string path)
        {
            Safe.Need(Safe.Ignore.Equals(Path.GetExtension(path), Extension), "只能导入 .sptheme 主题文件。");
            return ThemeProfile.ReadFile(path, true);
        }

        internal static void Export(string path, ThemeProfile profile)
        {
            Safe.Need(Safe.Ignore.Equals(Path.GetExtension(path), Extension), "请使用 .sptheme 扩展名。");
            profile.WriteFile(path, false, true);
        }

        internal ThemeProfile AtStartup(ThemeProfile saved, Random random, IList<int> catalog = null)
        {
            var choice = saved.Copy();
            if (saved.StartMode == 1)
                choice.Choose(catalog != null && catalog.Count > 0 ? catalog[random.Next(catalog.Count)] : random.Next(1, ThemeProfile.Custom));
            if (saved.StartMode == 2)
            {
                try
                {
                    var names = Names();
                    if (names.Count > 0) choice = Open(names[random.Next(names.Count)]);
                }
                catch (Exception) { return saved.Copy(); } // A removed, unreadable or damaged preset is never fatal.
                choice.StartMode = 2;
            }
            return choice;
        }
    }
}
