using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using Microsoft.Win32;

namespace SwitchPack
{
    partial class Shell
    {
        TextBlock Paragraph(string text, bool strong = false)
        {
            return new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                Foreground = ColorOf(strong ? "Ink" : "Sub"),
                FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
                FontSize = strong ? 15 : 14,
                LineHeight = 23
            };
        }

        Button ActionButton(string title, bool primary)
        {
            return new Button
            {
                Content = title,
                Style = (Style)View.Resources[typeof(Button)],
                MinWidth = 96,
                Margin = new Thickness(9, 0, 0, 0),
                Background = primary ? new SolidColorBrush(Color.FromRgb(33, 108, 212)) : ColorOf("Soft"),
                BorderBrush = primary ? ColorOf("Blue") : ColorOf("Line"),
                Foreground = primary ? Brushes.White : ColorOf("Ink")
            };
        }

        CheckBox Check(string label, bool initial)
        {
            return new CheckBox
            {
                Content = Paragraph(label),
                IsChecked = initial,
                Padding = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 7, 0, 6)
            };
        }

        TextBox Field()
        {
            return new TextBox
            {
                Background = ColorOf("Inner"),
                Foreground = ColorOf("Ink"),
                CaretBrush = ColorOf("Ink"),
                BorderBrush = ColorOf("Line"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
                FontSize = 14
            };
        }

        static void Top(DockPanel root, UIElement element)
        {
            DockPanel.SetDock(element, Dock.Top);
            root.Children.Add(element);
        }

        bool Dialog(string title, FrameworkElement main, string action = null, int width = 590, int height = 420, Action<Button> init = null)
        {
            var d = new Window
            {
                Title = title,
                Owner = View,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
                Background = ColorOf("Card"),
                Foreground = ColorOf("Ink"),
                FontFamily = View.FontFamily,
                Width = Math.Min(width, SystemParameters.WorkArea.Width - 8),
                Height = Math.Min(height, SystemParameters.WorkArea.Height - 8),
                MinWidth = Math.Min(450, width),
                MinHeight = 310
            };
            var body = new DockPanel
            {
                Margin = new Thickness(24, 16, 24, 20)
            };
            d.Content = body;
            Top(body, new TextBlock { Text = title, Foreground = ColorOf("Ink"), FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14) });
            var footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 15, 0, 0)
            };
            DockPanel.SetDock(footer, Dock.Bottom);
            body.Children.Add(footer);
            var close = ActionButton(action == null ? "知道了" : "取消", false);
            close.IsCancel = true;
            footer.Children.Add(close);
            if (action != null)
            {
                var apply = ActionButton(action, true);
                footer.Children.Add(apply);
                apply.Click += (s, e) => d.DialogResult = true;
                if (init != null)
                    init(apply);
            }

            if (main is StackPanel)
                body.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = main });
            else
                body.Children.Add(main);
            modal = true;
            try
            {
                return d.ShowDialog() == true;
            }
            finally
            {
                modal = false;
            }
        }

        void Message(string title, string text)
        {
            var s = new StackPanel();
            s.Children.Add(Paragraph(text));
            Dialog(title, s, null, 560, 328);
        }

        void Help()
        {
            var s = new StackPanel();
            s.Children.Add(Paragraph("SwitchPack Community  ·  3.0.0-rc.1", true));
            s.Children.Add(Paragraph(@"完全离线的文件管理工具。自备可信的现代 Atmosphère 整合包，不提供固件、密钥、联网下载或任何授权绕过功能。

① 连接与保护
请先备份重要资料，使用关机后的读卡器或 Hekate 的 USB Tools → SD Card 连接，不要选 eMMC。DBI MTP 不支持盘符切换。只支持已有运行环境的 FAT32 / exFAT 可移动卡。卷告警或无法确认时禁止写卡，不会扫描修复或清除标志。

② 导入与预览
支持含 atmosphere/package3 和 stratosphere.romfs 的文件夹、ZIP 或系统 tar 支持的未加密 7Z。多套包请先分开。按 Ctrl+O 或把包拖进窗口。若已有电脑上的 SD 副本，选“副本对比”进行只读比较，用 F5 返回设备。Hekate 组件和第三方自启模块默认跳过。旧启动菜单、芯片引导、虚拟系统、存档路径不参与更新。保留设置按文件控制，不会清空某个目录。

③ 核对与回退
电脑演练复核源文件，不写入 SD 卡。确认前请打开变更明细。换包后安全弹出。SwitchPack.Rollback 只保存变动文件，不是独立备份；下次恢复仅针对本程序最近的一笔操作。断线时不要直接启动主机或删除回退记录。旧文件或记录不符时请人工保护数据。

④ 存档边界
工具不会读取系统内部存档。“备份到电脑”只复制可识别的已导出目录和选定应用文件，无法替代在主机上先导出游戏存档。备份可能含个人数据，请勿公开。"));
            Dialog("使用指南", s, null, 675, 610);
        }

        bool Confirm(string title, string message, string drive)
        {
            var s = new StackPanel();
            s.Children.Add(Paragraph("目标：" + drive + "    ·    " + card.Format + "    ·    " + Safe.Size(card.Capacity), true));
            s.Children.Add(Paragraph("\n" + message + "\n\n写入会改变运行文件，失败可能导致无法启动。回退区位于同一张卡上，不能替代独立备份。请关闭其他换包工具，操作期间勿断开。\n"));
            var ack = Check("我已核对设备、重要数据备份及本次更改范围", false);
            s.Children.Add(ack);
            var input = Field();
            input.MaxLength = 3;
            s.Children.Add(Paragraph("输入目标盘符 " + drive + " 以确认：", true));
            s.Children.Add(input);
            return Dialog(title, s, "确认写入", 580, 495, b =>
            {
                Action change = () => b.IsEnabled = ack.IsChecked == true && Safe.Ignore.Equals(input.Text.Trim().Replace('：', ':'), drive) && !stale;
                input.TextChanged += (x, e) => change();
                ack.Checked += (x, e) => change();
                ack.Unchecked += (x, e) => change();
                change();
            });
        }

        async void Devices()
        {
            if (card == null || Busy)
                return;
            var list = cards.ToList();
            var box = new StackPanel();
            var select = new ComboBox
            {
                ItemsSource = list,
                SelectedItem = card,
                Padding = new Thickness(9),
                FontSize = 14,
                Margin = new Thickness(0, 0, 0, 14)
            };
            box.Children.Add(select);
            var inv = inventory;
            if (inv != null)
                box.Children.Add(Paragraph((card.IsCopy ? "本地只读副本" : "当前设备：" + card.Root.Substring(0, 2)) + (card.Version == null ? "" : "  ·  Atmosphère " + card.Version) + "\n" + inv.Description() + "\n" + "自启标志：" + inv.Flags + " 个     游戏配置目录：" + inv.Games + " 个\n" + "已识别导出目录：" + inv.Exports + " 个（仅目录存在，不代表已有完整存档）\n" + "虚拟系统配置：" + (inv.Emu ? "存在" : "未发现") + "     调频配置：" + (inv.Overclock ? "存在" : "未发现") + "\n"));
            box.Children.Add(Paragraph(card.Block ?? "系统未报告阻止写入的卷告警。", true));
            box.Children.Add(Paragraph("\n这里仅查看已识别的目录和设备状态，不启动磁盘修复，不检查整卡文件系统。选择其他设备后点击确定刷新统计。"));
            if (Dialog("目标设备与目录统计", box, "确定", 604, 495) && !stale && select.SelectedItem != null)
            {
                card = (Medium)select.SelectedItem;
                await Inspect();
            }
        }

        async void Settings()
        {
            if (Busy)
                return;
            var s = new StackPanel();
            s.Children.Add(Paragraph("优先保留：保留同名文件，补齐缺失项。按包更新：更新包内同名文件并保留回退副本。完全跳过：不修改该类文件。\n"));
            var picks = new Dictionary<Group, ComboBox>();
            foreach (var group in rules.Rules.Keys.OrderBy(n => (int)n))
            {
                var row = new DockPanel
                {
                    Margin = new Thickness(0, 3, 0, 3)
                };
                var combo = new ComboBox
                {
                    Width = 188,
                    Padding = new Thickness(7),
                    FontSize = 13
                };
                combo.ItemsSource = new[]
                {
                    "完全跳过",
                    "优先保留",
                    "按包更新"
                };
                combo.SelectedIndex = (int)rules.For(group);
                if (group == Group.Module)
                {
                    combo.ItemsSource = new[]
                    {
                        "完全跳过",
                        "只补缺少的组件",
                        "随包调整旧自启"
                    };
                    combo.SelectedIndex = (int)rules.For(group);
                }

                DockPanel.SetDock(combo, Dock.Right);
                row.Children.Add(combo);
                row.Children.Add(Paragraph(Layout.Names[(int)group], true));
                s.Children.Add(row);
                picks[group] = combo;
            }

            s.Children.Add(Paragraph("\n启动菜单、存档、游戏、账号与密钥路径不开放替换。选择“随包调整旧自启”会暂存新包未包含的受支持 boot2.flag，不删除模块目录。脚本和第三方系统补丁不在自动部署范围内。"));
            if (!Dialog("自定义保留规则", s, "更新预览", 610, 645))
                return;
            var opt = new Options();
            foreach (var pair in picks)
                opt.Rules[pair.Key] = (Policy)pair.Value.SelectedIndex;
            strategy = "Custom";
            rules = opt;
            await Replan();
        }

        static readonly string[] Labels =
        {
            "新增",
            "替换",
            "保留",
            "跳过",
            "暂存"
        };
        sealed class Row
        {
            public string Action { get; set; }
            public string Name { get; set; }
            public string Type { get; set; }
            public string Reason { get; set; }
            public string Length { get; set; }
        }

        void Details(Plan selected)
        {
            if (selected != null)
                Review(selected, false);
        }

        bool Review(Plan selected, bool restoring)
        {
            var root = new DockPanel();
            var heading = Paragraph((selected.Target == null ? "离线候选 · 未与卡比对    " : "") + selected.Summary(), true);
            Top(root, heading);
            if (selected.Input != null)
                Top(root, Paragraph("可识别文件的清单指纹（不是官方签名）  " + selected.Input.Signature.Substring(0, 20) + "…"));
            var controls = new DockPanel
            {
                Margin = new Thickness(0, 12, 0, 12)
            };
            Top(root, controls);
            var filter = new ComboBox
            {
                ItemsSource = new[]
                {
                    "全部文件",
                    "只看变更",
                    "新增",
                    "替换",
                    "保留",
                    "跳过",
                    "暂存"
                },
                SelectedIndex = 0,
                VerticalContentAlignment = VerticalAlignment.Center,
                FontSize = 14,
                Width = 135,
                Margin = new Thickness(0, 0, 8, 0)
            };
            controls.Children.Add(filter);
            var caption = Paragraph("筛选  ");
            caption.VerticalAlignment = VerticalAlignment.Center;
            controls.Children.Add(caption);
            var search = Field();
            search.ToolTip = "路径、类别或原因";
            controls.Children.Add(search);
            var list = new ListView
            {
                Background = ColorOf("Inner"),
                Foreground = ColorOf("Ink"),
                BorderBrush = ColorOf("Line"),
                FontSize = 13
            };
            var view = new GridView();
            list.View = view;
            root.Children.Add(list);
            VirtualizingStackPanel.SetIsVirtualizing(list, true);
            VirtualizingStackPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
            var names = new[]
            {
                "操作",
                "相对路径",
                "类别",
                "大小",
                "说明"
            };
            string[] props =
            {
                "Action",
                "Name",
                "Type",
                "Length",
                "Reason"
            };
            double[] widths =
            {
                70,
                350,
                128,
                94,
                205
            };
            for (int i = 0; i < names.Length; i++)
                view.Columns.Add(new GridViewColumn { Header = names[i], Width = widths[i], DisplayMemberBinding = new System.Windows.Data.Binding(props[i]) });
            var rows = selected.Items.OrderByDescending(i => i.Changes).Select(i => new Row { Action = selected.Target == null && i.Mode == ActionKind.Add ? "候选" : Labels[(int)i.Mode], Name = i.Kind == Group.Protected ? "（排除项 · 不展示文件名）" : i.Path, Type = Layout.Names[(int)i.Kind], Length = Safe.Size(i.Length), Reason = i.Why }).ToList();
            Action update = () =>
            {
                var q = search.Text.Trim();
                int f = filter.SelectedIndex;
                list.ItemsSource = rows.Where(r => (f == 0 || (f == 1 && r.Action != "保留" && r.Action != "跳过") || (f >= 2 && (r.Action == Labels[f - 2] || f == 2 && r.Action == "候选"))) && (r.Name + " " + r.Type + " " + r.Reason).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            };
            search.TextChanged += (s, e) => update();
            filter.SelectionChanged += (s, e) => update();
            update();
            return Dialog(restoring ? "回退明细" : "变更明细", root, restoring ? "继续确认" : null, 945, 635);
        }

        async void Export()
        {
            if (Busy)
                return;
            if (card == null || inventory == null)
            {
                Message("未识别到 SD 卡", "请连接有盘符的可移动卡，点击刷新。");
                return;
            }

            if (card.IsCopy || !card.Exportable)
            {
                Message("不可导出", "仅支持从已识别的 Switch 可移动卡导出；本地对比模式不复制文件。");
                return;
            }

            var target = card;
            var s = new StackPanel();
            s.Children.Add(Paragraph("只复制你选择的文件到电脑上的新 ZIP。不会把存档写回卡，也不能直接读取系统或虚拟系统内部的存档。\n"));
            var saves = Check("已导出的存档目录：JKSV、Checkpoint、EdiZon、DBI 等", true);
            var apps = Check("自制软件主程序与悬浮菜单（不含大型游戏资源）", false);
            var settings = Check("可识别的个人设置、超频参数、帧率配置和金手指文本", false);
            s.Children.Add(saves);
            s.Children.Add(apps);
            s.Children.Add(settings);
            var warning = Paragraph("\n导出文件未经加密，可能包含个人信息，请勿上传。异常中断的 .partial 不能当作完整备份。" + (target.Writable ? "" : "\n当前卡存在告警。如遇读错、掉盘，请不要继续。大量读取也有风险，建议仅导出最重要的资料。"));
            s.Children.Add(warning);
            var risk = Check("了解读取风险，仅从卡读取所选资料到电脑", false);
            if (!target.Writable)
                s.Children.Add(risk);
            if (!Dialog("备份到电脑 · " + target.Root.Substring(0, 2), s, "选择保存位置", 605, 530, b =>
            {
                Action change = () => b.IsEnabled = (saves.IsChecked == true || apps.IsChecked == true || settings.IsChecked == true) && !stale && (target.Writable || risk.IsChecked == true);
                foreach (var c in new[]
                {
                    saves,
                    apps,
                    settings,
                    risk
                }

                )
                {
                    c.Checked += (o, e) => change();
                    c.Unchecked += (o, e) => change();
                }

                change();
            }))
                return;
            var save = new SaveFileDialog
            {
                Title = "另存为新的本地 ZIP",
                Filter = "备份 (*.zip)|*.zip",
                FileName = "SwitchPack-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip",
                OverwritePrompt = false
            };
            if (save.ShowDialog(View) != true || stale || target != card)
                return;
            string title = save.FileName, answer = null;
            bool doSaves = saves.IsChecked == true, doApps = apps.IsChecked == true, doConfig = settings.IsChecked == true, agreed = risk.IsChecked == true;
            if (await Work("准备本地副本…", false, (log, ct) => answer = Backup.Export(target, title, doSaves, doApps, doConfig, log, ct, agreed)))
                Message("已完成本地备份", answer);
        }
    }
}
