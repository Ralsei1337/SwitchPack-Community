using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace SwitchPack
{
    partial class Shell
    {
        string TargetCaption()
        {
            if (card == null) return "未选择目标";
            if (card.IsCopy) return "电脑副本  /  " + Path.GetFileName(card.Root.TrimEnd('\\'));
            return "SD 卡 " + card.Root.Substring(0, 2) + "  /  " + card.Format + "  /  可用 " + Safe.Size(card.Space);
        }

        // A single datum line, with a short hatched end and a registration cross.
        DockPanel ToolRule(string label, bool inverse)
        {
            string ink = inverse ? "RailInk" : "Ink";
            var rule = new DockPanel { IsHitTestVisible = false, SnapsToDevicePixels = true };
            rule.Children.Add(new TextBlock { Text = "//  " + label, FontFamily = DisplayFace, FontSize = 11,
                FontWeight = FontWeights.SemiBold, Foreground = ColorOf(inverse ? "RailSub" : "Sub") });
            var mark = new System.Windows.Shapes.Path { Width = 54, Height = 13, VerticalAlignment = VerticalAlignment.Center,
                Data = Geometry.Parse("M1,11 L10,2 M7,11 L16,2 M13,11 L22,2 M19,11 L28,2 M25,11 L34,2 M41,6.5 H54 M47.5,0 V13"),
                Stroke = TintOf(ink, .56), StrokeThickness = 1 };
            DockPanel.SetDock(mark, Dock.Right);
            rule.Children.Add(mark);
            rule.Children.Add(new Border { Height = 1, Margin = new Thickness(10, 0, 8, 0), Background = TintOf(ink, .22) });
            return rule;
        }

        TextBlock SourceName(string caption, string ink)
        {
            return new TextBlock { Text = caption, ToolTip = caption, TextTrimming = TextTrimming.CharacterEllipsis,
                FontSize = 16, FontWeight = FontWeights.Bold, Foreground = ColorOf(ink), VerticalAlignment = VerticalAlignment.Center };
        }

        void SourceLine(DockPanel main, string label, string caption, string status, string note, string tone, bool fileName = false)
        {
            var strip = new Grid { Margin = new Thickness(0, 0, 0, 10), SnapsToDevicePixels = true };
            strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
            strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
            var source = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            source.Children.Add(ToolRule(label, true));
            var name = SourceName(caption, "RailInk");
            name.Margin = new Thickness(0, 3, 0, 0);
            source.Children.Add(name);
            strip.Children.Add(new Border { Background = ColorOf("Rail"), Padding = new Thickness(16, 8, 16, 9), Child = source });

            var result = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            result.Children.Add(new Border { Background = ColorOf(tone + "Bg"), BorderBrush = ColorOf(tone), BorderThickness = new Thickness(3, 0, 0, 0),
                Padding = new Thickness(10, 5, 10, 5), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = status, Foreground = ColorOf(tone), FontWeight = FontWeights.Bold, FontSize = 14 } });
            // Only file names may elide. Warnings and scope limitations must always wrap.
            var detail = fileName ? SourceName(note, "Ink") : Paragraph(note);
            detail.Margin = new Thickness(14, 0, 0, 0);
            detail.VerticalAlignment = VerticalAlignment.Center;
            result.Children.Add(detail);
            var panel = new Border { Background = ColorOf("Card"), BorderBrush = ColorOf("Line"), BorderThickness = new Thickness(0, 1, 1, 1),
                Padding = new Thickness(16, 6, 16, 6), Child = result };
            Grid.SetColumn(panel, 1);
            strip.Children.Add(panel);
            Top(main, strip);
            if (enteringTool) Reveal(source, -8, 0, 0, 260);
        }

        // Empty states use a fixed drafting grid. Only the illustration scales, never text or controls.
        Viewbox ToolDiagram()
        {
            var sheet = new Canvas { Width = 256, Height = 160, IsHitTestVisible = false };
            Action<string, Brush, Brush, double> draw = (path, fill, stroke, width) => sheet.Children.Add(
                new System.Windows.Shapes.Path { Data = Geometry.Parse(path), Fill = fill, Stroke = stroke, StrokeThickness = width });
            Brush guide = TintOf("RailInk", .26), paper = ColorOf("RailInk"), dark = ColorOf("Rail"), signal = ColorOf("Signal");
            draw("M20,6 V154 M236,6 V154 M6,20 H250 M6,140 H250 M128,6 V154 M6,80 H250", null, guide, .7);
            draw("M15,20 H25 M20,15 V25 M231,20 H241 M236,15 V25 M15,140 H25 M20,135 V145 M231,140 H241 M236,135 V145", null, paper, 1);
            if (section == Section.Health)
            {
                draw("M86,20 H149 L170,41 V140 H86 V70 H91 V46 H86 Z", dark, paper, 1.5);
                draw("M96,84 H160 V130 H96 Z", paper, null, 0);
                draw("M101,34 V56 M109,34 V56 M117,34 V56 M125,34 V56 M133,34 V56 M141,34 V56 M149,39 V56", null, signal, 5);
                draw("M104,95 H137 M104,101 H124 M104,120 H152", null, dark, 2);
            }
            else if (section == Section.Modules)
            {
                draw("M80,32 H176 V128 H80 Z", dark, paper, 1.5);
                draw("M96,48 H160 V112 H96 Z M104,56 H152 V104 H104 Z", null, guide, 1);
                draw("M114,96 V64 H144 L136,73 L144,82 H117 V96 Z", signal, null, 0);
                draw("M96,20 V32 M112,20 V32 M128,20 V32 M144,20 V32 M160,20 V32 M96,128 V140 M112,128 V140 M128,128 V140 M144,128 V140 M160,128 V140", null, paper, 3);
                draw("M68,48 H80 M68,64 H80 M68,80 H80 M68,96 H80 M68,112 H80 M176,48 H188 M176,64 H188 M176,80 H188 M176,96 H188 M176,112 H188", null, paper, 3);
            }
            else if (section == Section.Pair)
            {
                draw("M44,30 H88 L106,48 V130 H44 Z M150,30 H194 L212,48 V130 H150 Z", dark, paper, 1.5);
                draw("M88,30 V48 H106 M194,30 V48 H212 M55,62 H95 M55,72 H84 M55,104 H95 M161,62 H201 M161,72 H190 M161,104 H201", null, paper, 1.5);
                draw("M55,88 H82 M161,88 H201", null, signal, 6);
                draw("M112,80 H144 M118,74 L112,80 118,86 M138,74 L144,80 138,86", null, paper, 1);
            }
            else
            {
                draw("M48,94 L128,130 208,94 V104 L128,140 48,104 Z M48,75 L128,111 208,75 V85 L128,121 48,85 Z", dark, paper, 1.4);
                draw("M48,56 L128,20 208,56 128,92 Z", paper, paper, 1.4);
                draw("M48,56 V66 L128,102 208,66 V56 L128,92 Z", dark, paper, 1.4);
                draw("M80,42 L160,78 176,71 96,35 Z", dark, null, 0);
                draw("M160,78 V88 L176,81 V71 Z", signal, null, 0);
            }
            return new Viewbox { Child = sheet, MaxWidth = 400, MaxHeight = 250, Margin = new Thickness(18) };
        }

        UIElement ToolLanding(string label, string title, string note, Button action = null)
        {
            var page = new Grid { Background = ColorOf("Card") };
            page.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
            page.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            var text = new StackPanel { Margin = new Thickness(32, 18, 32, 18), MaxWidth = 570, VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(ToolRule(label, false));
            var heading = Paragraph(title, true);
            heading.FontWeight = FontWeights.Bold;
            heading.FontSize = 23;
            heading.LineHeight = 32;
            heading.Margin = new Thickness(0, 13, 0, 7);
            text.Children.Add(heading);
            text.Children.Add(Paragraph(note));
            if (action != null)
            {
                action.HorizontalAlignment = HorizontalAlignment.Left;
                action.Margin = new Thickness(0, 16, 0, 0);
                text.Children.Add(action);
            }
            page.Children.Add(new ScrollViewer { Content = text, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalContentAlignment = VerticalAlignment.Center });
            var diagram = ToolDiagram();
            var plate = new Border { Background = ColorOf("Rail"), Child = diagram };
            Grid.SetColumn(plate, 1);
            page.Children.Add(plate);
            if (enteringTool)
            {
                Reveal(heading, -8, 0, 30, 245);
                Reveal(diagram, 0, 8, 64, 265);
            }
            return new Border { BorderBrush = ColorOf("Line"), BorderThickness = new Thickness(1), Child = page };
        }

        StackPanel ToolReading(string label, object value, string tone = "Ink")
        {
            string text = Convert.ToString(value);
            var reading = new StackPanel { Margin = new Thickness(16, 6, 8, 6), VerticalAlignment = VerticalAlignment.Center };
            reading.Children.Add(new TextBlock { Text = label, FontSize = 13, Foreground = ColorOf("Sub") });
            var figure = new TextBlock { Text = text, ToolTip = text, TextTrimming = TextTrimming.CharacterEllipsis,
                FontSize = text.Length > 8 ? 21 : 26, FontFamily = WideFace, FontWeight = FontWeights.Bold, Foreground = ColorOf(tone) };
            System.Windows.Documents.Typography.SetNumeralAlignment(figure, FontNumeralAlignment.Tabular);
            reading.Children.Add(figure);
            return reading;
        }

        void ToolReadings(DockPanel main, params StackPanel[] readings)
        {
            var strip = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, SnapsToDevicePixels = true };
            for (int i = 0; i < readings.Length; i++)
            {
                var cell = new Grid();
                cell.Children.Add(new Border { Background = ColorOf("Line"), Width = 1, HorizontalAlignment = HorizontalAlignment.Left });
                cell.Children.Add(new Border { Background = ColorOf("Ink"), Width = 2, Height = 9,
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top });
                cell.Children.Add(readings[i]);
                strip.Children.Add(cell);
                if (enteringTool) Reveal(readings[i], 0, 6, 45 * (i + 1), 260);
            }
            Top(main, new Border { Background = ColorOf("Card"), BorderBrush = ColorOf("Line"), BorderThickness = new Thickness(0, 1, 1, 1),
                Margin = new Thickness(0, 0, 0, 10), Child = strip });
        }

        DataGrid ToolTable(params object[] columns)
        {
            var grid = Table(columns);
            var header = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader), grid.ColumnHeaderStyle);
            header.Setters.Add(new Setter(Control.BorderBrushProperty, TintOf("RailInk", .2)));
            header.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 1, 0)));
            header.Setters.Add(new Setter(Control.FontSizeProperty, 13.0));
            grid.ColumnHeaderStyle = header;
            grid.ColumnHeaderHeight = 36;
            grid.SnapsToDevicePixels = true;
            return grid;
        }

        void ToolNumbers(DataGrid grid, params int[] indexes)
        {
            var header = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader), grid.ColumnHeaderStyle);
            header.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Right));
            header.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(4, 0, 12, 0)));
            foreach (int index in indexes)
            {
                var column = (DataGridTextColumn)grid.Columns[index];
                column.HeaderStyle = header;
                var text = new Style(typeof(TextBlock), column.ElementStyle);
                text.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right));
                text.Setters.Add(new Setter(TextBlock.FontFamilyProperty, WideFace));
                text.Setters.Add(new Setter(System.Windows.Documents.Typography.NumeralAlignmentProperty, FontNumeralAlignment.Tabular));
                text.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(4, 0, 12, 0)));
                column.ElementStyle = text;
            }
        }

        void ToolSearch(DockPanel main, DataGrid grid, int initial, string[] filters, Func<int, string, System.Collections.IEnumerable> select, params Button[] actions)
        {
            Search(main, grid, initial, filters, select, actions);
            // The shared search also refreshes ItemsSource on each keystroke. Only animate an explicit filter change.
            main.AddHandler(System.Windows.Controls.Primitives.Selector.SelectionChangedEvent, new SelectionChangedEventHandler((s, e) =>
            {
                if (e.OriginalSource is ComboBox) Reveal(grid, -8, 0, 0, 260);
            }));
        }

        DockPanel HealthPage()
        {
            var main = Page("环境体检", "无需导入整合包。体检只检查文件布局和已有状态，不判断硬件好坏。",
                ToolButton("选择电脑副本", Compare), ToolButton(card != null && card.IsCopy ? "重查副本" : "刷新设备", () =>
                {
                    if (card != null && card.IsCopy) ReinspectCopy();
                    else Refresh();
                }), ToolButton("脱敏报告", PreviewReport, true));
            if (card == null)
            {
                main.Children.Add(ToolLanding("LOCAL COPY", "从电脑上的 SD 卡副本开始",
                    "选择包含 atmosphere/package3 的副本目录，核对核心文件、模块自启标志和存档导出目录。\n无需连接 SD 卡，检查不会改写副本。",
                    ToolButton("选择电脑副本", Compare, true)));
                return main;
            }
            var rows = Finding.Evaluate(card, inventory, history, package);
            var attention = rows.Count(f => f.Level == "关注" || f.Level == "停止");
            bool stopped = rows.Any(f => f.Level == "停止");
            SourceLine(main, "CHECK TARGET", TargetCaption(), stopped ? "检查已停止" : attention > 0 ? attention + " 项需核对" : "未见明显异常",
                stopped ? "请先查看下方的停止原因和建议。" : attention > 0 ? "需要关注的项目已排在表格前面。" : "本次仅核对文件与已有状态，不代表可以安全启动。",
                stopped ? "Red" : attention > 0 ? "Gold" : "Blue");
            if (card.OffersWarning)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
                var action = ToolButton(card.IgnoringWarning ? "恢复只读保护" : "忽略本卡告警，允许读写…", ToggleWarning);
                action.IsEnabled = !stale;
                DockPanel.SetDock(action, Dock.Right);
                row.Children.Add(action);
                var caution = ToolText(card.WarningName + (card.IgnoringWarning ? "   /   允许读写，未清除卷标记" : "   /   默认只读，建议先备份"), "Gold", 14, true);
                caution.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(caution);
                Top(main, row);
            }
            if (inventory != null)
                ToolReadings(main, ToolReading("Atmosphère", inventory.Version ?? "未知"), ToolReading("自制应用", inventory.Apps),
                    ToolReading("悬浮组件", inventory.Overlays), ToolReading("自启标志", inventory.Flags, "Gold"), ToolReading("存档导出目录", inventory.Exports));
            var table = ToolTable("结果", "Level", 92, "检查项", "Label", 138, "检查依据与建议", "Detail", 0);
            var advice = table.Columns[2] as DataGridTextColumn;
            if (advice != null)
            {
                var text = new Style(typeof(TextBlock), advice.ElementStyle);
                text.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
                text.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(11, 6, 10, 6)));
                advice.ElementStyle = text;
                table.MinRowHeight = 40;
                table.RowHeight = Double.NaN;
            }
            table.ItemsSource = rows.OrderByDescending(f => f.Level == "停止").ThenByDescending(f => f.Level == "关注").ToList();
            main.Children.Add(table);
            return main;
        }

        async void ReinspectCopy() { if (card != null && card.IsCopy && !Busy) await Inspect(); }

        sealed class ModuleRow
        {
            public ModuleInfo Current, Incoming;
            public string Id { get { return (Current ?? Incoming).Id; } }
            public string Disk { get { return Current == null ? "—" : Current.State; } }
            public string Pack { get { return Incoming == null ? "—" : Incoming.State; } }
            public string Note { get; set; }
            public bool Unusual { get { return (Current != null && Current.Flag && !Current.Eligible) || (Incoming != null && Incoming.Flag && !Incoming.Eligible); } }
        }

        DockPanel ModulesPage()
        {
            var main = Page("插件排查", "按模块 ID 对照自启标志和主文件。只显示支持的模块，不推断运行状态。",
                ToolButton("选择电脑副本", Compare), ToolButton("换包工作台", () => Navigate(Section.Home)));
            var incoming = ModuleInfo.From(package);
            var local = inventory == null ? new Dictionary<string, ModuleInfo>(Safe.Ignore) : inventory.Modules.ToDictionary(m => m.Id, Safe.Ignore);
            var rows = new List<ModuleRow>();
            foreach (string id in local.Keys.Union(incoming.Keys, Safe.Ignore).OrderBy(n => n, Safe.Ignore))
            {
                var row = new ModuleRow();
                local.TryGetValue(id, out row.Current);
                incoming.TryGetValue(id, out row.Incoming);
                if (row.Unusual) row.Note = "核对标志大小或配套的 exefs.nsp";
                else if (inventory == null) row.Note = "未读取目标，仅预览包内模块";
                else if (package == null) row.Note = "未导入整合包";
                else if (row.Current == null) row.Note = "仅包内有，默认不引入";
                else if (row.Incoming == null) row.Note = "仅目标有，默认保留";
                else row.Note = "两侧均有，不代表版本相同";
                rows.Add(row);
            }
            SourceLine(main, "MODULE SOURCE", TargetCaption(), "工作台整合包", package == null ? "尚未导入，可在换包工作台选择。" : package.Name,
                "Blue", package != null);
            if (rows.Count == 0)
            {
                main.Children.Add(ToolLanding("BOOT FLAGS", inventory == null && package == null ? "先选择模块来源" : "未识别到受支持的常驻模块",
                    "选择电脑副本，或在换包工作台导入整合包。这里只对照 boot2.flag 和 exefs.nsp。\n普通 MOD 和悬浮菜单不等于自启模块。",
                    ToolButton("选择电脑副本", Compare, true)));
                return main;
            }
            bool allow = CanWrite;
            Notice(main, allow ? "暂停会写入 SD 卡：只暂存一项 boot2.flag，不改模块主文件。本次操作将替代上一次回退点。" :
                "当前只读。仅健康、无未完成操作的可移动卡可暂停配套模块。", allow ? "Gold" : "Blue");
            var grid = ToolTable("模块 ID", "Id", 184, "目标", "Disk", 140, "工作台整合包", "Pack", 155, "说明", "Note", 0);
            var idColumn = grid.Columns[0] as DataGridTextColumn;
            if (idColumn != null) idColumn.FontFamily = new FontFamily("Consolas");
            var note = (DataGridTextColumn)grid.Columns[3];
            var noteStyle = new Style(typeof(TextBlock), note.ElementStyle);
            var unusual = new DataTrigger { Binding = new System.Windows.Data.Binding("Unusual"), Value = true };
            unusual.Setters.Add(new Setter(TextBlock.ForegroundProperty, ColorOf("Gold")));
            unusual.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.SemiBold));
            noteStyle.Triggers.Add(unusual);
            note.ElementStyle = noteStyle;
            var pause = ToolButton("暂停所选自启", () => PauseSelected(grid.SelectedItem as ModuleRow));
            pause.ToolTip = allow ? "请选择目标侧自启标志和主文件配套的模块。写卡前仍需核对明细并确认盘符。" : "当前只读，不能暂停自启。";
            ToolTipService.SetShowOnDisabled(pause, true);
            pause.IsEnabled = false;
            grid.SelectionChanged += (s, e) =>
            {
                var row = grid.SelectedItem as ModuleRow;
                pause.IsEnabled = allow && CanWrite && row != null && row.Current != null && row.Current.Eligible;
            };
            ToolSearch(main, grid, 0, new[] { "全部模块", "目标有自启标志", "仅目标有", "仅包内有", "异常标志" }, (i, q) =>
                rows.Where(r => (i == 0 || (i == 1 && r.Current != null && r.Current.Flag) || (i == 2 && package != null && r.Incoming == null) ||
                    (i == 3 && inventory != null && r.Current == null) || (i == 4 && r.Unusual)) && Contains(r.Id + r.Note, q)).ToList(), pause);
            return main;
        }

        async void PauseSelected(ModuleRow row)
        {
            if (section != Section.Modules || !CanWrite || row == null || row.Current == null || !row.Current.Eligible) return;
            Medium target = card;
            Plan selected = null;
            if (!await Work(Operation.Pause, "核对自启标志…", false, (log, ct) => selected = ModuleInfo.Pause(target, row.Current, ct))) return;
            if (!CanWrite || target != card || selected.Snapshot != history.Key || !Review(selected, true, "单项暂停明细 · 不换包")) return;
            await Authorize(selected, null, "暂停所选模块自启", "模块 ID：" + row.Id + "\n只暂存此模块的 boot2.flag，不更改核心或安装整合包。恢复上次将只针对这笔操作。请先确认没有依赖它的功能。");
        }

        void PickPair(bool first, bool folder)
        {
            string path;
            if (folder)
            {
                using (var picker = new System.Windows.Forms.FolderBrowserDialog { Description = "选择整合包 " + (first ? "A" : "B") + " 的目录", ShowNewFolderButton = false })
                {
                    if (picker.ShowDialog(new OwnerHandle(View)) != System.Windows.Forms.DialogResult.OK) return;
                    path = picker.SelectedPath;
                }
            }
            else
            {
                var picker = new OpenFileDialog { Title = "选择整合包 " + (first ? "A" : "B"), Filter = "整合包|*.zip;*.7z", CheckFileExists = true };
                if (picker.ShowDialog(View) != true) return;
                path = picker.FileName;
            }
            LoadPair(first ? path : null, first ? null : path);
        }

        async void LoadPair(string first, string second)
        {
            if (Busy || section != Section.Pair) return;
            var a = left;
            var b = right;
            PairComparison result = null;
            if (!await Work(Operation.Compare, "只读对比本地包…", false, (progress, ct) =>
            {
                if (first != null) a = Package.Load(first, (n, t) => progress(n, "A · " + t), ct);
                if (second != null) b = Package.Load(second, (n, t) => progress(n, "B · " + t), ct);
                if (a != null && b != null) result = new PairComparison(a, b);
                ct.ThrowIfCancellationRequested();
            })) return;
            left = a; right = b; pair = result;
            RenderSection();
        }

        Border PackageTile(bool first, Package p)
        {
            var panel = new DockPanel { SnapsToDevicePixels = true };
            string side = first ? "A" : "B";
            var index = new Grid { Width = 64, Background = ColorOf(first ? "Rail" : "RailInk") };
            index.Children.Add(new TextBlock { Text = side, FontFamily = DisplayFace, FontSize = 36, FontWeight = FontWeights.Bold,
                Foreground = ColorOf(first ? "RailInk" : "Rail"), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) });
            index.Children.Add(new Border { Background = ColorOf("Etch"), Height = 12, VerticalAlignment = VerticalAlignment.Bottom });
            panel.Children.Add(new Border { BorderBrush = ColorOf("Line"), BorderThickness = new Thickness(0, 0, 1, 0), Child = index });

            var actions = new StackPanel { Margin = new Thickness(0, 8, 10, 8), VerticalAlignment = VerticalAlignment.Center };
            var archive = ToolButton("选择压缩包", () => PickPair(first, false));
            var folder = ToolButton("选择目录", () => PickPair(first, true));
            System.Windows.Automation.AutomationProperties.SetName(archive, "整合包 " + side + "：选择压缩包");
            System.Windows.Automation.AutomationProperties.SetName(folder, "整合包 " + side + "：选择目录");
            folder.Margin = new Thickness(9, 5, 0, 0);
            actions.Children.Add(archive);
            actions.Children.Add(folder);
            DockPanel.SetDock(actions, Dock.Right);
            panel.Children.Add(actions);

            var info = new StackPanel { Margin = new Thickness(14, 7, 4, 7), VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(SourceName(p == null ? "拖入整合包 " + side : p.Name, "Ink"));
            if (p == null)
                info.Children.Add(Paragraph("支持 ZIP、7Z 或解压目录"));
            else
            {
                info.Children.Add(new TextBlock { Text = "Atmosphère  " + (p.Version ?? "未知") + "    /    " + Safe.Size(p.Length),
                    FontFamily = WideFace, FontSize = 13, Foreground = ColorOf("Ink"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 1) });
                info.Children.Add(Paragraph(p.Files.Count(f => f.Kind != Group.Protected) + " 个文件   /   " +
                    p.Files.Count(f => f.Kind == Group.Module && Layout.Flag(f.Path)) + " 个自启标志"));
            }
            panel.Children.Add(info);
            if (enteringTool) Reveal(info, first ? -8 : 8, 0, first ? 0 : 45, 270);
            var tile = Surface(panel);
            tile.Background = ColorOf("Card");
            tile.Margin = new Thickness(first ? 0 : 5, 0, first ? 5 : 0, 10);
            tile.Padding = new Thickness(0);
            tile.AllowDrop = true;
            tile.PreviewDrop += (sender, e) =>
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null || files.Length != 1 || Busy) return;
                e.Handled = true;
                LoadPair(first ? files[0] : null, first ? null : files[0]);
            };
            return tile;
        }

        DockPanel PairPage()
        {
            var reload = ToolButton("重新读取", () => LoadPair(left.Source, right.Source));
            reload.IsEnabled = pair != null;
            var invert = ToolButton("互换 A / B", () =>
            {
                var temp = left; left = right; right = temp;
                pair = left == null || right == null ? null : new PairComparison(left, right);
                RenderSection();
            });
            invert.IsEnabled = left != null || right != null;
            var summary = ToolButton("分类统计", () => PairStats(pair));
            summary.IsEnabled = pair != null;
            var main = Page("双包对比", "按相对路径与 SHA-256 比较已识别文件。仅一侧存在，不代表将删除。", summary, reload, invert);
            var tiles = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            tiles.Children.Add(PackageTile(true, left));
            tiles.Children.Add(PackageTile(false, right));
            Top(main, tiles);
            if (pair == null)
            {
                var use = ToolButton("读取工作台整合包", () => LoadPair(left == null ? package.Source : null, left == null ? null : package.Source));
                use.Visibility = package == null ? Visibility.Collapsed : Visibility.Visible;
                main.Children.Add(ToolLanding("LOCAL PACKAGES", left == null && right == null ? "拖入两套整合包，查看文件差异" :
                    "再选择整合包 " + (left == null ? "A" : "B"), "可以一次拖入两个包，也可以分别放入上方的 A、B 区域。无需接卡，不会写卡。\n只比较受支持的文件，排除存档、密钥和设备专属设置。", use));
                return main;
            }
            var snapshot = pair;
            ToolReadings(main, ToolReading("仅 A 有", pair.OnlyA, "Blue"), ToolReading("仅 B 有", pair.OnlyB, "Green"),
                ToolReading("内容有变化", pair.Changed, "Gold"), ToolReading("内容相同", pair.Same));
            var grid = ToolTable("差异", "State", 98, "相对路径", "Path", 0, "类别", "Category", 175, "A 大小", "SizeA", 112, "B 大小", "SizeB", 112);
            ToolNumbers(grid, 3, 4);
            var lines = ToolButton("查看配置差异", () => ShowLines(snapshot, grid.SelectedItem as PairRow), true);
            lines.ToolTip = "选择两侧都有且内容不同的文本配置，也可双击对应行查看。";
            ToolTipService.SetShowOnDisabled(lines, true);
            lines.IsEnabled = false;
            grid.SelectionChanged += (s, e) => lines.IsEnabled = grid.SelectedItem is PairRow && ((PairRow)grid.SelectedItem).Config;
            grid.MouseDoubleClick += (s, e) => { if (lines.IsEnabled && ItemsControl.ContainerFromElement(grid, e.OriginalSource as DependencyObject) is DataGridRow) ShowLines(snapshot, grid.SelectedItem as PairRow); };
            ToolSearch(main, grid, snapshot.Rows.Count == snapshot.Same ? 5 : 0, new[] { "只看差异", "有变化的配置", "仅 A 有", "仅 B 有", "模块", "全部文件" }, (i, q) =>
                snapshot.Rows.Where(r => (i == 5 || (i == 0 && r.State != "相同") || (i == 1 && r.Config) || (i == 2 && r.Right == null) ||
                    (i == 3 && r.Left == null) || (i == 4 && r.Kind == Group.Module)) && Contains(r.Path + " " + r.Category, q)).ToList(), lines);
            return main;
        }

        void PairStats(PairComparison snapshot)
        {
            if (snapshot != null) PresentDialog(PairStatsDialog(snapshot));
        }

        Window PairStatsDialog(PairComparison snapshot)
        {
            var page = new DockPanel();
            ToolReadings(page, ToolReading("A 文件数", snapshot.Rows.Count(r => r.Left != null)),
                ToolReading("B 文件数", snapshot.Rows.Count(r => r.Right != null)),
                ToolReading("内容变化", snapshot.Changed, "Gold"), ToolReading("内容相同", snapshot.Same));
            var grid = ToolTable("类别", "Label", 0, "A 文件数", "A", 94, "B 文件数", "B", 94, "仅 A", "OnlyA", 75, "仅 B", "OnlyB", 75,
                "内容变化", "Changed", 96, "相同", "Same", 80);
            grid.Columns[0].MinWidth = 178;
            ToolNumbers(grid, 1, 2, 3, 4, 5, 6);
            var groups = snapshot.Rows.GroupBy(r => r.Kind).OrderBy(g => g.Key).Select(g => new {
                Label = Layout.Names[(int)g.Key], A = g.Count(r => r.Left != null), B = g.Count(r => r.Right != null),
                OnlyA = g.Count(r => r.Right == null), OnlyB = g.Count(r => r.Left == null), Changed = g.Count(r => r.State == "有变化"),
                Same = g.Count(r => r.State == "相同")
            }).ToList();
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var count = ToolText("", "Sub", 13, true);
            count.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(count, Dock.Right);
            row.Children.Add(count);
            var differences = Check("只看有差异的类别", false);
            row.Children.Add(differences);
            Top(page, row);
            var info = ToolText("仅统计两包中可识别的文件。上方合计不随筛选改变；仅一侧存在不表示要删除。");
            info.Margin = new Thickness(0, 10, 0, 0);
            DockPanel.SetDock(info, Dock.Bottom);
            page.Children.Add(info);
            Action update = () =>
            {
                grid.ItemsSource = differences.IsChecked == true ? groups.Where(g => g.Changed + g.OnlyA + g.OnlyB > 0).ToList() : groups;
                count.Text = "显示  " + grid.Items.Count + " / " + groups.Count + " 类";
            };
            differences.Checked += (s, e) => update();
            differences.Unchecked += (s, e) => update();
            update();
            page.Children.Add(grid);
            var dialog = BuildDialog("双包分类统计", page, null, 844, 620, label: "PACKAGE COMPARISON");
            dialog.MinWidth = Math.Min(dialog.Width, 632);
            return dialog;
        }

        async void ShowLines(PairComparison snapshot, PairRow row)
        {
            if (Busy || row == null || !row.Config) return;
            List<LineChange> changes = null;
            if (!await Work(Operation.Config, "复核两侧配置内容…", false, (progress, ct) => changes = snapshot.Lines(row, ct))) return;
            var root = new DockPanel();
            Top(root, Paragraph(row.Path, true));
            var diff = changes.Where(c => c.Side != "相同").ToList();
            string legend = diff.Count == 0 ? "文本相同，原始字节不同（可能是 BOM 或换行格式）。" : "− A  仅 A 有此行    /    + B  仅 B 有此行。";
            Top(root, Paragraph(legend + "  配置可能含隐私，仅本地展示，不进入报告。"));
            var grid = ToolTable("来源", "Side", 86, "A 行", "LineA", 72, "B 行", "LineB", 72, "文本内容（选中后可复制）", "Content", 0);
            ToolNumbers(grid, 1, 2);
            ((DataGridTextColumn)grid.Columns[3]).FontFamily = new FontFamily("Consolas, Microsoft YaHei UI");
            var changed = Check("只看差异行", diff.Count != 0);
            Top(root, changed);
            grid.ItemsSource = diff.Count > 0 ? diff : changes;
            changed.Checked += (s, e) => grid.ItemsSource = diff;
            changed.Unchecked += (s, e) => grid.ItemsSource = changes;
            root.Children.Add(grid);
            Dialog("配置逐行对比", root, null, 890, 630, label: "CONFIG DIFF");
        }

        DockPanel BackupsPage()
        {
            var open = ToolButton("打开备份 ZIP", PickBackup, true);
            var copy = ToolButton("备份到电脑", Export);
            copy.IsEnabled = card != null && card.Exportable && !card.IsCopy && !stale;
            var main = Page("备份中心", "打开已有 ZIP 核对内容，或从已识别的 SD 卡导出文件。", copy, open);
            if (audit == null)
            {
                Notice(main, "备份只包含已导出的存档、所选应用和设置，不是整卡备份，也不包含系统内部存档。", "Blue");
                main.Children.Add(ToolLanding("BACKUP ZIP", "拖入一份备份 ZIP，核对文件",
                    "有内置清单时，逐个核对文件的 SHA-256。校验通过后，可将所选文件另存为新 ZIP。\n旧备份没有清单时只能查看列表，无法验证内容或另存。"));
                return main;
            }
            var snapshot = audit;
            SourceLine(main, "BACKUP ZIP", Path.GetFileName(snapshot.Source), snapshot.Verified ? "清单校验通过" : "没有校验清单",
                snapshot.Verified ? "不能据此确认备份来源或存档是否可用。" : "仅显示文件列表，未校验内容，不能另存所选文件。",
                snapshot.Verified ? "Green" : "Gold");
            ToolReadings(main, ToolReading("全部文件", snapshot.Files.Count),
                ToolReading("导出存档文件", snapshot.Files.Count(f => f.Category == "导出存档")),
                ToolReading("应用组件", snapshot.Files.Count(f => f.Category == "应用组件")),
                ToolReading("个人设置", snapshot.Files.Count(f => f.Category == "个人设置")),
                ToolReading("原始大小", Safe.Size(snapshot.Files.Sum(f => f.Length))));
            var grid = ToolTable("类别", "Category", 145, "备份内路径（Ctrl / Shift 多选）", "Path", 0, "大小", "Size", 122);
            ToolNumbers(grid, 2);
            grid.SelectionMode = DataGridSelectionMode.Extended;
            var subset = ToolButton("另存所选 ZIP", () => SaveSubset(snapshot, grid.SelectedItems.Cast<BackupFile>().ToList()));
            subset.ToolTip = snapshot.Verified ? "按住 Ctrl 或 Shift 多选文件，另存为新的电脑 ZIP，不写回 SD 卡。" : "这份备份没有校验清单，只能查看列表。";
            ToolTipService.SetShowOnDisabled(subset, true);
            subset.IsEnabled = false;
            grid.SelectionChanged += (s, e) => subset.IsEnabled = snapshot.Verified && grid.SelectedItems.Count > 0;
            string[] categories = { "全部文件", "导出存档", "应用组件", "个人设置" };
            ToolSearch(main, grid, 0, categories, (i, q) => snapshot.Files.Where(f => (i == 0 || f.Category == categories[i]) && Contains(f.Path, q)).ToList(),
                ToolButton("重新校验", () => AuditBackup(snapshot.Source)), subset, ToolButton("关闭备份", () => { audit = null; RenderSection(); }));
            return main;
        }

        void PickBackup()
        {
            var dialog = new OpenFileDialog { Title = "选择本工具导出的电脑备份", Filter = "备份 ZIP|*.zip", CheckFileExists = true };
            if (dialog.ShowDialog(View) == true) AuditBackup(dialog.FileName);
        }

        async void AuditBackup(string path)
        {
            if (Busy || section != Section.Backups) return;
            audit = null;
            RenderSection();
            BackupAudit result = null;
            if (!await Work(Operation.Audit, "读取备份清单…", false, (log, ct) => result = BackupAudit.Read(path, log, ct))) return;
            audit = result;
            RenderSection();
        }

        async void SaveSubset(BackupAudit snapshot, List<BackupFile> selected)
        {
            if (Busy || !snapshot.Verified || selected.Count == 0) return;
            var dialog = new SaveFileDialog { Title = "将 " + selected.Count + " 项另存为新 ZIP（不回写到卡）", Filter = "备份 ZIP|*.zip",
                FileName = "SwitchPack-Subset-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip", OverwritePrompt = false };
            if (dialog.ShowDialog(View) != true) return;
            string dest = dialog.FileName;
            if (await Work(Operation.Export, "核对并另存所选文件…", false, (log, ct) => snapshot.Subset(dest, selected, log, ct)))
                Message("所选文件已另存", "已校验新 ZIP 中的 " + selected.Count + " 项，原备份未改动。未写回 SD 卡。\n\n" + dest);
        }
    }
}
