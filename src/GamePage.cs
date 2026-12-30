using System;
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
        string gameLabel = "", gameTitle = "", gameCode = "";
        int gameSymptom, gameContext;
        GameSnapshot gameScan;
        CrashEvidence manualCrash;
        GameCheck check;

        // RenderSection also runs on device and theme changes. Consume each cue once.
        enum GameMotion { None, Enter, Scan, Report, Trial }
        GameMotion nextGameMotion = GameMotion.Enter;

        bool TargetBlocked
        {
            get { return stale || (card != null && ((!card.IsCopy && !card.Writable) || history == null || history.Pending != null || inventory == null)); }
        }

        // Ejecting an SD card to test on the console must not erase a manually recorded comparison.
        // Never reuse a previous scan to generate a new checklist for another device.
        void ForgetScan(bool retainChecklist = false)
        {
            gameScan = null;
            if (!retainChecklist || (check != null && check.Blocked)) check = null;
        }

        void ResetGame()
        {
            gameLabel = gameTitle = gameCode = "";
            gameSymptom = gameContext = 0;
            manualCrash = null;
            check = null;
            RenderSection();
            Guide();
        }

        async void ScanGames()
        {
            if (section != Section.Games || Busy || card == null || TargetBlocked) return;
            var disk = card;
            var previous = history;
            var inv = inventory;
            ForgetScan();
            RenderSection();
            GameSnapshot result = null;
            if (!await Work(Operation.GameScan, "只读检查附加目录和近期崩溃报告…", false,
                (log, ct) => result = GameSnapshot.Scan(disk, previous, inv, ct))) return;
            if (disk != card || history != previous || TargetBlocked) { RenderSection(); return; }
            gameScan = result;
            if (gameTitle.Length == 0) nextGameMotion = GameMotion.Scan;
            RenderSection();
            if (gameTitle.Length > 0) RunGameCheck();
            else Status("扫描完成 · 请选择对应 ID", "包含程序或模块的 ID，不是已安装游戏清单。不会读取游戏和存档内容。");
        }

        void PickCrash()
        {
            if (Busy) return;
            var dialog = new OpenFileDialog { Title = "选择电脑上的一份崩溃报告", Filter = "UTF-8 崩溃报告|*.log;*.txt" };
            modal = true;
            try { if (dialog.ShowDialog(View) == true) ImportCrash(dialog.FileName); }
            finally { modal = false; }
        }

        async void ImportCrash(string path)
        {
            if (Busy) return;
            CrashEvidence imported = null;
            if (!await Work(Operation.CrashLog, "只读解析报告中的错误码和程序 ID…", false,
                (log, ct) => { ct.ThrowIfCancellationRequested(); imported = CrashEvidence.OpenLocal(path); ct.ThrowIfCancellationRequested(); })) return;
            UseCrash(imported);
        }

        void UseCrash(CrashEvidence imported)
        {
            manualCrash = imported;
            gameCode = "";
            if (imported.Id != null && String.IsNullOrWhiteSpace(gameTitle)) gameTitle = imported.Id;
            check = null;
            if (section == Section.Errors && imported.Code != null)
            {
                ShowCode(imported.Code);
                Status("已解析报告中的错误码", "可点「带入游戏排障」，检查该报告的程序 ID 是否与目标游戏一致。");
                return;
            }
            Navigate(Section.Games);
            RunGameCheck();
        }

        void RunGameCheck()
        {
            if (Busy || section != Section.Games) return;
            try
            {
                check = new GameCheck(gameLabel, gameTitle, gameCode, gameSymptom, gameContext, gameScan, manualCrash, TargetBlocked);
                nextGameMotion = GameMotion.Report;
                RenderSection();
                if (check.Blocked) Status("目标未就绪 · 请先核对环境", "不会扫描告警卡或提供主机复测操作。");
                else Status("排障单已生成 · 未写入设备", "这是文件线索和验证步骤，不是确定根因。修改条件或重新分析会重置本次复测记录。");
            }
            catch (System.IO.InvalidDataException e) { Status("请核对输入", e.Message); }
        }

        DockPanel GamePage()
        {
            // Live includes the system and user motion policies. Never defer a cue until focus returns.
            var motion = TargetBlocked || !Live || Economy ? GameMotion.None : nextGameMotion;
            nextGameMotion = GameMotion.None;
            var main = new DockPanel();
            var header = new DockPanel();
            // Adjust spacing, not type or hit areas. Page-local resources also reach a replacement
            // report without rebuilding the input rail or attaching a resize handler to each clue.
            bool? compact = null;
            Action<double> fit = height =>
            {
                bool tight = height < 460;
                if (compact == tight) return;
                compact = tight;
                header.Margin = new Thickness(0, 0, 0, tight ? 6 : 12);
                main.Resources["GameHeaderHeight"] = tight ? 46d : 54d;
                main.Resources["GameActionHeight"] = tight ? 66d : 74d;
                main.Resources["GameBodyMargin"] = tight ? new Thickness(17, 7, 17, 8) : new Thickness(17, 14, 17, 14);
                main.Resources["GameDisplayHeight"] = tight ? 54d : 68d;
                main.Resources["GameDisplayMargin"] = tight ? new Thickness(0, 5, 0, 6) : new Thickness(0, 10, 0, 12);
                main.Resources["GameEntryPadding"] = tight ? new Thickness(0, 7, 0, 9) : new Thickness(0, 12, 0, 13);
            };
            fit(Get<ScrollViewer>("ToolViewport").ActualHeight);
            main.SizeChanged += (s, e) => { if (e.HeightChanged) fit(e.NewSize.Height); };

            var commands = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var scan = ToolButton("扫描环境", ScanGames);
            scan.IsEnabled = card != null && !TargetBlocked;
            scan.ToolTip = "只读检查所选设备或副本的 contents 和 crash_reports";
            if (!scan.IsEnabled)
            {
                string reason = TargetBlocked ? "有告警、中断或目标未就绪 · 请先核对环境体检" : "请先选择 SD 卡或电脑副本。";
                scan.ToolTip = scan.ToolTip + "\n" + reason;
                ToolTipService.SetShowOnDisabled(scan, true);
            }
            var import = ToolButton("导入报告", PickCrash);
            import.Background = import.BorderBrush = ColorOf("Ink");
            import.Foreground = ColorOf("Card");
            import.FontWeight = FontWeights.Bold;
            commands.Children.Add(ToolButton("选择电脑副本", Compare));
            commands.Children.Add(scan);
            commands.Children.Add(import);
            DockPanel.SetDock(commands, Dock.Right);
            header.Children.Add(commands);
            var title = new StackPanel();
            title.Children.Add(new TextBlock { Text = "// GAME DIAGNOSTICS", FontFamily = DisplayFace, FontSize = 12,
                FontWeight = FontWeights.Bold, Foreground = ColorOf("Sub") });
            var line = new DockPanel();
            line.Children.Add(ToolText("游戏排障", "Ink", 28, true));
            line.Children.Add(new Border { BorderBrush = ColorOf("Line"), BorderThickness = new Thickness(1, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 3, 0, 0), Padding = new Thickness(16, 0, 0, 0),
                Child = ToolText("只读查线索，复测在主机上完成。") });
            title.Children.Add(line);
            header.Children.Add(title);
            Top(main, header);

            // Only the two bodies scroll; keep both actions visible even at 940 x 540.
            var area = new Grid();
            area.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(31, GridUnitType.Star), MinWidth = 302, MaxWidth = 390 });
            area.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            area.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(69, GridUnitType.Star) });
            var results = new Border { Background = ColorOf("Card"), BorderBrush = ColorOf("Line"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3) };
            Grid.SetColumn(results, 2);
            var submit = new Border { BorderBrush = TintOf("RailInk", .2), BorderThickness = new Thickness(0, 1, 0, 0),
                Background = TintOf("RailInk", .04), Padding = new Thickness(17, 2, 17, 2) };
            submit.SetResourceReference(FrameworkElement.MinHeightProperty, "GameActionHeight");

            Action<GameMotion> present = cue =>
            {
                var session = check != null && TargetBlocked && !check.Blocked ? null : check;
                results.Child = GameReport(session, cue);
                var analyze = session == null ? ToolButton("生成排障单", RunGameCheck, true) : GameRailButton("重新生成排障单", RunGameCheck);
                analyze.Tag = "tile";
                analyze.Margin = new Thickness(0);
                analyze.Height = 42;
                analyze.FontSize = 15;
                analyze.FontWeight = FontWeights.Bold;
                const string resetHint = "修改条件或重新分析会重置本次复测记录。";
                analyze.ToolTip = resetHint;
                var actions = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                if (session != null && session.Trials.Count > 0)
                    actions.Children.Add(ToolText(resetHint, "Signal", 12));
                actions.Children.Add(analyze);
                submit.Child = actions;
            };
            // Keep the active editor, its caret and its scroll position when a report expires.
            var rail = GameParameters(submit, () =>
            {
                if (check == null) return;
                check = null;
                present(GameMotion.None);
                Guide();
            });
            area.Children.Add(rail);
            area.Children.Add(results);
            present(motion);
            main.Children.Add(area);
            if (motion == GameMotion.Enter) Reveal(rail, -14, 0, 0, 300);
            return main;
        }

        Border GamePanelHeader(bool input, FrameworkElement command, TextBlock status = null)
        {
            var row = new DockPanel();
            if (command != null)
            {
                DockPanel.SetDock(command, Dock.Right);
                row.Children.Add(command);
            }
            var index = new TextBlock { Text = input ? "01" : "02", FontFamily = WideFace, FontSize = 14, FontWeight = FontWeights.Bold,
                Foreground = ColorOf(input ? "SignalInk" : "Card"), TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new Border { Child = index, Width = 32, Height = 23, CornerRadius = new CornerRadius(2),
                Background = ColorOf(input ? "Signal" : "Ink"), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(ToolText(input ? "排障条件" : "排障单", input ? "RailInk" : "Ink", 18, true));
            if (status != null)
            {
                status.Margin = new Thickness(16, 0, 10, 0);
                row.Children.Add(status);
            }
            var header = new Border { Child = row, Padding = new Thickness(17, 6, 17, 6),
                BorderBrush = input ? TintOf("RailInk", .20) : ColorOf("Line"), BorderThickness = new Thickness(0, 0, 0, 1) };
            header.SetResourceReference(FrameworkElement.MinHeightProperty, "GameHeaderHeight");
            return header;
        }

        Button GameRailButton(string text, Action action)
        {
            var button = ToolButton(text, action);
            button.MinWidth = 0;
            button.Height = 30;
            button.FontSize = 13;
            button.Padding = new Thickness(10, 0, 10, 0);
            button.Background = TintOf("RailInk", .08);
            button.BorderBrush = TintOf("RailInk", .24);
            button.Foreground = ColorOf("RailInk");
            return button;
        }

        TextBox GameInput(string label, string value, int limit, Action<string> update)
        {
            var box = ToolInput(label, value, limit, update);
            box.SetResourceReference(Control.BackgroundProperty, "Soft");
            box.SetResourceReference(Control.ForegroundProperty, "RailInk");
            box.SetResourceReference(TextBox.CaretBrushProperty, "RailInk");
            box.SetResourceReference(Control.BorderBrushProperty, "Line");
            box.GotKeyboardFocus += (s, e) => box.SetResourceReference(Control.BorderBrushProperty, "Signal");
            box.LostKeyboardFocus += (s, e) => box.SetResourceReference(Control.BorderBrushProperty, "Line");
            return box;
        }

        void GameParameter(StackPanel panel, string label, FrameworkElement input, string hint = null)
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
            line.Children.Add(ToolText(label, "RailInk", 14, true));
            if (hint != null)
            {
                var note = ToolText(hint, "RailSub", 12);
                note.TextAlignment = TextAlignment.Right;
                line.Children.Add(note);
            }
            var picker = input as ComboBox;
            if (picker != null) picker.IsKeyboardFocusWithinChanged += (s, e) =>
                picker.SetResourceReference(Control.BorderBrushProperty, picker.IsKeyboardFocusWithin ? "Signal" : "Line");
            input.Margin = new Thickness(0, 0, 0, 9);
            panel.Children.Add(line);
            panel.Children.Add(input);
        }

        Border GameParameters(Border submit, Action changed)
        {
            var rail = new Grid();
            rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rail.RowDefinitions.Add(new RowDefinition());
            rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            // Scope the shared picker template (including its popup) to the dark panel only.
            rail.Resources["Card"] = ColorOf("Rail");
            rail.Resources["Soft"] = TintOf("RailInk", .10);
            rail.Resources["Line"] = TintOf("RailInk", .25);
            rail.Resources["Ink"] = ColorOf("RailInk");
            rail.Resources["Sub"] = ColorOf("RailSub");
            rail.Resources["Blue"] = ColorOf("Signal");
            rail.Resources["BlueBg"] = TintOf("RailInk", .17);
            rail.Children.Add(GamePanelHeader(true, GameRailButton("新建排障", ResetGame)));
            var inputs = new StackPanel { Margin = new Thickness(17, 12, 17, 4) };
            var symptom = ToolPicker("故障现象", GameCheck.Symptoms, gameSymptom);
            symptom.FontSize = 14;
            symptom.SelectionChanged += (s, e) => { gameSymptom = symptom.SelectedIndex; changed(); };
            GameParameter(inputs, "故障现象", symptom);
            var context = ToolPicker("发生范围", GameCheck.Contexts, gameContext);
            context.FontSize = 14;
            context.SelectionChanged += (s, e) => { gameContext = context.SelectedIndex; changed(); };
            GameParameter(inputs, "范围或最近变化", context);
            inputs.Children.Add(new Border { Background = TintOf("RailInk", .19), Height = 1, Margin = new Thickness(0, 5, 0, 13) });
            var name = GameInput("游戏名 · 仅作本次标记", gameLabel, 42, value => { gameLabel = value; changed(); });
            GameParameter(inputs, "游戏名称", name, "仅作本次标记，可选");
            var id = GameInput("16 位十六进制 Title ID", gameTitle, 20, value => { gameTitle = value.Trim(); changed(); });
            id.FontFamily = new FontFamily("Consolas, Cascadia Mono");
            id.FontSize = 15;
            var idPanel = new DockPanel();
            if (gameScan != null && gameScan.Ids.Length > 0)
            {
                var pick = GameRailButton("选 ID", SelectTitle);
                pick.Height = id.Height;
                DockPanel.SetDock(pick, Dock.Right);
                idPanel.Children.Add(pick);
            }
            idPanel.Children.Add(id);
            GameParameter(inputs, "Title ID", idPanel, "16 位，匹配文件时需要");
            var code = GameInput("屏幕错误码，或十六进制 Result", gameCode, 24, value => { gameCode = value.Trim(); changed(); });
            code.FontFamily = id.FontFamily;
            code.FontSize = 17;
            code.FontWeight = FontWeights.Bold;
            GameParameter(inputs, "错误码", code, "留空时参考匹配报告");
            inputs.KeyDown += (s, e) => { if (e.Key == Key.Enter && e.OriginalSource is TextBox) { RunGameCheck(); e.Handled = true; } };
            var fields = GameScroll(inputs);
            Grid.SetRow(fields, 1);
            rail.Children.Add(fields);
            if (manualCrash != null)
            {
                var attachment = new DockPanel { Margin = new Thickness(17, 4, 17, 6) };
                var exclude = GameRailButton("移除导入报告", () => { manualCrash = null; check = null; RenderSection(); });
                DockPanel.SetDock(exclude, Dock.Right);
                attachment.Children.Add(exclude);
                attachment.Children.Add(ToolText("已导入 1 份报告", "RailSub"));
                Grid.SetRow(attachment, 2);
                rail.Children.Add(attachment);
            }
            Grid.SetRow(submit, 3);
            rail.Children.Add(submit);
            return new Border { Child = rail, Background = ColorOf("Rail"), BorderBrush = TintOf("RailInk", .16),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3) };
        }

        DockPanel GameReport(GameCheck session, GameMotion motion)
        {
            string target = TargetBlocked ? "有告警、中断或目标未就绪 · 请先核对环境体检" : card == null ? "未接卡  ·  可先按现象排查，或拖入 .log / .txt" :
                (card.IsCopy ? "电脑副本" : "SD 卡 " + card.Root.Substring(0, 2)) + (gameScan == null ? "  ·  点击扫描环境匹配报告" :
                "  ·  " + gameScan.Ids.Length + " 个候选 ID，" + gameScan.Logs.Count + " 份报告" +
                (gameScan.Skipped == 0 ? "" : "，跳过 " + gameScan.Skipped) + (gameScan.Limited ? " · 达上限" : ""));
            bool detached = session != null && session.Scanned && gameScan == null;
            if (detached) target = "历史快照  ·  " + target;
            var report = new DockPanel();
            var status = ToolText(target, TargetBlocked || detached ? "Gold" : "Sub", 13, TargetBlocked || detached);
            var export = session == null ? null : GameLink("\uE896", "脱敏导出", "Ink", () => SavePreview(session.Report()));
            Top(report, GamePanelHeader(false, export, status));
            report.Children.Add(session == null ? GameWelcome(motion) : GameFindings(session, motion));
            if (motion == GameMotion.Scan) Reveal(status, -8, 0, 0, 260);
            return report;
        }

        FrameworkElement GameLink(string glyph, string text, string ink, Action action)
        {
            // Keep the command's string Content intact for keyboard access and test locators.
            var link = new Grid { VerticalAlignment = VerticalAlignment.Center };
            var button = ToolButton(text, action);
            button.MinWidth = 0;
            button.Margin = new Thickness(0);
            button.Padding = new Thickness(32, 0, 9, 0);
            button.Height = 33;
            button.Background = ink == "RailInk" ? ColorOf("Rail") : Brushes.Transparent;
            button.BorderBrush = TintOf(ink, .28);
            button.Foreground = ColorOf(ink);
            button.FontWeight = FontWeights.Bold;
            link.Children.Add(button);
            link.Children.Add(new TextBlock { Text = glyph, Foreground = ColorOf(ink), IsHitTestVisible = false,
                FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 15, Margin = new Thickness(10, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left });
            return link;
        }

        ScrollViewer GameScroll(StackPanel content)
        {
            var scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            // Forward the wheel at the limits if a compact desktop also needs an outer viewport.
            scroll.PreviewMouseWheel += (s, e) =>
            {
                if (e.Delta > 0 ? scroll.VerticalOffset > 0 : scroll.VerticalOffset < scroll.ScrollableHeight) return;
                var viewport = Get<ScrollViewer>("ToolViewport");
                if (viewport.ScrollableHeight == 0) return;
                e.Handled = true;
                viewport.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = Mouse.MouseWheelEvent });
            };
            return scroll;
        }

        DockPanel GamePaper(StackPanel body, string caption, string hint, Button action, GameMotion motion, GameCheck session = null)
        {
            var paper = new DockPanel();
            var footer = new DockPanel();
            action.Margin = new Thickness(0);
            action.Height = 42;
            action.MinWidth = 152;
            action.FontWeight = FontWeights.Bold;
            var frame = new Border { Child = action, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
            if (action.Tag as string == "pill" && action.IsEnabled)
            {
                action.BorderThickness = new Thickness(0);
                frame.BorderBrush = ColorOf("Ink");
                frame.BorderThickness = new Thickness(1);
                frame.Padding = new Thickness(3);
                frame.CornerRadius = new CornerRadius(25);
            }
            DockPanel.SetDock(frame, Dock.Right);
            footer.Children.Add(frame);
            var next = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var heading = new DockPanel();
            heading.Children.Add(ToolText(caption, action.IsEnabled ? "Ink" : "Gold", 15, true));
            if (!action.IsEnabled)
            {
                action.ToolTip = hint;
                ToolTipService.SetShowOnDisabled(action, true);
            }
            else if (session != null && session.Trials.Count > 0)
            {
                // The comparison can be below the fold. Count the current manual entries, not saves.
                int normal = session.Trials.Values.Count(value => value);
                var feedback = ToolText("手动记录  ·  正常 " + normal + "  /  仍异常 " + (session.Trials.Count - normal), "Sub", 13, true);
                feedback.Margin = new Thickness(14, 0, 0, 0);
                heading.Children.Add(feedback);
                if (motion == GameMotion.Trial) Reveal(feedback, -5, 0, 0, 185);
            }
            next.Children.Add(heading);
            next.Children.Add(ToolText(hint, action.IsEnabled ? "Sub" : "Ink"));
            footer.Children.Add(next);
            var bottom = new Border { Child = footer, Background = ColorOf("Inner"), Padding = new Thickness(17, 6, 17, 6),
                BorderBrush = ColorOf("Line"), BorderThickness = new Thickness(0, 1, 0, 0) };
            bottom.SetResourceReference(FrameworkElement.MinHeightProperty, "GameActionHeight");
            DockPanel.SetDock(bottom, Dock.Bottom);
            paper.Children.Add(bottom);
            body.SetResourceReference(FrameworkElement.MarginProperty, "GameBodyMargin");
            paper.Children.Add(GameScroll(body));
            if (motion == GameMotion.Report && action.IsEnabled) Reveal(next, 0, 4, 55, 205);
            return paper;
        }

        // The readout uses the same opaque surface in both themes, independent of any wallpaper.
        Border GameDisplay(FrameworkElement reading, FrameworkElement accessory, double inset)
        {
            var screen = new DockPanel();
            screen.SetResourceReference(FrameworkElement.MinHeightProperty, "GameDisplayHeight");
            screen.Resources["Ink"] = ColorOf("RailInk");
            screen.Resources["Blue"] = ColorOf("Signal");
            var end = new Grid();
            end.Children.Add(new Border { Background = ColorOf("Etch"), Opacity = .56, IsHitTestVisible = false });
            end.Children.Add(new Border { Child = accessory, Padding = new Thickness(14, inset, 14, inset) });
            DockPanel.SetDock(end, Dock.Right);
            screen.Children.Add(end);
            screen.Children.Add(new Border { Child = reading, Padding = new Thickness(16, inset, 12, inset),
                VerticalAlignment = VerticalAlignment.Center });
            return new Border { Child = screen, Background = ColorOf("Rail"), BorderBrush = TintOf("RailInk", .24),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2) };
        }

        Grid GameInstrument()
        {
            var figure = new Grid { Width = 158, Height = 84, IsHitTestVisible = false };
            figure.Children.Add(new System.Windows.Shapes.Path { Stroke = ColorOf("RailSub"), StrokeThickness = 1.5,
                Data = Geometry.Parse("M27,12 H131 Q145,12 145,26 V58 Q145,72 131,72 H27 Q13,72 13,58 V26 Q13,12 27,12 Z " +
                    "M37,12 V72 M121,12 V72 M43,18 H115 V66 H43 Z M20,31 H30 M25,26 V36 M21,54 H29 " +
                    "M131,26 H135 M126,31 H130 M136,31 H140 M131,36 H135 M129,54 H137") });
            figure.Children.Add(new System.Windows.Shapes.Path { Stroke = ColorOf("Signal"), StrokeThickness = 2,
                Data = Geometry.Parse("M2,12 V2 H12 M146,2 H156 V12 M2,72 V82 H12 M146,82 H156 V72 " +
                    "M49,43 H61 L67,35 74,53 81,27 89,49 95,43 H109") });
            return figure;
        }

        StackPanel GameStep(string number, string title, string detail)
        {
            var step = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            var ruler = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            ruler.Children.Add(new TextBlock { Text = number, FontFamily = DisplayFace, FontSize = 27,
                FontWeight = FontWeights.Bold, Foreground = ColorOf("Ink"), Margin = new Thickness(0, 0, 12, 0) });
            ruler.Children.Add(new Border { Height = 1, Background = ColorOf("Line") });
            step.Children.Add(ruler);
            step.Children.Add(ToolText(title, "Ink", 16, true));
            var note = ToolText(detail, "Sub", 14);
            note.Margin = new Thickness(0, 6, 0, 0);
            step.Children.Add(note);
            return step;
        }

        UIElement GameWelcome(GameMotion motion)
        {
            var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (TargetBlocked)
            {
                content.Margin = new Thickness(22, 14, 22, 14);
                content.Children.Add(ToolText("先核对设备与回退记录", "Gold", 23, true));
                content.Children.Add(ToolText("当前目标未就绪、有告警或有未完成的记录。请保留现场，不要启动主机或移除回退文件。", "Ink", 15));
                var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
                var health = ToolButton("环境体检", () => Navigate(Section.Health));
                health.Margin = new Thickness(0);
                actions.Children.Add(health);
                actions.Children.Add(ToolButton("换包工作台", () => Navigate(Section.Home)));
                content.Children.Add(actions);
                return GameScroll(content);
            }
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(ToolText("先从故障现象开始", "RailInk", 26, true));
            var intro = ToolText("没有错误码也能排查。电脑只读分析线索，不启动游戏，也不读取存档。", "RailSub", 14);
            intro.Margin = new Thickness(0, 6, 0, 0);
            text.Children.Add(intro);
            var screen = GameDisplay(text, GameInstrument(), 17);
            content.Children.Add(screen);
            var steps = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Columns = 3, Margin = new Thickness(0, 24, 0, 0) };
            steps.Children.Add(GameStep("01", "选择现象和最近变化", "在左侧填写排障条件，点击「生成排障单」。游戏名仅作标记，不会自动匹配 ID。"));
            steps.Children.Add(GameStep("02", "按 ID 关联文件", "导入一份崩溃报告，或选择电脑副本 → 扫描环境 → 选 ID。核对同一 ID 的报告、MOD 和金手指线索。"));
            steps.Children.Add(GameStep("03", "在主机上复测", "先备份并安全弹出设备。每次只改变一个条件，在同一场景复测后记录结果。"));
            content.Children.Add(steps);
            if (motion == GameMotion.Enter)
            {
                Reveal(screen, 12, 0, 45, 305);
                for (int i = 0; i < steps.Children.Count; ++i)
                    Reveal((FrameworkElement)steps.Children[i], 0, 10, 95 + i * 50, 275);
            }
            var link = ToolButton("查看错误码与处理建议  ›", () => ShowCode(gameCode));
            return GamePaper(content, "已有错误码？", "输入屏幕编号或 0x 开头的 Result。", link, motion);
        }

        Border GameBadge(string text, string tone)
        {
            return new Border { Background = ColorOf(tone + "Bg"), CornerRadius = new CornerRadius(13),
                Padding = new Thickness(11, 3, 11, 3), VerticalAlignment = VerticalAlignment.Center,
                Child = ToolText(text, tone, 13, true) };
        }

        void GameSummary(StackPanel list, GameCheck session, GameCheck.Clue source, GameCheck.Clue error, GameMotion motion)
        {
            var heading = new DockPanel();
            if (source != null)
            {
                var badge = GameBadge((session.Linked ? "✓  " : "") + source.Title, session.Linked ? "Green" : "Gold");
                badge.Margin = new Thickness(12, 0, 0, 0);
                DockPanel.SetDock(badge, Dock.Right);
                heading.Children.Add(badge);
            }
            heading.Children.Add(ToolText((session.Label.Length == 0 ? "本次排查" : session.Label) + "   /   " + GameCheck.Symptoms[session.Symptom], "Ink", 18, true));
            list.Children.Add(heading);
            var meta = ToolText((session.Id ?? "未指定 ID") + "   ·   " + (session.LocalTime == null ? "没有关联报告" : "报告修改于 " + session.LocalTime));
            meta.Margin = new Thickness(0, 2, 0, 0);
            list.Children.Add(meta);
            // The report's original code and manual override notice must precede the interpreted code.
            if (source != null && (!session.Linked || gameCode.Length > 0))
                list.Children.Add(new Border { Child = ToolText(source.Detail, "Gold", 14), Background = ColorOf("GoldBg"),
                    BorderBrush = ColorOf("Gold"), BorderThickness = new Thickness(3, 0, 0, 0),
                    Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 8, 0, 0) });

            FrameworkElement reading;
            var lookup = GameLink("\uE721", "查询报错", "RailInk", () => ShowCode(session.Code));
            if (error != null)
            {
                // Scale the intact number down, never wrap or truncate a digit. Animate its frame, not the Viewbox.
                var code = new TextBlock { Text = session.Code, FontFamily = WideFace, FontSize = 51, FontWeight = FontWeights.Bold,
                    Foreground = ColorOf("Signal"), TextWrapping = TextWrapping.NoWrap };
                var identity = new Grid();
                identity.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star), MaxWidth = 294 });
                identity.ColumnDefinitions.Add(new ColumnDefinition());
                identity.Children.Add(new Viewbox { Child = code, StretchDirection = StretchDirection.DownOnly,
                    HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 15, 0) });
                var parts = error.Title.Substring(session.Code.Length).TrimStart(' ', '·').Split(new[] { '·' }, 2);
                var title = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                title.Children.Add(ToolText(parts[0].Trim(), "RailInk", 18, true));
                if (parts.Length > 1) title.Children.Add(ToolText(parts[1].Trim(), "RailSub", 14));
                var divider = new Border { Child = title, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(15, 0, 0, 0),
                    BorderThickness = new Thickness(1, 0, 0, 0), BorderBrush = TintOf("RailInk", .33) };
                Grid.SetColumn(divider, 1);
                identity.Children.Add(divider);
                reading = identity;
            }
            else reading = ToolText(session.Blocked ? "目标未就绪" : "按现象排查   /   " + GameCheck.Contexts[session.Context],
                session.Blocked ? "Signal" : "RailInk", 20, true);
            var screen = GameDisplay(reading, lookup, 9);
            screen.SetResourceReference(FrameworkElement.MarginProperty, "GameDisplayMargin");
            list.Children.Add(screen);
            // Keep the lookup target, source notices and diagnostic advice stationary and readable.
            if (motion == GameMotion.Report) Reveal(reading, 7, 0, 0, 225);
            if (error != null)
            {
                var advice = ToolText(error.Detail, "Ink", 14);
                advice.Margin = new Thickness(0, 0, 0, 14);
                list.Children.Add(advice);
            }
        }

        WrapPanel GameOutcomes(GameCheck session)
        {
            var results = new WrapPanel { Margin = new Thickness(0, 5, 0, 1) };
            foreach (var row in session.Trials.OrderBy(t => t.Key))
            {
                var badge = GameBadge(GameCheck.Tests[row.Key] + "  ·  " + (row.Value ? "正常" : "仍异常"), row.Value ? "Green" : "Gold");
                badge.Margin = new Thickness(0, 0, 6, 5);
                results.Children.Add(badge);
            }
            return results;
        }

        Border GameEntry(int number, string title, string detail, string tone = null, UIElement extra = null)
        {
            var row = new DockPanel();
            var index = new TextBlock { Text = number.ToString("00"), Foreground = ColorOf(tone ?? "Sub"),
                FontFamily = WideFace, FontSize = 15, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Top };
            row.Children.Add(new Border { Child = index, Width = 30, Margin = new Thickness(0, 1, 12, 0),
                BorderBrush = ColorOf(tone ?? "Line"), BorderThickness = new Thickness(0, 0, 0, 2), VerticalAlignment = VerticalAlignment.Top });
            var lines = new StackPanel();
            lines.Children.Add(ToolText(title, tone ?? "Ink", 16, true));
            if (extra != null) lines.Children.Add(extra);
            var note = ToolText(detail, tone == null ? "Sub" : "Ink", 14);
            note.Margin = new Thickness(0, 4, 0, 0);
            lines.Children.Add(note);
            row.Children.Add(lines);
            var entry = new Border { Child = row, BorderBrush = ColorOf("Line"), BorderThickness = new Thickness(0, 1, 0, 0) };
            entry.SetResourceReference(Border.PaddingProperty, "GameEntryPadding");
            return entry;
        }

        FrameworkElement GameFindings(GameCheck session, GameMotion motion)
        {
            var list = new StackPanel();
            // GameCheck emits source metadata first when it selected a report. Move it and the code, never re-parse the log.
            var source = session.LocalTime == null ? null : session.Findings.FirstOrDefault();
            var error = session.Code == null ? null : session.Findings.FirstOrDefault(c => c.Title.StartsWith(session.Code, StringComparison.Ordinal));
            GameSummary(list, session, source, error, motion);
            var rows = new StackPanel();
            int index = 0;
            if (session.Scanned && gameScan == null)
                rows.Children.Add(GameEntry(++index, "上次排障单 · 历史快照", "设备有变化或已刷新。以下线索来自上次扫描，仍可记录主机复测；检查新目标请重新扫描。", "Gold"));
            if (session.Trials.Count > 0)
            {
                // Only individual outcomes carry a success colour, never the comparison as a whole.
                var comparison = GameEntry(++index, "实机对照  ·  手动记录", session.Comparison(), "Ink", GameOutcomes(session));
                rows.Children.Add(comparison);
                if (motion == GameMotion.Trial) Reveal(comparison, 0, 5, 35, 210);
            }
            foreach (var clue in session.Findings)
                if (clue != error && clue != source) rows.Children.Add(GameEntry(++index, clue.Title, clue.Detail, clue.Attention ? "Gold" : null));
            if (source != null && session.Linked && gameCode.Length == 0) rows.Children.Add(GameEntry(++index, "报告来源", source.Detail));
            list.Children.Add(rows);
            var trial = ToolButton("记录复测  ·  " + session.Trials.Count, () => RecordTrial(session), true);
            trial.IsEnabled = !session.Blocked && !TargetBlocked;
            trial.FontSize = 16;
            trial.Tag = "pill";
            return trial.IsEnabled ? GamePaper(list, "下一步", "保持其他条件不变，在主机上按原场景复测。", trial, motion, session) :
                GamePaper(list, "暂停复测", "保留现场，先在环境体检核对告警或中断记录。", trial, motion);
        }

        Border GameAdvisory(string text)
        {
            return new Border { Child = ToolText(text, "Ink", 14), Background = ColorOf("Inner"), BorderBrush = ColorOf("Ink"),
                BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 10) };
        }

        void SelectTitle()
        {
            var scan = gameScan;
            if (scan == null || TargetBlocked) return;
            DataGrid grid;
            if (!PresentDialog(TitleDialog(scan, out grid)) || scan != gameScan || TargetBlocked || grid.SelectedValue == null) return;
            gameTitle = (string)grid.SelectedValue;
            check = null;
            RunGameCheck();
        }

        Window TitleDialog(GameSnapshot scan, out DataGrid selection)
        {
            var panel = new DockPanel();
            Top(panel, GameAdvisory("ID 来自报告和附加目录，可能包含模块或系统进程。请核对是否属于该作。" +
                (scan.Limited ? " 本次扫描达到上限，以下仅列出已读取的结果。" : "")));
            var grid = Table("程序 / Title ID", "Id", 188, "报告数", "Count", 78, "最新修改时间", "Time", 156, "同 ID 附加项", "Flags", 0);
            grid.SelectedValuePath = "Id";
            selection = grid;
            var items = scan.Ids.Select(id =>
            {
                var logs = scan.Logs.Where(log => log.Id == id).ToList();
                return new { Id = id, Count = logs.Count, Time = logs.Count == 0 ? "—" : logs.Max(log => log.Modified).ToString("yyyy-MM-dd HH:mm"),
                    Flags = scan.Titles.ContainsKey(id) ? scan.Titles[id].Name : "—" };
            }).ToList();
            var search = Field();
            System.Windows.Automation.AutomationProperties.SetName(search, "筛选程序 ID 或附加项");
            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var count = ToolText("", "Ink", 13, true);
            count.Margin = new Thickness(12, 0, 0, 0);
            count.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(count, Dock.Right);
            bar.Children.Add(count);
            bar.Children.Add(SearchPrompt(search, "程序 ID 或附加项"));
            Top(panel, bar);
            panel.Children.Add(grid);
            var dialog = BuildDialog("选择本次排查目标", panel, "选用 ID", 754, 554, ok =>
            {
                Action filter = () =>
                {
                    string term = search.Text.Trim();
                    grid.SelectedItem = null;
                    grid.ItemsSource = term.Length == 0 ? items : items.Where(item => Contains(item.Id + " " + item.Flags, term)).ToList();
                    count.Text = "显示  " + grid.Items.Count + " / " + items.Count + " 个 ID";
                    ok.IsEnabled = false;
                };
                search.TextChanged += (s, e) => filter();
                grid.SelectionChanged += (s, e) => ok.IsEnabled = grid.SelectedItem != null && !TargetBlocked;
                filter();
            }, "TITLE ID", true);
            EnableFind(dialog, search);
            return dialog;
        }

        void RecordTrial(GameCheck session)
        {
            if (session != check || TargetBlocked || session.Blocked) return;
            ComboBox condition, outcome;
            var dialog = TrialDialog(session, out condition, out outcome);
            if (PresentDialog(dialog) && session == check && !TargetBlocked && outcome.SelectedIndex > 0)
            {
                session.Record(condition.SelectedIndex, outcome.SelectedIndex == 2);
                nextGameMotion = GameMotion.Trial;
                RenderSection();
            }
        }

        Window TrialDialog(GameCheck session, out ComboBox test, out ComboBox result)
        {
            var form = new StackPanel();
            form.Children.Add(GameAdvisory("只记录你已在主机上完成的复测，不改变文件。先备份并安全弹出设备。保持相同版本、场景，每次只改变一个条件。"));
            if (session.Trials.Count > 0) form.Children.Add(GameOutcomes(session));
            var next = Enumerable.Range(0, GameCheck.Tests.Length).FirstOrDefault(i => !session.Trials.ContainsKey(i));
            var condition = ToolPicker("复测条件", GameCheck.Tests, next);
            var outcome = ToolPicker("复测结果", new[] { "请选择实际结果", "仍然异常", "表现正常" }, 0);
            test = condition;
            result = outcome;
            var status = ToolText("", "Sub", 13, true);
            form.Children.Add(DialogSection("01", "复测条件", status));
            form.Children.Add(condition);
            form.Children.Add(DialogSection("02", "本次结果"));
            form.Children.Add(outcome);
            return BuildDialog("记录主机复测", form, "保存到排障单", 574, 625, save =>
            {
                Action select = () =>
                {
                    bool overwrite = session.Trials.ContainsKey(condition.SelectedIndex);
                    status.Text = overwrite ? "保存将覆盖该条件的旧结果" : "新增记录";
                    status.Foreground = ColorOf(overwrite ? "Gold" : "Sub");
                    outcome.SelectedIndex = 0;
                    save.IsEnabled = false;
                };
                condition.SelectionChanged += (s, e) => select();
                outcome.SelectionChanged += (s, e) => save.IsEnabled = !TargetBlocked && condition.SelectedIndex >= 0 && outcome.SelectedIndex > 0;
                select();
            }, "GAME RETEST", true);
        }
    }
}
