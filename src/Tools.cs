using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace SwitchPack
{
    // Tool pages deliberately have no Apply button. Their package pair and backup never feed the deployment plan.
    partial class Shell
    {
        internal enum Section { Maintenance, Games, Errors, Health, Modules, Backups, Home, Pair, Log, Themes, Companion }
        Section section = Section.Home;
        readonly List<Button> navigation = new List<Button>();
        readonly List<Activity> activities = new List<Activity>();
        Package left, right;
        PairComparison pair;
        BackupAudit audit;

        static readonly string[] Titles = { "维护中枢", "游戏排障", "报错查询", "环境体检", "插件排查", "备份中心", "换包工作台", "双包对比", "操作记录", "主题工坊", "陪伴空间", "文件校验" };
        static readonly string[] IndexNames = { "MAINTENANCE", "GAME DIAGNOSTICS", "ERROR INDEX", "SYSTEM CHECK", "MODULES", "BACKUP CENTER", "DEPLOYMENT", "COMPARISON", "ACTIVITY LOG", "APPEARANCE", "COMPANION", "SHA-256" };
        static readonly string[] Symbols = { "\uE80F", "\uE7FC", "\uE721", "\uE9D9", "\uE74C", "\uE896", "\uE8B7", "\uE8AB", "\uE81C", "\uE790", "\uE8BD", "\uE9F9" };
        bool Switching { get { return Get<Grid>("Switcher").Visibility == Visibility.Visible; } }
        IInputElement priorFocus;

        void InitNavigation()
        {
            On("Station", () => Navigate(Section.Maintenance));
            On("EditCover", () => Navigate(Section.Themes));
            On("SwitchTools", ToggleSwitcher);
            On("Dismiss", ToggleSwitcher);
            var panel = Get<System.Windows.Controls.Primitives.UniformGrid>("Navigation");
            var query = Get<TextBox>("SwitchQuery");
            On("ResetSwitch", () => { query.Clear(); query.Focus(); });
            var shade = Get<Grid>("Switcher");
            shade.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == shade) ToggleSwitcher(); };
            query.TextChanged += (s, e) => FilterTools(query.Text);
            query.KeyDown += (s, e) =>
            {
                var first = navigation.FirstOrDefault(b => b.Visibility == Visibility.Visible);
                if (first == null || (e.Key != Key.Enter && e.Key != Key.Down)) return;
                e.Handled = true;
                if (e.Key == Key.Enter) OpenTool(navigation.IndexOf(first));
                else first.Focus();
            };
            for (int i = 0; i < Titles.Length; ++i)
            {
                int index = i;
                var contents = new StackPanel { Orientation = Orientation.Horizontal };
                contents.Children.Add(new TextBlock { Style = null, Text = Symbols[i], FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 19,
                    VerticalAlignment = VerticalAlignment.Center });
                var names = new StackPanel { Margin = new Thickness(13, 0, 0, 0) };
                names.Children.Add(new TextBlock { Style = null, Text = Titles[i], FontSize = 15 });
                names.Children.Add(new TextBlock { Style = null, Text = IndexNames[i], FontFamily = WideFace, FontSize = 11, Opacity = .76 });
                contents.Children.Add(names);
                var button = new Button { Content = contents, ToolTip = Titles[i], Height = 54, Padding = new Thickness(17, 0, 0, 0),
                    HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(4), BorderThickness = new Thickness(1) };
                System.Windows.Automation.AutomationProperties.SetName(button, Titles[i]);
                button.Click += (s, e) => OpenTool(index);
                navigation.Add(button);
                panel.Children.Add(button);
            }
            View.SizeChanged += (s, e) => LayoutNavigation(e.NewSize.Width);
            LayoutNavigation(View.Width);
        }

        void OpenTool(int index)
        {
            if (Busy || !Switching) return;
            ToggleSwitcher();
            if (index == Titles.Length - 1) VerifyLocal();
            else Navigate((Section)index);
        }

        void FilterTools(string term)
        {
            term = term.Trim();
            int count = 0;
            string first = null;
            for (int i = 0; i < navigation.Count; ++i)
            {
                bool show = Contains(Titles[i], term) || Contains(IndexNames[i], term);
                // Typing must never hide a match behind a delayed entrance. The
                // stagger belongs to opening the palette, not to individual keys.
                SettleReveal(navigation[i]);
                navigation[i].Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                if (!show) continue;
                if (count == 0) first = Titles[i];
                count++;
            }
            Get<StackPanel>("SwitchEmpty").Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
            bool typing = Get<TextBox>("SwitchQuery").Text.Length != 0;
            Label("SwitchHint").Visibility = typing ? Visibility.Collapsed : Visibility.Visible;
            Button("ResetSwitch").IsEnabled = typing;
            Text("SwitchCount", count + " / " + navigation.Count);
            Text("SwitchHelp", count == 0 ? "清空后显示所有工具    /    Esc 返回" :
                (typing ? "Enter 打开「" + first + "」" : "Enter 打开首项") + "    /    方向键选择    /    Esc 返回");
        }

        void ToggleSwitcher()
        {
            if (Busy && !Switching) return;
            bool open = !Switching;
            if (open) priorFocus = Keyboard.FocusedElement;
            ChangeHover(null);
            StopMotion(true); // Preserve the persistent tab and its release; settle the covered layer.
            Get<Grid>("Desk").IsEnabled = !open;
            Get<Grid>("Switcher").Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (open)
            {
                var query = Get<TextBox>("SwitchQuery");
                if (query.Text.Length == 0) FilterTools(""); else query.Clear();
                Reveal(Get<Border>("CommandPanel"), 0, 12, 0, 226);
                if (Live && !Economy)
                {
                    for (int i = 0; i < navigation.Count; i++)
                        Reveal(navigation[i], -8, 0, 32 + i / 3 * 24 + i % 3 * 9, 205);
                    var hatch = new ScaleTransform();
                    Get<Border>("QuickHatch").RenderTransform = hatch;
                    Tween(hatch, ScaleTransform.ScaleXProperty, 0, 1, 255, Decel, 38);
                    Tween(Get<Grid>("Switcher"), UIElement.OpacityProperty, .64, 1, 145, Decel);
                }
                query.Focus();
            }
            else
            {
                if (priorFocus != null) Keyboard.Focus(priorFocus);
                priorFocus = null;
            }
            UpdateAmbient(); UpdateParticles();
        }

        void LayoutNavigation(double width)
        {
            var detail = width < 1090 ? Visibility.Collapsed : Visibility.Visible;
            Get<Border>("VersionLabel").Visibility = Get<Border>("ShortcutLabel").Visibility = detail;
            foreach (var id in new[] { "Station", "Palette", "MusicRoom" })
            {
                var tab = Button(id);
                tab.Padding = new Thickness(width < 1090 ? 9 : 17, 3, width < 1090 ? 9 : 17, 0);
                ((StackPanel)tab.Content).Children[0].Visibility = width < 920 ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        void Navigate(Section next)
        {
            if (Busy) return;
            var previous = section;
            if (next == previous && (next == Section.Maintenance || next == Section.Themes || next == Section.Companion)) return;
            string oldTab = TopTab;
            if (previous == Section.Maintenance && stationFocus != null) stationFocus(false);
            section = next;
            // Another main-tab click before the marker landed: keep the travel cue,
            // but show the destination immediately instead of blanking it a second time.
            bool redirect = oldTab != TopTab && mainRail.Shift.HasAnimatedProperties;
            if (next == Section.Games && previous != next) nextGameMotion = GameMotion.Enter;
            if (previous != next)
            {
                ChangeHover(null);
                StopMotion(true);
                if (previous == Section.Maintenance || next == Section.Maintenance || previous == Section.Games || next == Section.Games)
                    DrawScenery();
                else if (studio == Studio.Frame && (previous == Section.Themes || next == Section.Themes))
                    RefreshFraming();
            }
            if (next == Section.Companion) Get<ScrollViewer>("CompanionViewport").ScrollToTop();
            if (next == Section.Themes) Get<ScrollViewer>("ThemeViewport").ScrollToTop();
            Get<ScrollViewer>("ToolViewport").ScrollToTop();
            // A theme refresh, new scan or table filter is not page navigation.
            enteringTool = previous != next && !redirect && Live && !TargetBlocked;
            try { RenderSection(); }
            finally { enteringTool = false; }
            Paint();
            Guide();
            if (oldTab != TopTab) Glide(mainRail, Button(TopTab), true);
            if (previous != next && next == Section.Themes) AlignStudio(false);
            if (previous != next && !redirect) PageEntrance(next == Section.Maintenance || (int)next < (int)previous ? -1 : 1);
        }

        void PaintNavigation()
        {
            PaintThemeNavigation();
            PaintCompanion();
            var home = section == Section.Home ? Visibility.Visible : Visibility.Collapsed;
            Get<ScrollViewer>("Viewport").Visibility = home;
            foreach (string id in new[] { "Undo", "Verify", "Apply" }) Button(id).Visibility = home;
            var tools = Get<ContentControl>("ToolsBody");
            Get<ScrollViewer>("ToolViewport").Visibility = section == Section.Home || section == Section.Themes || section == Section.Companion ? Visibility.Collapsed : Visibility.Visible;
            tools.IsEnabled = !Busy;
            if (Busy && Switching) ToggleSwitcher();
            Button("SwitchTools").IsEnabled = Button("EditCover").IsEnabled = !Busy;
            Get<StackPanel>("CoverChooser").IsEnabled = !Busy && !TargetBlocked;
            string activeTab = TopTab;
            foreach (var id in new[] { "Station", "Palette", "MusicRoom" })
            {
                var tab = Button(id);
                tab.IsEnabled = !Busy;
                tab.BorderBrush = Brushes.Transparent;
                tab.FontWeight = FontWeights.SemiBold;
                var symbol = (TextBlock)((StackPanel)tab.Content).Children[0];
                symbol.SetResourceReference(TextBlock.ForegroundProperty, id == activeTab ? "Signal" : "RailInk");
                tab.Opacity = id == activeTab ? 1 : .68;
            }
            for (int i = 0; i < navigation.Count; i++)
            {
                bool active = i == (int)section;
                var b = navigation[i];
                b.IsEnabled = !Busy;
                b.Background = ColorOf(active ? "Signal" : "Card");
                b.BorderBrush = ColorOf(active ? "SignalInk" : "Line");
                b.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
                b.Foreground = ColorOf(active ? "SignalInk" : "Ink");
            }
        }

        string SectionHint()
        {
            switch (section)
            {
                case Section.Maintenance: return "选择维护工具，或将崩溃报告拖入窗口。写入功能仍需单独核对和确认。";
                case Section.Games: return "按游戏 ID 关联报告和附加目录，不启动游戏、不读取存档。修改条件会清除本次复测记录。";
                case Section.Errors: return "支持完整错误码、十六进制 Result 或关键词。未收录时请查任天堂支持。";
                case Section.Health: return "仅核对文件与上次检测的卷状态，不进行修复。选择副本不需要连接 SD 卡。";
                case Section.Pair: return "两个位置互相独立。这里的选择不会改变换包工作台，也不会删除原卡文件。";
                case Section.Modules: return "暂停前要核对明细并输入盘符。只支持从工作台恢复最近一笔操作。";
                case Section.Backups: return "仅支持已导出的存档和所选文件。存档、设置及私人备份请勿公开。";
                default: return "仅保留本次会话的最近 100 项操作，关闭即清空。不会自动写日志或上传。";
            }
        }

        bool enteringTool;
        void RenderSection()
        {
            var body = Get<ContentControl>("ToolsBody");
            Get<StackPanel>("CoverChooser").IsEnabled = !Busy && !TargetBlocked;
            var viewport = Get<ScrollViewer>("ToolViewport");
            viewport.Margin = section == Section.Maintenance ? new Thickness(0) : new Thickness(28, 17, 28, 18);
            body.MinHeight = section == Section.Maintenance ? 410 : section == Section.Games ? 376 : 502;
            switch (section)
            {
                case Section.Maintenance: body.Content = MaintenancePage(); break;
                case Section.Games: body.Content = GamePage(); break;
                case Section.Errors: body.Content = ErrorPage(); break;
                case Section.Health: body.Content = HealthPage(); break;
                case Section.Pair: body.Content = PairPage(); break;
                case Section.Modules: body.Content = ModulesPage(); break;
                case Section.Backups: body.Content = BackupsPage(); break;
                case Section.Log: body.Content = LogPage(); break;
                default: body.Content = null; break;
            }
        }

        void Record(Operation op, bool success, bool cancelled)
        {
            activities.Insert(0, new Activity(op, success, cancelled));
            if (activities.Count > 100) activities.RemoveAt(100);
        }

        Button ToolButton(string text, Action action, bool primary = false)
        {
            var button = ActionButton(text, primary);
            button.Click += (sender, args) => { if (!Busy) action(); };
            return button;
        }

        StackPanel SectionHeading(string title, string chapter, double size)
        {
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var mark = new StackPanel { Orientation = Orientation.Horizontal };
            var head = new TextBlock { Text = "\u2198", FontSize = 15, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Right,
                Padding = new Thickness(0, 0, 5, 0), Foreground = ColorOf("Canvas"), RenderTransformOrigin = new Point(.75, .5) };
            var wedge = new Border { Width = 43, Height = 21, Background = ColorOf("Ink"), Child = head };
            if (enteringTool && !Economy)
            {
                var spin = new RotateTransform();
                head.RenderTransform = spin;
                Reveal(wedge, -19, 0, 0, 382);
                Tween(spin, RotateTransform.AngleProperty, -45, 0, 204, Decel, 211);
            }
            mark.Children.Add(wedge);
            mark.Children.Add(new TextBlock { Text = "//   " + chapter, FontFamily = DisplayFace,
                FontSize = 12, Foreground = ColorOf("Ink"), Margin = new Thickness(10, 0, 0, 0) });
            stack.Children.Add(mark);
            stack.Children.Add(new TextBlock { Text = title, FontSize = size, FontWeight = FontWeights.Bold, Foreground = ColorOf("Ink"), Margin = new Thickness(-1, 3, 0, 0) });
            return stack;
        }

        DockPanel Page(string title, string subtitle, params Button[] actions)
        {
            var main = new DockPanel();
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 15) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var b in actions) buttons.Children.Add(b);
            DockPanel.SetDock(buttons, Dock.Right);
            line.Children.Add(buttons);
            var stack = SectionHeading(title, IndexNames[(int)section], 29);
            if (!String.IsNullOrWhiteSpace(subtitle)) stack.Children.Add(new TextBlock { Text = subtitle, TextWrapping = TextWrapping.Wrap,
                Foreground = ColorOf("Sub"), FontSize = 13, Margin = new Thickness(0, 3, 10, 0) });
            line.Children.Add(stack);
            Top(main, line);
            return main;
        }

        Border Surface(UIElement item)
        {
            return new Border { CornerRadius = new CornerRadius(2), Background = ColorOf("Plate"), BorderBrush = ColorOf("Line"),
                BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 12), Padding = new Thickness(16, 13, 16, 13), Child = item };
        }

        void Notice(DockPanel main, string text, string color)
        {
            var content = Paragraph(text);
            content.Foreground = ColorOf(color);
            var row = new DockPanel();
            var bar = new Border { Width = 3, CornerRadius = new CornerRadius(2), Background = ColorOf(color), Margin = new Thickness(0, 0, 12, 0), Opacity = 0.86 };
            DockPanel.SetDock(bar, Dock.Left);
            row.Children.Add(bar);
            row.Children.Add(content);
            var box = Surface(row);
            box.Background = ColorOf(color + "Bg");
            box.BorderBrush = TintOf(color, 0.28);
            box.BorderThickness = new Thickness(1);
            box.Padding = new Thickness(14, 9, 14, 9);
            Top(main, box);
        }

        void Metrics(DockPanel main, params string[] values)
        {
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            for (int i = 0; i < values.Length; i += 3)
            {
                var stack = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
                stack.Children.Add(new TextBlock { Text = values[i + 1], FontWeight = FontWeights.Bold, FontSize = 23, FontFamily = WideFace,
                    TextTrimming = TextTrimming.CharacterEllipsis, Foreground = ColorOf(values[i + 2]) });
                stack.Children.Add(new TextBlock { Text = values[i], Foreground = ColorOf("Sub"), FontSize = 13, Margin = new Thickness(0, 4, 0, 0) });
                grid.Children.Add(stack);
            }
            Top(main, Surface(grid));
        }

        UIElement Empty(string title, string note, params Button[] actions)
        {
            var inner = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 660 };
            var badge = new Border { Width = 52, Height = 52, CornerRadius = new CornerRadius(26), Background = TintOf("Blue", 0.12),
                BorderBrush = TintOf("Blue", 0.30), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
            badge.Child = new TextBlock { Text = "\uE946", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 21, Foreground = ColorOf("Blue"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            inner.Children.Add(badge);
            var heading = Paragraph(title, true);
            heading.FontSize = 19;
            heading.TextAlignment = TextAlignment.Center;
            inner.Children.Add(heading);
            var detail = Paragraph(note);
            detail.TextAlignment = TextAlignment.Center;
            detail.Margin = new Thickness(0, 7, 0, 14);
            inner.Children.Add(detail);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var action in actions) buttons.Children.Add(action);
            inner.Children.Add(buttons);
            return Surface(new ScrollViewer { Content = inner, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Center });
        }

        // Each column is described by a label, property and DIP width (zero fills the remaining space).
        DataGrid Table(params object[] columns)
        {
            var grid = new DataGrid { IsReadOnly = true, AutoGenerateColumns = false, CanUserReorderColumns = false, CanUserResizeRows = false,
                CanUserAddRows = false, CanUserDeleteRows = false, HeadersVisibility = DataGridHeadersVisibility.Column, SelectionMode = DataGridSelectionMode.Single,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, HorizontalGridLinesBrush = ColorOf("Line"), Background = ColorOf("Card"),
                RowBackground = ColorOf("Card"), AlternatingRowBackground = ColorOf("Inner"), AlternationCount = 2,
                BorderBrush = ColorOf("Line"), Foreground = ColorOf("Ink"), FontSize = 13,
                EnableRowVirtualization = true, RowHeight = 38, ColumnHeaderHeight = 38 };
            var header = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
            header.Setters.Add(new Setter(Control.BackgroundProperty, ColorOf("Rail")));
            header.Setters.Add(new Setter(Control.ForegroundProperty, ColorOf("RailInk")));
            header.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 0, 0, 0)));
            header.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            header.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            header.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            grid.ColumnHeaderStyle = header;
            grid.Resources[SystemColors.HighlightBrushKey] = ColorOf("BlueBg");
            grid.Resources[SystemColors.HighlightTextBrushKey] = ColorOf("Blue");
            grid.Resources[SystemColors.InactiveSelectionHighlightBrushKey] = ColorOf("BlueBg");
            grid.Resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = ColorOf("Ink");
            for (int i = 0; i < columns.Length; i += 3)
            {
                int width = (int)columns[i + 2];
                var text = new Style(typeof(TextBlock));
                text.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(11, 0, 6, 0)));
                text.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
                text.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
                text.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding((string)columns[i + 1])));
                if (i == 0)
                {
                    text.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.SemiBold));
                    foreach (var tag in new[] { "有变化:Gold", "关注:Gold", "仅 A:Blue", "仅 B:Green", "已识别:Green", "停止:Red", "− A:Red", "+ B:Green" })
                    {
                        var parts = tag.Split(':');
                        var trigger = new DataTrigger { Binding = new Binding((string)columns[i + 1]), Value = parts[0] };
                        trigger.Setters.Add(new Setter(TextBlock.ForegroundProperty, ColorOf(parts[1])));
                        text.Triggers.Add(trigger);
                    }
                }
                grid.Columns.Add(new DataGridTextColumn { Header = (string)columns[i], Binding = new Binding((string)columns[i + 1]),
                    ElementStyle = text, Width = width > 0 ? new DataGridLength(width) : new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 54 });
            }
            return grid;
        }

        void Search(DockPanel parent, DataGrid grid, int initial, string[] filters, Func<int, string, System.Collections.IEnumerable> select, params Button[] actions)
        {
            var controls = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var filter = new ComboBox { Style = (Style)View.Resources["toolFilter"], ItemsSource = filters, SelectedIndex = initial, Width = 148, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            controls.Children.Add(filter);
            foreach (var item in actions.Reverse()) { DockPanel.SetDock(item, Dock.Right); controls.Children.Add(item); }
            var count = Paragraph("");
            count.Margin = new Thickness(11, 0, 0, 0);
            count.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(count, Dock.Right);
            controls.Children.Add(count);
            var caption = Paragraph("搜索  ");
            caption.VerticalAlignment = VerticalAlignment.Center;
            controls.Children.Add(caption);
            var query = Field();
            query.ToolTip = "输入关键词筛选下方列表";
            controls.Children.Add(query);
            Action update = () =>
            {
                grid.ItemsSource = select(filter.SelectedIndex, query.Text.Trim());
                count.Text = grid.Items.Count == 0 ? "无匹配项" : grid.Items.Count.ToString("N0") + " 项";
            };
            query.TextChanged += (sender, args) => update();
            filter.SelectionChanged += (sender, args) => update();
            update();
            Top(parent, controls);
            parent.Children.Add(grid);
        }

        static bool Contains(string text, string term)
        {
            return text.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        DockPanel LogPage()
        {
            var main = Page("操作记录", "仅记录任务类型、时间与结果，不保存文件名和报错原文。", ToolButton("预览脱敏报告", PreviewReport, true));
            if (activities.Count == 0) main.Children.Add(Empty("还没有操作记录", "本次会话完成检测或对比后，结果会显示在这里。"));
            else
            {
                var grid = Table("本地时间", "Time", 160, "任务", "Name", 0, "结果", "Result", 165);
                grid.ItemsSource = activities;
                main.Children.Add(grid);
            }
            return main;
        }

        void PreviewReport()
        {
            SavePreview(Activity.Report(card, inventory, history, package, pair, activities));
        }

        void SavePreview(string preview)
        {
            var body = new DockPanel();
            Top(body, Paragraph("仅保存下方摘要。已排除路径、设备标识、具体时间、配置值和错误原文。请先自行检查再分享。\n"));
            var text = Field();
            text.IsReadOnly = true;
            text.TextWrapping = TextWrapping.Wrap;
            text.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            text.Text = preview;
            body.Children.Add(text);
            if (!Dialog("脱敏报告预览", body, "另存为 TXT", 720, 596, label: "REPORT PREVIEW")) return;
            var file = new SaveFileDialog { Filter = "文本文件|*.txt", FileName = "SwitchPack-诊断-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt", OverwritePrompt = false };
            if (file.ShowDialog(View) != true) return;
            try { Activity.SaveReport(file.FileName, preview); Status("诊断摘要已保存到电脑", "文件不含配置内容；公开前请自行核对。"); }
            catch (Exception e) { Message("无法保存摘要", Safe.MaskError(e)); }
        }
    }
}
