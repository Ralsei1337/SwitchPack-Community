using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchPack
{
    partial class Shell
    {
        // A drive can change while an owned window is open. Its data is a snapshot,
        // not a live reading. Never silently transfer approval to another snapshot.
        event Action TargetInvalidated;

        Grid SearchPrompt(TextBox field, string prompt)
        {
            var box = new Grid();
            var hint = new TextBlock { Text = prompt + "    Ctrl+F", Foreground = ColorOf("Sub"), FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(12, 0, 10, 0), IsHitTestVisible = false };
            box.Children.Add(field);
            box.Children.Add(hint);
            field.TextChanged += (s, e) => hint.Visibility = field.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            return box;
        }

        static void EnableFind(Window window, TextBox field)
        {
            window.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control || !field.IsVisible) return;
                field.Focus();
                field.SelectAll();
                e.Handled = true;
            };
        }

        DockPanel DialogSection(string index, string title, TextBlock detail = null)
        {
            var line = new DockPanel { Margin = new Thickness(0, 12, 0, 8) };
            line.Children.Add(new Border { Background = ColorOf("Ink"), CornerRadius = new CornerRadius(2),
                Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0, 0, 10, 0),
                Child = new TextBlock { Text = index, FontFamily = DisplayFace, FontSize = 13, Foreground = ColorOf("Card"),
                    VerticalAlignment = VerticalAlignment.Center } });
            line.Children.Add(Paragraph(title, true));
            if (detail != null)
            {
                detail.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(detail, Dock.Right);
                line.Children.Add(detail);
            }
            line.Children.Add(new Border { Height = 1, Background = ColorOf("Line"), Margin = new Thickness(12, 0, 12, 0) });
            return line;
        }

        StackPanel Readout(string label, int value, string tone = "Ink")
        {
            var stack = new StackPanel { Margin = new Thickness(14, 7, 12, 9), VerticalAlignment = VerticalAlignment.Center };
            var number = new TextBlock { Text = value.ToString("N0"), FontSize = 23, FontFamily = DisplayFace,
                Foreground = ColorOf(tone), TextTrimming = TextTrimming.CharacterEllipsis };
            System.Windows.Documents.Typography.SetNumeralAlignment(number, FontNumeralAlignment.Tabular);
            number.ToolTip = label + "：" + number.Text;
            stack.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left,
                Child = number });
            stack.Children.Add(new TextBlock { Text = label, Foreground = ColorOf("Sub"), FontSize = 13 });
            return stack;
        }

        void SettleReadout(StackPanel tile)
        {
            // Only the selected number and label travel, inside the existing 14px inset.
            // The value, button surface and selection border are already in their final state.
            if (!DialogMotion || !tile.IsVisible) return;
            var offset = tile.RenderTransform as TranslateTransform;
            if (offset == null || offset.IsFrozen) tile.RenderTransform = offset = new TranslateTransform();
            Tween(offset, TranslateTransform.XProperty, -6, 0, 195, Decel);
            Tween(tile, UIElement.OpacityProperty, .68, 1, 155, Snap);
        }

        Border DrivePanel(Medium device)
        {
            var row = new DockPanel();
            if (!device.IsCopy && device.Capacity > 0 && device.Space >= 0 && device.Space <= device.Capacity)
            {
                var space = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                space.Children.Add(ToolText("可用 " + Safe.Size(device.Space) + "  /  共 " + Safe.Size(device.Capacity), "RailInk", 13));
                var meter = new Grid { Height = 4, Margin = new Thickness(0, 6, 0, 0), Background = TintOf("RailInk", .2) };
                meter.Children.Add(new Border { Background = ColorOf("Signal"), RenderTransform = new ScaleTransform(device.Space / (double)device.Capacity, 1) });
                space.Children.Add(meter);
                DockPanel.SetDock(space, Dock.Right);
                row.Children.Add(space);
            }
            var key = new TextBlock { Text = device.IsCopy ? "PC" : device.Root.Substring(0, 2), FontFamily = DisplayFace,
                Foreground = ColorOf("Signal"), FontSize = 32, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(key);
            var type = ToolText(device.IsCopy ? "电脑目录副本  /  只读" : "SD 卡   /   " + device.Format, "RailInk", 15, true);
            type.VerticalAlignment = VerticalAlignment.Center;
            type.Margin = new Thickness(16, 0, 8, 0);
            row.Children.Add(type);
            return new Border { Background = ColorOf("Rail"), Padding = new Thickness(16, 8, 16, 10),
                CornerRadius = new CornerRadius(2), Child = row };
        }

        Window DeviceDialog(ComboBox select)
        {
            var page = new StackPanel();
            select.ItemsSource = cards.ToList();
            select.SelectedItem = card;
            if (select.Items.Count > 1)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
                var label = Paragraph("目标设备", true);
                label.Margin = new Thickness(0, 0, 14, 0);
                label.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(label);
                row.Children.Add(select);
                page.Children.Add(row);
            }
            if (select.Items.Count == 1 && !card.IsCopy && !card.Writable)
            {
                page.Children.Add(DrivePanel(card));
                page.Children.Add(DialogWarning("设备告警 · 禁止写入", card.Block));
                page.Children.Add(Paragraph("目录统计不可用。请保留现场并先核对设备状态。"));
                return BuildDialog("设备与目录统计", page, null, 644, 494, label: "DEVICE STATUS", deviceBound: true);
            }
            var panel = new StackPanel();
            page.Children.Add(panel);
            return BuildDialog("设备与目录统计", page, "刷新统计", 644, 642, apply =>
            {
                Action update = () =>
                {
                    var device = select.SelectedItem as Medium;
                    panel.Children.Clear();
                    apply.IsEnabled = device != null && !stale;
                    if (!apply.IsEnabled) return;
                    bool current = device == card;
                    apply.Content = !current ? "切换设备" : device.IsCopy ? "重查副本" : "重查目录";
                    apply.Visibility = current && !device.IsCopy && !device.Writable ? Visibility.Collapsed : Visibility.Visible;
                    panel.Children.Add(DrivePanel(device));
                    // No disk reads here and no fallback to another medium's stats.
                    if (device.IgnoringWarning)
                        panel.Children.Add(DialogWarning("卷告警仍在 · 本次连接已忽略", device.WarningName + "。请保留独立备份，掉盘或读错时立即停止。"));
                    if (!device.IsCopy && !device.Writable)
                        panel.Children.Add(DialogWarning("设备告警 · 禁止写入", device.Block));
                    else if (!current)
                        panel.Children.Add(Paragraph("\n尚未读取这台设备的目录。选择“切换设备”后重新检查，不会写入。"));
                    else if (history != null && history.Pending != null)
                        panel.Children.Add(DialogWarning("存在中断记录", "未统计目录。请先保护数据，勿启动主机或移除回退文件。"));
                    else if (inventory == null || history == null)
                        panel.Children.Add(Paragraph("\n目录统计暂不可用。请检查目标和回退记录后重试。"));
                    else
                        AddInventory(panel, inventory);
                    panel.Children.Add(Paragraph(device.IsCopy ? "\n电脑副本不反映原卡容量或健康状态。" :
                        "\n仅显示上次读取的状态，不检查或修复整卡文件系统。"));
                };
                select.SelectionChanged += (s, e) => update();
                update();
            }, "DEVICE STATUS", true);
        }

        void AddInventory(StackPanel page, Inventory inv)
        {
            page.Children.Add(DialogSection("01", "已识别内容", ToolText("Atmosphère  " + (inv.Version ?? "版本未知"), "Ink", 14, true)));
            var fields = new UniformGrid { Columns = 3, Background = ColorOf("Line") };
            foreach (var item in new[] { Readout("自制应用文件", inv.Apps), Readout("悬浮组件文件", inv.Overlays),
                Readout("配置子目录", inv.Configs), Readout("自启标志", inv.Flags), Readout("游戏配置目录", inv.Games),
                Readout("存档导出目录", inv.Exports) })
                fields.Children.Add(new Border { Background = ColorOf("Inner"), Margin = new Thickness(0, 0, 1, 1), Child = item });
            page.Children.Add(new Border { BorderBrush = ColorOf("Line"), BorderThickness = new Thickness(1, 1, 0, 0), Child = fields });
            page.Children.Add(DialogSection("02", "配置痕迹"));
            page.Children.Add(Paragraph("虚拟系统配置：" + (inv.Emu ? "存在" : "未发现") + "　　　　调频配置：" + (inv.Overclock ? "存在" : "未发现")));
            page.Children.Add(ToolText("自启标志不代表正在运行。导出目录存在不代表存档完整。"));
        }

        Window WriteDialog(string title, string message, string drive)
        {
            var page = new StackPanel();
            page.Children.Add(DrivePanel(card));
            page.Children.Add(DialogSection("01", "本次更改"));
            var scope = Paragraph(message);
            scope.Foreground = ColorOf("Ink");
            page.Children.Add(scope);
            page.Children.Add(DialogWarning("写入风险", "写入失败可能导致无法启动。卡内回退区不能替代独立备份。请关闭其他换包工具，操作期间勿断开设备。"));
            var state = ToolText("", "Sub", 13, true);
            AutomationProperties.SetLiveSetting(state, AutomationLiveSetting.Polite);
            page.Children.Add(DialogSection("02", "核对目标", state));
            var ack = Check("我已核对设备、重要数据备份及本次更改范围", false);
            page.Children.Add(ack);
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var input = Field();
            input.Width = 100;
            input.MaxLength = 3;
            input.FontFamily = new FontFamily("Consolas, Microsoft YaHei UI");
            input.FontSize = 18;
            input.FontWeight = FontWeights.Bold;
            input.TextAlignment = TextAlignment.Center;
            DockPanel.SetDock(input, Dock.Right);
            row.Children.Add(input);
            var prompt = Paragraph("输入目标盘符 " + drive + "（含冒号）", true);
            prompt.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetLabeledBy(input, prompt);
            row.Children.Add(prompt);
            page.Children.Add(row);
            return BuildDialog(title, page, "确认写入", 624, 650, apply =>
            {
                Action update = () =>
                {
                    string typed = input.Text.Trim().Replace('：', ':');
                    bool matches = Safe.Ignore.Equals(typed, drive);
                    bool mismatch = !matches && typed.Length > 0;
                    apply.IsEnabled = !stale && matches && ack.IsChecked == true;
                    state.Text = stale ? "设备状态已变" : mismatch ? "盘符不匹配" : ack.IsChecked != true ? "请勾选核对项" :
                        !matches ? "等待输入盘符" : "盘符已匹配";
                    state.Foreground = ColorOf(stale || mismatch ? "Red" : apply.IsEnabled ? "Green" : "Sub");
                };
                input.TextChanged += (s, e) => update();
                ack.Checked += (s, e) => update();
                ack.Unchecked += (s, e) => update();
                update();
            }, "WRITE CHECK", true);
        }
    }
}
