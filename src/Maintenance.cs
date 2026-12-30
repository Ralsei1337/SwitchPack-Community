using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace SwitchPack
{
    static class FileCheck
    {
        internal static string Digest(string file, Action<int, string> log, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested();
            using (var input = File.OpenRead(Safe.FixedPath(file)))
            using (var sha = SHA256.Create())
            {
                var buffer = new byte[256 * 1024];
                int n, previous = -1;
                while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    stop.ThrowIfCancellationRequested();
                    sha.TransformBlock(buffer, 0, n, null, 0);
                    int progress = (int)(100.0 * input.Position / Math.Max(input.Length, 1L));
                    if (previous != progress) log(previous = progress, "只读计算 SHA-256…");
                }
                stop.ThrowIfCancellationRequested();
                sha.TransformFinalBlock(buffer, 0, 0);
                return Safe.Hex(sha.Hash);
            }
        }
    }

    partial class Shell
    {
        string errorQuery = "";

        TextBlock ToolText(string value, string color = "Sub", int size = 13, bool bold = false)
        {
            return new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap, Foreground = ColorOf(color), FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, LineHeight = size + 7 };
        }

        Border ToolBox(UIElement content, double padding = 14)
        {
            return new Border { Background = ColorOf("Plate"), BorderBrush = ColorOf("Line"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2), Padding = new Thickness(padding), Child = content };
        }

        TextBox ToolInput(string name, string value, int limit, Action<string> update)
        {
            var box = Field();
            box.Height = 36;
            box.Padding = new Thickness(10, 0, 10, 0);
            box.VerticalContentAlignment = VerticalAlignment.Center;
            box.MaxLength = limit;
            box.Text = value;
            box.ToolTip = name;
            box.BorderBrush = ColorOf("Line");
            box.GotKeyboardFocus += (s, e) => box.BorderBrush = ColorOf("Blue");
            box.LostKeyboardFocus += (s, e) => box.BorderBrush = ColorOf("Line");
            System.Windows.Automation.AutomationProperties.SetName(box, name);
            box.TextChanged += (s, e) => update(box.Text);
            return box;
        }

        ComboBox ToolPicker(string label, string[] values, int initial)
        {
            var box = new ComboBox { ItemsSource = values, SelectedIndex = initial, Height = 36, FontSize = 13.5,
                Style = (Style)View.Resources["toolFilter"], VerticalContentAlignment = VerticalAlignment.Center, ToolTip = label };
            System.Windows.Automation.AutomationProperties.SetName(box, label);
            return box;
        }

        // The landing page only routes to tools. Its search box never opens a file or arms deployment.
        string stationQuery = "";
        Button StationButton(string title, string hint, Action open, UIElement content, string color)
        {
            var button = new Button { Content = content, Tag = "tile", Height = Double.NaN, Padding = new Thickness(0), ToolTip = hint,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
                Background = ColorOf(color), BorderThickness = new Thickness(0) };
            System.Windows.Automation.AutomationProperties.SetName(button, title);
            button.Click += (s, e) => { if (!Busy && !Switching) open(); };
            return button;
        }

        TextBlock StationText(string value, string color, int size, bool bold = false, bool icon = false)
        {
            var label = new TextBlock { Text = value, FontSize = size, Foreground = ColorOf(color),
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
            if (icon) label.FontFamily = new FontFamily("Segoe MDL2 Assets");
            return label;
        }

        // The hit rectangle never moves when the bar folds into a chevron.
        Button StationAction(bool game)
        {
            string title = game ? "游戏排障" : "换包工作台";
            string detail = game ? "黑屏、卡死或闪退，从现象开始定位" : "先预览变更，再单独确认写入";
            var ink = game ? "SignalInk" : "RailInk";
            var surface = new Grid { ClipToBounds = true };
            var paint = game ? ColorOf("Signal") : theme.Light ? ColorOf("Rail") : ColorOf("Soft");
            surface.Background = paint;
            var clip = new RectangleGeometry { RadiusX = 2, RadiusY = 2 };
            surface.Clip = clip;
            var etch = new Border { Background = (Brush)View.Resources["Etch"], Height = 8,
                VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Right,
                Width = 146, Opacity = game ? .6 : 1 };
            surface.Children.Add(etch);
            var band = new System.Windows.Shapes.Path { Fill = ThemeDesign.Tint(Colors.White, game ? .25 : .14),
                Data = Geometry.Parse("M60 0 H108 L48 146 H0 Z M118 0 H124 L64 146 H58 Z"),
                Stretch = Stretch.Fill, Width = 115, HorizontalAlignment = HorizontalAlignment.Left,
                IsHitTestVisible = false, Opacity = 0, Name = "SpecularPass" };
            surface.Children.Add(band);
            RotateTransform tilt = null;
            if (game)
            {
                // Fit the schematic between the fully extended caption and the arrow, even at 940 px.
                tilt = new RotateTransform(-12);
                var blueprint = new Canvas { Width = 204, Height = 122, Opacity = .22 };
                blueprint.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(
                    "M44 25 H160 Q180 25 184 46 L193 85 C197 102 178 111 166 98 L145 76 H59 L38 98 C26 111 7 102 11 85 L20 46 Q24 25 44 25 Z " +
                    "M36 19 H63 M141 19 H168 M34 46 H44 V36 H53 V46 H63 V55 H53 V65 H44 V55 H34 Z " +
                    "M76 51 H88 L95 40 103 62 111 46 116 51 H128"),
                    Stroke = ColorOf(ink), StrokeThickness = 3.2, StrokeLineJoin = PenLineJoin.Round });
                foreach (var pt in new[] { new Point(143,51), new Point(155,39), new Point(155,63), new Point(167,51) })
                    blueprint.Children.Add(new System.Windows.Shapes.Path { Data = new EllipseGeometry(pt, 4, 4), Fill = ColorOf(ink) });
                blueprint.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(
                    "M2 51 H28 M176 51 H202 M102 5 V33 M102 69 V113 M6 25 H24 M15 16 V34 M180 99 H198 M189 90 V108"),
                    Stroke = ColorOf(ink), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 5, 3 } });
                surface.Children.Add(new Viewbox { MaxWidth = 216, Child = blueprint, IsHitTestVisible = false,
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(278, 0, 80, 0), RenderTransformOrigin = new Point(.5,.5), RenderTransform = tilt });
            }
            var line = new DockPanel();
            var arrow = StationText("\uE72A", game ? "Signal" : ink, game ? 25 : 20, false, true);
            arrow.HorizontalAlignment = HorizontalAlignment.Center;
            var direction = new TranslateTransform();
            arrow.RenderTransform = direction;
            var ring = new Border { Width = game ? 47 : 38, Height = game ? 47 : 38, CornerRadius = new CornerRadius(28),
                Background = game ? ColorOf(ink) : null, BorderBrush = TintOf(ink, .58), BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 22, 0) };
            var dial = new System.Windows.Shapes.Path { Data = Geometry.Parse("M1 24 A23 23 0 0 1 24 1 M47 24 A23 23 0 0 1 24 47 M20 5 H26 M22 43 H28"),
                Stroke = ColorOf(ink), StrokeThickness = 2, Opacity = 0, Stretch = Stretch.Fill, Margin = new Thickness(-4),
                IsHitTestVisible = false, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform() };
            ring.Child = new Grid { Children = { dial, arrow } };
            DockPanel.SetDock(ring, Dock.Right);
            line.Children.Add(ring);
            var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(39, 0, 0, 0) };
            var textSlide = new TranslateTransform();
            body.RenderTransform = textSlide;
            var caption = StationText("//   GAME DIAGNOSTICS", ink, 11, true);
            caption.FontFamily = DisplayFace;
            if (game) body.Children.Add(caption);
            var label = StationText(title, ink, game ? 30 : 19, true);
            label.Margin = new Thickness(0, 1, 0, 3);
            body.Children.Add(label);
            var sub = StationText(detail, game ? ink : "RailSub", game ? 14 : 13);
            sub.TextTrimming = TextTrimming.CharacterEllipsis;
            body.Children.Add(sub);
            line.Children.Add(body);
            surface.Children.Add(line);
            var point = new LineSegment(new Point(3, 10), true);
            var top = new LineSegment(new Point(3, 0), true);
            var bottom = new LineSegment(new Point(3, 20), true);
            var path = new PathFigure(new Point(0,0), new PathSegment[] { top, point, bottom, new LineSegment(new Point(0,20),true) }, true);
            var fold = new TranslateTransform();
            var lead = new System.Windows.Shapes.Path { Data = new PathGeometry(new[] { path }), Fill = ColorOf(ink),
                Margin = new Thickness(21, 0, 0, 0), Width = 13, Height = 20, HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center, RenderTransform = fold };
            surface.Children.Add(lead);
            var cta = StationButton(title, detail, () => Navigate(game ? Section.Games : Section.Home), surface, "Card");
            cta.Tag = "cta";
            cta.SizeChanged += (sender,e) => {
                var z = e.NewSize;
                clip.Rect = new Rect(z);
                if (game) label.FontSize = z.Height < 102 ? 23 : 30;
            };
            WireStationHover(cta, over => {
                MoveTo(dial, UIElement.OpacityProperty, over ? .98 : 0, 165, Snap);
                MoveTo(dial.RenderTransform, RotateTransform.AngleProperty, over ? 96 : 0, 315, Decel);
                if (tilt != null) MoveTo(tilt, RotateTransform.AngleProperty, over ? -8 : -12, 245, Decel);
                if (over) PassSignal(band, -122, Math.Max(1, surface.ActualWidth), 490);
                MoveTo(clip, RectangleGeometry.RadiusXProperty, over ? 6 : 2, 200, Decel);
                MoveTo(clip, RectangleGeometry.RadiusYProperty, over ? 6 : 2, 200, Decel);
                MoveTo(textSlide, TranslateTransform.XProperty, over ? 8 : 0, 200, Decel);
                MoveTo(direction, TranslateTransform.XProperty, over ? 3 : 0, 200, Decel);
                MoveTo(fold, TranslateTransform.XProperty, over ? 3 : 0, 200, Decel);
                FoldPoint(top, over ? 0 : 3);
                FoldPoint(point, over ? 12 : 3);
                FoldPoint(bottom, over ? 0 : 3);
            });
            return cta;
        }

        DockPanel StationSearch()
        {
            var line = new DockPanel();
            var search = StationButton("报错查询", "检索本机报错索引（Enter）", () => ShowCode(stationQuery.Trim()),
                StationText("报错查询    →", "RailInk", 15, true), "Rail");
            ((TextBlock)search.Content).HorizontalAlignment = HorizontalAlignment.Center;
            search.Width = 122;
            if (!theme.Light) search.Background = TintOf("RailInk", .17);
            DockPanel.SetDock(search, Dock.Right);
            line.Children.Add(search);
            var field = stationField = ToolInput("首页报错查询", stationQuery, 48, text => stationQuery = text);
            field.Background = ColorOf("Card");
            field.FontSize = 15;
            field.Height = Double.NaN;
            field.Padding = new Thickness(46, 0, 10, 0);
            var prompt = StationText("输入错误码或关键词，例如 0x4A8、闪退", "Sub", 14);
            prompt.Margin = new Thickness(49, 0, 6, 0);
            prompt.IsHitTestVisible = false;
            prompt.TextTrimming = TextTrimming.CharacterEllipsis;
            prompt.Visibility = field.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            field.TextChanged += (s, e) => prompt.Visibility = field.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            field.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && !Busy && !Switching) { e.Handled = true; ShowCode(stationQuery.Trim()); }
            };
            var glyph = StationText("\uE721", "Sub", 18, false, true);
            glyph.Margin = new Thickness(17, 0, 0, 0);
            glyph.IsHitTestVisible = false;
            var input = new Grid();
            input.Children.Add(field);
            input.Children.Add(prompt);
            input.Children.Add(glyph);
            WireSearch(field, glyph, input);
            line.Children.Add(input);
            return line;
        }

        System.Windows.Controls.Primitives.UniformGrid StationTools()
        {
            var tools = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Rows = 2, Tag = "matrix", Margin = new Thickness(-4, -3, -4, -3) };
            int[] order = { (int)Section.Health, (int)Section.Modules, (int)Section.Backups, (int)Section.Pair, Titles.Length-1, (int)Section.Log };
            string[] details = { "检查环境与回退记录", "核对模块和自启标志", "校验与另存电脑备份", "比较两套本地整合包", "计算文件 SHA-256", "查看会话内的操作报告" };
            string[] marks = { "SYSTEM", "MODULES", "BACKUP", "COMPARE", "SHA-256", "HISTORY" };
            for (int i = 0; i < order.Length; ++i)
            {
                int id = order[i];
                var cell = new DockPanel { Margin = new Thickness(11, 0, 8, 0) };
                var icon = StationText(Symbols[id], "Ink", 20, false, true);
                icon.Background = TintOf("Ink", theme.Light ? .06 : .10);
                icon.Padding = new Thickness(7);
                icon.Margin = new Thickness(0, 0, 11, 0);
                cell.Children.Add(icon);
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var kind = StationText(marks[i], "Sub", 10);
                kind.FontFamily = WideFace;
                kind.Margin = new Thickness(0, 2, 0, 0);
                words.Children.Add(StationText(Titles[id], "Ink", 16, true));
                words.Children.Add(kind);
                cell.Children.Add(words);
                var number = new TextBlock { Name = "TileIndex", Text = (i + 1).ToString("00"), FontFamily = WideFace,
                    FontSize = 12, FontWeight = FontWeights.Bold, Foreground = ColorOf("Sub"), IsHitTestVisible = false,
                    Margin = new Thickness(0, 0, 11, 8), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
                System.Windows.Documents.Typography.SetNumeralAlignment(number, FontNumeralAlignment.Tabular);
                var face = new Grid { Children = { cell, number } };
                var tile = StationButton(Titles[id], details[i], () => { if (id == Titles.Length - 1) VerifyLocal(); else Navigate((Section)id); }, face, "Card");
                tile.Margin = new Thickness(4, 3, 4, 3);
                tile.BorderThickness = new Thickness(1);
                tile.BorderBrush = ColorOf("Line");
                // Use the same breakpoints across all six cells, even with fractional DPI rounding.
                tools.SizeChanged += (sender, e) => {
                    double width = e.NewSize.Width / tools.Columns - tile.Margin.Left - tile.Margin.Right;
                    double height = e.NewSize.Height / tools.Rows - tile.Margin.Top - tile.Margin.Bottom;
                    icon.Padding = new Thickness(height < 51 ? 4 : 7);
                    kind.Visibility = height < 51 ? Visibility.Collapsed : Visibility.Visible;
                    number.Visibility = width < 160 || height < 55 ? Visibility.Collapsed : Visibility.Visible;
                };
                WireTile(tile, face, icon, words, number);
                tools.Children.Add(tile);
            }
            return tools;
        }

        DockPanel StationContext()
        {
            bool blocked = TargetBlocked;
            bool ignored = card != null && card.IgnoringWarning;
            string tone = blocked ? "Red" : ignored ? "Gold" : card == null ? "Sub" : "Ink";
            var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center, MinHeight = 22 };
            if (blocked || ignored)
            {
                row.Background = ColorOf(tone + "Bg");
                var warning = StationText("\uE7BA", tone, 15, false, true);
                warning.Margin = new Thickness(6, 0, 7, 0);
                row.Children.Add(warning);
            }
            else
            {
                var ink = ColorOf(card == null ? "Sub" : "Blue");
                row.Children.Add(new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Stroke = ink,
                    Fill = card == null ? null : ink, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            }
            // Stale targets can have no card. Never trim the warning or show previous inventory here.
            if (blocked)
            {
                row.Children.Add(ToolText("目标未就绪或存在中断，请先核对环境体检并保留现场。", "Red", 13, true));
                return row;
            }
            string target = card == null ? "未选择设备" : card.IsCopy ? "已选电脑副本 · 只读" :
                (ignored ? "已忽略告警 · " : "已选 ") + "SD " + card.Root.Substring(0, 2) + " · " + card.Format;
            row.Children.Add(StationText(target, tone, 13, true));
            string detail = card == null ? "无需接卡，也能排障和查错" : "Atmosphère " + (inventory.Version ?? "未知") +
                "  /  自启 " + inventory.Flags + "  /  悬浮组件 " + inventory.Overlays;
            var info = StationText("   /   " + detail, "Sub", 13);
            info.TextTrimming = TextTrimming.CharacterEllipsis;
            if (card != null)
            {
                info.ToolTip = detail;
                // Preserve the warning and both counts on a compact dashboard.
                string compact = "  /  AMS " + (inventory.Version ?? "未知") + " · 自启 " + inventory.Flags + " · 悬浮 " + inventory.Overlays;
                row.SizeChanged += (s, e) => info.Text = e.NewSize.Width < 520 ? compact : "   /   " + detail;
            }
            row.Children.Add(info);
            return row;
        }

        // Only the hub's static controls are reused. Device status is a new row on
        // every visit and refresh. No scan results, plans or file tables are cached.
        DockPanel stationPage;
        TextBox stationField;
        Action<bool> stationFocus;

        DockPanel MaintenancePage()
        {
            if (stationPage != null)
            {
                var layout = (Grid)stationPage.Children[0];
                var fresh = StationContext();
                Grid.SetRow(fresh, 1);
                SettleReveal((FrameworkElement)layout.Children[1]);
                layout.Children.RemoveAt(1);
                layout.Children.Insert(1, fresh);
                if (stationField.Text != stationQuery) stationField.Text = stationQuery;
                if (TargetBlocked || (card != null && card.OffersWarning)) stationFocus(false);
                return stationPage;
            }
            var main = new DockPanel { LastChildFill = true, MaxWidth = 810, MaxHeight = 800, VerticalAlignment = VerticalAlignment.Stretch };
            var rows = new Grid { Margin = new Thickness(32, 12, 32, 17) };
            var heading = new DockPanel();
            var select = ToolButton("选择电脑副本", Compare);
            select.Tag = "pill";
            select.MinWidth = 148;
            select.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(select, Dock.Right);
            heading.Children.Add(select);
            var name = SectionHeading(Titles[0], IndexNames[0], 36);
            heading.Children.Add(name);
            var sectionBar = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            sectionBar.Children.Add(StationText("常用工具", "Ink", 18, true));
            var caption = StationText("//   TOOLKIT", "Sub", 11);
            caption.FontFamily = DisplayFace;
            caption.Margin = new Thickness(13, 3, 14, 0);
            sectionBar.Children.Add(caption);
            var slash = new System.Windows.Shapes.Path { Data = Geometry.Parse("M0 10 L7 0 M6 10 L13 0 M12 10 L19 0 M18 10 L25 0 M24 10 L31 0 M30 10 L37 0"), Stroke = ColorOf("Sub"), StrokeThickness = 1.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            DockPanel.SetDock(slash, Dock.Right);
            sectionBar.Children.Add(slash);
            sectionBar.Children.Add(new Border { Height = 1, Background = ColorOf("Line"), VerticalAlignment = VerticalAlignment.Center });
            var context = StationContext();
            var action = StationAction(true);
            var search = StationSearch();
            var workbench = StationAction(false);
            var parts = new UIElement[] { heading, context, action, search, sectionBar, StationTools(), workbench };
            double[] weight = { 79, 45, 129, 69, 61, 164, 98 };
            double[] minimum = { 56, 24, 82, 44, 30, 86, 61 };
            for (int i = 0; i < parts.Length; i++)
            {
                rows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(weight[i], GridUnitType.Star), MinHeight = minimum[i] });
                Grid.SetRow(parts[i], i);
                rows.Children.Add(parts[i]);
            }
            rows.SizeChanged += (s, e) =>
            {
                bool compact = e.NewSize.Height < 515;
                search.Margin = new Thickness(0, compact ? 7 : 15, 0, 0);
                workbench.Margin = new Thickness(0, compact ? 9 : 22, 0, 0);
                ((TextBlock)name.Children[1]).FontSize = compact ? 26 : 36;
            };
            main.Children.Add(rows);
            stationPage = main;
            return main;
        }

        async void VerifyLocal()
        {
            if (Busy) return;
            var pick = new OpenFileDialog { Title = "选择要校验的本地文件，不解压、不执行", Filter = "所有文件|*.*" };
            if (pick.ShowDialog(View) != true) return;
            string file = pick.FileName, digest = null;
            if (!await Work(Operation.Hash, "正在校验本地文件…", false, (log, stop) => digest = FileCheck.Digest(file, log, stop))) return;
            PresentDialog(ChecksumDialog(Path.GetFileName(file), digest));
        }

        Window ChecksumDialog(string fileName, string digest)
        {
            var form = new StackPanel();
            var heading = new TextBlock { Text = fileName, ToolTip = fileName, FontWeight = FontWeights.SemiBold, FontSize = 15,
                TextTrimming = TextTrimming.CharacterEllipsis, Foreground = ColorOf("Ink") };
            form.Children.Add(heading);
            form.Children.Add(DialogSection("01", "本机计算的 SHA-256"));
            var output = Field();
            output.Text = digest;
            output.FontFamily = new FontFamily("Consolas");
            output.FontSize = 15;
            output.IsReadOnly = true;
            output.TextWrapping = TextWrapping.Wrap;
            System.Windows.Automation.AutomationProperties.SetName(output, "本机 SHA-256，可选中复制");
            form.Children.Add(output);
            var length = ToolText("", "Sub", 13, true);
            form.Children.Add(DialogSection("02", "粘贴发布者的摘要（可选）", length));
            var result = Paragraph("", true);
            var state = new Border { Margin = new Thickness(0, 12, 0, 10), Padding = new Thickness(12, 9, 12, 9),
                BorderThickness = new Thickness(3, 0, 0, 0), Child = result };
            var input = Field();
            input.FontFamily = output.FontFamily;
            input.FontSize = output.FontSize;
            input.TextWrapping = TextWrapping.Wrap;
            input.MaxLength = 128;
            System.Windows.Automation.AutomationProperties.SetName(input, "预期 SHA-256");
            var clear = ActionButton("清空", false);
            clear.MinWidth = 65;
            clear.VerticalAlignment = VerticalAlignment.Top;
            clear.Click += (s, e) => { input.Clear(); input.Focus(); };
            var field = new DockPanel();
            DockPanel.SetDock(clear, Dock.Right);
            field.Children.Add(clear);
            field.Children.Add(input);
            form.Children.Add(field);
            form.Children.Add(state);
            form.Children.Add(Paragraph("摘要一致只代表与提供的值相符，不能证明来源可信。"));
            Action update = () =>
            {
                string value = input.Text.Trim();
                bool valid = Regex.IsMatch(value, @"\A[0-9a-fA-F]{64}\z"), same = valid && Safe.Ignore.Equals(value, digest);
                length.Text = value.Length + " / 64 字符";
                result.Text = value.Length == 0 ? "等待比对" : !valid ? "请输入完整的 64 位十六进制摘要。" :
                    same ? "摘要一致" : "摘要不一致，请勿使用该文件。";
                string tone = !valid ? (value.Length == 0 ? "Sub" : "Gold") : same ? "Green" : "Red";
                result.Foreground = state.BorderBrush = ColorOf(tone);
                state.Background = ColorOf(tone == "Sub" ? "Inner" : tone + "Bg");
            };
            input.TextChanged += (s, e) => update();
            update();
            return BuildDialog("文件校验", form, null, 698, 535, label: "SHA-256");
        }

        void ShowCode(string code)
        {
            errorQuery = code ?? "";
            Navigate(Section.Errors);
        }

        DockPanel ErrorPage()
        {
            var main = Page("报错查询", "本地索引  ·  按完整编号优先匹配，再查范围。说明不是故障定论。", ToolButton("导入报告", PickCrash));
            var list = new StackPanel();
            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 11) };
            var rows = ToolText("");
            var field = ToolInput("输入 2168-0002、0x4A8 或关键词", errorQuery, 48, text => errorQuery = text.Trim());
            field.Height = 43;
            field.FontSize = 16;
            var clear = ToolButton("清空", () => field.Clear());
            var apply = ToolButton("带入游戏排障", () =>
            {
                gameCode = ErrorBook.Code(errorQuery) ?? "";
                check = null;
                Navigate(Section.Games);
                if (gameCode != "") RunGameCheck();
            }, true);
            apply.Height = clear.Height = 43;
            DockPanel.SetDock(apply, Dock.Right);
            line.Children.Add(apply);
            DockPanel.SetDock(clear, Dock.Right);
            line.Children.Add(clear);
            line.Children.Add(field);
            Top(main, line);
            var quick = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            foreach (var q in new[] { "2168-0002", "0x4A8", "microSD", "闪退", "网络", "下载" })
            {
                var link = ToolButton(q, () => field.Text = q);
                link.Tag = "pill";
                link.MinWidth = 0;
                link.Margin = new Thickness(0, 0, 6, 0);
                link.Height = 30;
                link.Padding = new Thickness(11, 0, 11, 0);
                link.FontSize = 12;
                quick.Children.Add(link);
            }
            rows.TextAlignment = TextAlignment.Right;
            quick.Children.Add(rows);
            Top(main, quick);
            Action update = () =>
            {
                list.Children.Clear();
                scroll.ScrollToTop();
                string code = ErrorBook.Code(errorQuery);
                apply.IsEnabled = code != null;
                var matches = ErrorBook.Search(errorQuery).ToList();
                rows.Text = (code == null ? "" : code + "  ·  ") + matches.Count + " 条匹配";
                if (matches.Count == 0)
                {
                    list.Children.Add(Empty(code == null ? "未找到匹配项" : code + "  ·  本地库暂未收录",
                        "支持 2xxx-xxxx、八位数字、0x 开头的 Horizon Result 或关键词。请勿输入内存地址。\n核对屏幕上的完整编号，可在任天堂支持站手动查询；不要套用相邻错误码。"));
                }
                foreach (var entry in matches)
                {
                    var stack = new StackPanel();
                    var heading = new DockPanel();
                    var select = ToolButton(code != null || !entry.Range ? "排查此码" : "填入前缀", () =>
                    {
                        if (code == null && entry.Range) { field.Text = entry.Code.Substring(0, 5); field.Focus(); field.CaretIndex = field.Text.Length; return; }
                        gameCode = code ?? entry.Code;
                        check = null;
                        Navigate(Section.Games);
                        RunGameCheck();
                    });
                    select.MinWidth = 85;
                    select.Height = 30;
                    select.FontSize = 12;
                    DockPanel.SetDock(select, Dock.Right);
                    if (code == null) heading.Children.Add(select);
                    var number = StationText(code ?? entry.Label, "Ink", matches.Count == 1 ? 38 : 22, true);
                    number.FontFamily = new FontFamily("Bahnschrift, Microsoft YaHei UI");
                    number.Margin = new Thickness(0, 0, 18, 0);
                    heading.Children.Add(number);
                    var title = ToolText(entry.Title, "Ink", 17, true);
                    title.VerticalAlignment = VerticalAlignment.Center;
                    heading.Children.Add(title);
                    stack.Children.Add(heading);
                    var advice = ToolText(entry.Advice, "Ink", 14);
                    advice.Margin = new Thickness(0, matches.Count == 1 ? 14 : 6, 0, 10);
                    advice.LineHeight = matches.Count == 1 ? 25 : 22;
                    stack.Children.Add(advice);
                    stack.Children.Add(ToolText((entry.Range ? "范围匹配 " + entry.Label : "精确条目") + "    ·    " + entry.Source, "Sub", 12));
                    var entryPanel = Surface(stack);
                    if (matches.Count == 1)
                    {
                        entryPanel.Padding = new Thickness(24, 18, 24, 22);
                        entryPanel.BorderThickness = new Thickness(0, 3, 0, 0);
                        entryPanel.BorderBrush = ColorOf("Ink");
                        entryPanel.CornerRadius = new CornerRadius(0);
                    }
                    list.Children.Add(entryPanel);
                }
            };
            field.TextChanged += (s, e) => update();
            field.KeyDown += (s, e) => { if (e.Key == Key.Enter) { update(); e.Handled = true; } };
            update();
            main.Children.Add(scroll);
            return main;
        }
    }
}
