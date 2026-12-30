using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("SwitchPack Community")]
[assembly: AssemblyDescription("Local package planner and reversible SD updates")]
[assembly: AssemblyProduct("SwitchPack Community")]
[assembly: AssemblyVersion("3.0.0.0")]
[assembly: AssemblyFileVersion("3.0.0.6")]
[assembly: AssemblyInformationalVersion("3.0.0-rc.6")]
namespace SwitchPack
{
    partial class Shell
    {
        internal readonly Window View;
        readonly FontFamily WideFace, DisplayFace;
        readonly Dictionary<string, Brush> night = new Dictionary<string, Brush>();
        readonly string[] keys =
        {
            "Canvas",
            "Card",
            "Inner",
            "Line",
            "Ink",
            "Sub",
            "Soft",
            "Blue",
            "Red",
            "BlueBg",
            "RedBg",
            "Gold",
            "GoldBg",
            "Green",
            "GreenBg"
        };
        readonly string[] light =
        {
            "#F2F2F2", "#FFFFFF", "#F6F6F6", "#CFCFCF", "#191919", "#585858", "#FBFBFB",
            "#222222", "#AA3027", "#E6E6E6", "#FFE7E4", "#894100", "#FFF0D7", "#0A614B", "#DFF4EC"
        };
        readonly DispatcherTimer timer = new DispatcherTimer();
        List<Medium> cards = new List<Medium>();
        Medium card;
        Package package;
        Plan plan;
        Inventory inventory;
        History history;
        Options rules = new Options();
        string strategy = "Keep";
        CancellationTokenSource running;
        bool writing, stale, modal;
        bool Busy
        {
            get
            {
                return running != null;
            }
        }

        T Get<T>(string name)
            where T : FrameworkElement
        {
            return (T)View.FindName(name);
        }

        Button Button(string name)
        {
            return Get<Button>(name);
        }

        TextBlock Label(string name)
        {
            return Get<TextBlock>(name);
        }

        void Text(string key, string value)
        {
            Label(key).Text = value;
            Label(key).ToolTip = value;
        }

        Brush ColorOf(string key)
        {
            return (Brush)View.Resources[key];
        }

        Brush TintOf(string key, double opacity)
        {
            var solid = ColorOf(key) as SolidColorBrush;
            return solid == null ? ColorOf(key) : ThemeDesign.Tint(solid.Color, opacity);
        }

        void On(string name, Action action)
        {
            Button(name).Click += (s, e) => action();
        }

        [STAThread]
        public static int Main(string[] args)
        {
            bool check = args.Length == 1 && args[0] == "--startup-check";
            try
            {
                var app = new Application();
                var view = new Shell(check ? null : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                    Environment.SpecialFolderOption.DoNotVerify));
                view.Navigate(Section.Maintenance);
                // Exercise the actual WinExe and its resources without showing a window,
                // reading saved preferences or registering the device refresh on Loaded.
                if (check) return view.CheckStartup() ? 0 : 2;
                app.DispatcherUnhandledException += (s, e) =>
                {
                    e.Handled = true;
                    MessageBox.Show(Safe.MaskError(e.Exception), "SwitchPack · 操作中止", MessageBoxButton.OK, MessageBoxImage.Warning);
                };
                view.View.Loaded += (s, e) => view.Refresh();
                return app.Run(view.View);
            }
            catch (Exception e)
            {
                if (!check) MessageBox.Show(Safe.MaskError(e), "SwitchPack 无法启动");
                return 1;
            }
        }

        bool CheckStartup()
        {
            var root = (FrameworkElement)View.Content;
            var size = new Size(1236, 790);
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            return Get<ContentControl>("ToolsBody").ActualWidth > 0 &&
                WideFace.FamilyNames.Values.Any(n => n.StartsWith("SP Terminal", StringComparison.Ordinal)) &&
                DisplayFace.FamilyNames.Values.Contains("SP Terminal Display");
        }

        internal Shell(string preferencesRoot, Func<IAudioOutput> output = null)
        {
            using (var data = Assembly.GetExecutingAssembly().GetManifestResourceStream("main"))
                View = (Window)XamlReader.Load(data);
            // Shell's static initializer may run before Application registers WPF's pack scheme.
            var packRoot = new Uri("pack://application:,,,/");
            WideFace = new FontFamily(packRoot, "./assets/#SP Terminal Wide");
            DisplayFace = new FontFamily(packRoot, "./assets/#SP Terminal Display");
            View.Resources["WideFace"] = WideFace;
            View.Resources["DisplayFace"] = DisplayFace;
            foreach (string k in keys)
                night[k] = ColorOf(k);
            Rect area = SystemParameters.WorkArea;
            View.MinHeight = Math.Min(View.MinHeight, area.Height);
            View.MinWidth = Math.Min(View.MinWidth, area.Width);
            View.Width = Math.Min(View.Width, area.Width);
            View.Height = Math.Min(View.Height, area.Height);
            InitNavigation();
            InitThemes(preferencesRoot);
            InitCompanion(output);
            On("Close", View.Close);
            On("Mini", () => View.WindowState = WindowState.Minimized);
            On("Maxi", () => View.WindowState = View.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
            View.StateChanged += (s, e) => Button("Maxi").Content = View.WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
            On("Help", Help);
            On("Theme", Toggle);
            On("Refresh", Refresh);
            On("Cards", Devices);
            On("DriveWarning", ToggleWarning);
            On("Compare", Compare);
            On("Backup", Export);
            On("Undo", Undo);
            On("Open", Open);
            On("Folder", Folder);
            On("DropZone", Open);
            On("Library", Library);
            On("Settings", Settings);
            On("Details", () => Details(plan));
            On("Keep", () => Preset("Keep"));
            On("Core", () => Preset("Core"));
            On("Quiet", () => Preset("Quiet"));
            On("Verify", Simulate);
            On("Apply", Apply);
            On("Cancel", () =>
            {
                if (Busy && !writing)
                    running.Cancel();
            });
            View.DragOver += (s, e) =>
            {
                e.Effects = !Busy && !Switching && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            View.Drop += (s, e) =>
            {
                if (Busy || Switching)
                    return;
                string[] f = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (section == Section.Games || section == Section.Errors || (section == Section.Maintenance && f != null && f.Length == 1 &&
                    (Safe.Ignore.Equals(Path.GetExtension(f[0]), ".log") || Safe.Ignore.Equals(Path.GetExtension(f[0]), ".txt"))))
                {
                    if (f != null && f.Length == 1) ImportCrash(f[0]);
                    else Status("请选择单份报告", "仅支持 .log 或 .txt 文本，不接受转储文件。");
                    return;
                }
                if (section == Section.Companion)
                {
                    AddMusic(f ?? new string[0]);
                    return;
                }
                if (section == Section.Themes)
                {
                    if (f != null && f.Length == 1)
                    {
                        if (Safe.Ignore.Equals(Path.GetExtension(f[0]), ThemeLibrary.Extension)) ImportLook(f[0]);
                        else ImportWallpaper(f[0]);
                    }
                    else Status("请只拖入一个文件", "主题工坊接受本地 PNG、JPG 或 .sptheme 主题包。");
                    return;
                }
                if (f != null && f.Length == 2)
                {
                    Navigate(Section.Pair);
                    LoadPair(f[0], f[1]);
                }
                else if (f != null && f.Length == 1 && section == Section.Pair)
                    LoadPair(left == null ? f[0] : null, left == null ? null : f[0]);
                else if (f != null && f.Length == 1 && section == Section.Backups)
                    AuditBackup(f[0]);
                else if (f != null && f.Length == 1)
                    Import(f[0]);
                else
                    Message("请选择一套或两套包", "拖入一个包进行预览，或同时拖入两个包只读比较。");
            };
            View.PreviewKeyDown += (s, e) =>
            {
                if (Busy)
                    return;
                if ((e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control) || (e.Key == Key.Escape && Switching))
                {
                    if (!e.IsRepeat) ToggleSwitcher();
                    e.Handled = true;
                    return;
                }
                if (Switching) return;
                if (e.Key == Key.F6 && section == Section.Maintenance && Keyboard.Modifiers == ModifierKeys.None &&
                    Button("RelayToggle").Visibility == Visibility.Visible)
                {
                    if (!e.IsRepeat) ToggleRelay();
                }
                else if (e.Key == Key.F7)
                {
                    if (!e.IsRepeat) ToggleDepth();
                }
                else if (e.Key == Key.F8)
                {
                    if (!e.IsRepeat) ToggleMeter();
                }
                else if (e.Key == Key.F5)
                    Refresh();
                else if (e.Key == Key.F1)
                    Help();
                else if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    if (section == Section.Games || section == Section.Errors) PickCrash();
                    else if (section == Section.Companion) PickMusic();
                    else if (section == Section.Themes) ChooseWallpaper();
                    else Open();
                }
                else
                    return;
                e.Handled = true;
            };
            View.Closing += (s, e) =>
            {
                if (Busy)
                {
                    e.Cancel = true;
                    if (!writing)
                        running.Cancel();
                    Status("请等待当前任务结束", writing ? "不要断开设备。" : "正在安全取消…");
                }
            };
            View.Closed += (s, e) => timer.Stop();
            Get<Border>("Track").SizeChanged += (s, e) => Meter();
            timer.Interval = TimeSpan.FromMilliseconds(850);
            timer.Tick += (s, e) =>
            {
                if (Busy || modal || !View.IsEnabled)
                    return;
                timer.Stop();
                Refresh();
            };
            View.SourceInitialized += (s, e) =>
            {
                var src = HwndSource.FromHwnd(new WindowInteropHelper(View).Handle);
                if (src != null)
                    src.AddHook(DeviceMessage);
            };
            Paint();
        }

        IntPtr DeviceMessage(IntPtr hwnd, int message, IntPtr wp, IntPtr lp, ref bool handled)
        {
            // A hot-plug must never turn an explicit PC-only session into a writable target.
            if (card != null && card.IsCopy) return IntPtr.Zero;
            if (message == 0x219 && (wp.ToInt64() == 0x8000 || wp.ToInt64() == 0x8004))
            {
                stale = true;
                if (card != null) card.RevokeWarning();
                if (TargetInvalidated != null) TargetInvalidated();
                ForgetScan(true);
                if (section == Section.Games || section == Section.Maintenance || section == Section.Health) RenderSection();
                PlaceBuddy();
                timer.Stop();
                timer.Start();
                if (!writing)
                {
                    Button("Apply").IsEnabled = false;
                    Button("Undo").IsEnabled = false;
                }
                UpdateAmbient(); // Cancel immediately, not after the 850 ms device-refresh debounce.
            }

            return IntPtr.Zero;
        }

        void Meter()
        {
            double width = Get<Border>("Track").ActualWidth;
            var bar = Get<Border>("Fill");
            bar.Width = card != null && card.Capacity > 0 ? Math.Max(0, Math.Min(width, width * (card.Space / (double)card.Capacity))) : 0;
            bar.Background = card != null && card.Space < 1024 * Safe.MiB ? ThemeDesign.Tint(ThemeDesign.Hex("FFAE62"), 1) : ColorOf("RailInk");
        }

        void Status(string text, string hint)
        {
            if (Label("Status").Text != text) Ignite();
            Text("Status", text);
            Text("Hint", hint);
        }

        void DeviceInfo(string badge, string color, string bg, string info)
        {
            Text("Badge", badge);
            Text("Alert", info);
            Text("AlertIcon", color == "Gold" ? "\uE7BA" : color == "Green" ? "\uE73E" : "\uE946");
            Label("Alert").Foreground = Label("AlertIcon").Foreground = Label("Badge").Foreground = ColorOf(color);
            Get<Border>("BadgeBox").Background = Get<Border>("AlertBox").Background = ColorOf(bg);
        }

        bool ReadyTarget
        {
            get { return !Busy && !stale && card != null && !card.IsCopy && card.Writable && history != null; }
        }

        bool CanWrite
        {
            get { return ReadyTarget && inventory != null && history.Pending == null; }
        }

        bool CanUndo
        {
            get { return ReadyTarget && (history.Pending != null || (inventory != null && history.Last != null)); }
        }

        bool CanAuthorize(Plan task, string pending)
        {
            if (pending != null) return task == null && CanUndo && pending == history.Pending;
            return CanWrite && task != null && task.Target == card && task.Snapshot == history.Key;
        }

        // Counts are never interpolated. The fine lines show the share of entries in
        // the current plan, not bytes or write progress. Unknowns stay blank.
        void PaintMetrics()
        {
            bool animate = section == Section.Home && Live && !TargetBlocked && plan != null;
            int total = plan == null ? 0 : plan.Items.Count;
            for (int i = 0; i < 5; i++)
            {
                bool available = plan != null && (plan.Target != null || i == (int)ActionKind.Add || i == (int)ActionKind.Ignore);
                int count = available ? plan.Count((ActionKind)i) : 0;
                string number = available ? count.ToString("N0") : "—";
                var metric = Label("M" + i);
                if (number != metric.Text)
                {
                    metric.Text = number;
                    if (animate && available) Reveal(metric, 0, 6, i * 22, 205);
                    else SettleReveal(metric);
                }
                var track = Get<Border>("ShareTrack" + i);
                double share = total == 0 ? 0 : count / (double)total;
                track.Visibility = available && total > 0 ? Visibility.Visible : Visibility.Hidden;
                ((StackPanel)metric.Parent).ToolTip = track.Visibility == Visibility.Visible ?
                    "占预览条目 " + share.ToString("P1") + "  ·  按条目数统计，非写入进度" : null;
                var line = Get<Border>("Share" + i);
                var scale = (ScaleTransform)line.RenderTransform;
                if (scale.IsFrozen) line.RenderTransform = scale = scale.Clone();
                if ((double)scale.GetAnimationBaseValue(ScaleTransform.ScaleXProperty) != share)
                    MoveTo(scale, ScaleTransform.ScaleXProperty, share, animate && !Economy ? 300 : 0, Decel);
            }
        }

        void Paint()
        {
            if (Busy) { StopMeter(); ReleasePress(false); ClearContact(); ChangeHover(null); StopMotion(); }
            if (TargetBlocked || (card != null && card.OffersWarning)) SettleReveal(Get<Border>("DrivePanel"));
            PaintNavigation();
            UpdateAmbient();
            if (card == null)
            {
                Text("Device", "目标 SD 卡");
                Text("DiskInfo", "未连接时也可以检查整合包");
                Text("Capacity", "等待可移动磁盘");
                DeviceInfo("离线预览", "Sub", "Soft", "请使用读卡器，或 Hekate → USB Tools → SD Card。DBI 的 MTP 模式不能换包。");
            }
            else
            {
                Text("Device", card.IsCopy ? "电脑目录副本" : "SD 卡  " + card.Root.Substring(0, 2) + "   ·   " + card.Format);
                Text("DiskInfo", inventory == null ? "未读取目录统计" : inventory.Description());
                Text("Capacity", card.IsCopy ? "本地对比 · 刷新可返回 SD 卡" : "剩余 " + Safe.Size(card.Space) + " / " + Safe.Size(card.Capacity));
                if (card.IsCopy)
                    DeviceInfo("本地对比", "Blue", "BlueBg", card.Block);
                else if (!card.Writable)
                    DeviceInfo("只读保护", "Gold", "GoldBg", card.Block);
                else if (history == null || (inventory == null && history.Pending == null))
                    DeviceInfo("未就绪", "Gold", "GoldBg", "设备或回退记录未就绪，当前不可写入。");
                else if (history.Pending != null)
                    DeviceInfo("操作中断", "Gold", "GoldBg", "请勿启动主机。先核对上次操作的中断记录，不要改动卡内回退目录。");
                else if (card.IgnoringWarning)
                    DeviceInfo("已忽略告警", "Gold", "GoldBg", card.WarningName + " · 允许读写，卷标记仍在。请先保留独立备份。");
                else
                    DeviceInfo("已就绪", "Green", "GreenBg", "只更改预览中选定的文件。卡内回退不是独立备份，重要数据请另存电脑。");
            }

            var exception = Button("DriveWarning");
            exception.Visibility = card != null && card.OffersWarning ? Visibility.Visible : Visibility.Collapsed;
            exception.Content = card != null && card.IgnoringWarning ? "恢复只读" : "忽略告警…";
            exception.IsEnabled = !Busy && !stale;
            Meter();
            Button("Cards").Content = cards.Count > 1 ? "切换设备  ›" : "设备详情  ›";
            Text("PackName", package == null ? "拖放压缩包或文件夹" : package.Name);
            Text("PackInfo", package == null ? "支持 ZIP、7Z 和目录 · 拖入两套包直接对比" : "Atmosphère " + package.Version + "   /   " + package.Build);
            Text("BuildInfo", package == null ? "只使用你信任的包。程序不下载固件。" : "可识别 " + package.Files.Count(f => f.Kind != Group.Protected).ToString("N0") + " 个文件  ·  " + Safe.Size(package.Length) + "  ·  点击重新选包");
            Text("KeepTitle", strategy == "Custom" ? "自定义保留规则" : "保留优先");
            Text("KeepDesc", strategy == "Custom" ? "已调整分类规则，点击右上角查看或修改" : "更新核心，保留同名应用和配置，补齐缺失项");
            foreach (string k in new[] { "Keep", "Core", "Quiet" })
            {
                bool selected = strategy == k || (k == "Keep" && strategy == "Custom");
                Button(k).Background = ColorOf(selected ? "BlueBg" : "Inner");
                Button(k).BorderBrush = ColorOf(selected ? "Blue" : "Line");
                var pin = Get<Border>(k + "Pin");
                pin.Background = selected ? ColorOf("Signal") : Brushes.Transparent;
                pin.BorderBrush = ColorOf(selected ? "SignalInk" : "Sub");
                var dot = Label(k + "Dot");
                dot.Foreground = ColorOf("SignalInk");
                if (selected && dot.Text.Length == 0 && section == Section.Home && Live && !Economy)
                {
                    var zoom = pin.RenderTransform as ScaleTransform;
                    if (zoom == null || zoom.IsFrozen) pin.RenderTransform = zoom = new ScaleTransform();
                    Tween(zoom, ScaleTransform.ScaleXProperty, .72, 1, 195, Hero);
                    Tween(zoom, ScaleTransform.ScaleYProperty, .72, 1, 195, Hero);
                }
                dot.Text = selected ? "\uE73E" : "";
            }
            PaintMetrics();
            Text("M0Hint", plan != null && plan.Target == null ? "候选文件" : "新增");
            Text("Space", plan == null ? "" : plan.Target == null ? "包内预览 · 未与卡比对" : "暂存估算 " + Safe.Size(plan.Needed) + "  ·  另留 128 MiB");
            foreach (string name in new[]
            {
                "Compare",
                "Open",
                "Folder",
                "Library",
                "DropZone",
                "Refresh",
                "Settings",
                "Keep",
                "Core",
                "Quiet"
            }

            )
                Button(name).IsEnabled = !Busy;
            Button("Cards").IsEnabled = !Busy && card != null;
            Button("Backup").IsEnabled = !Busy;
            Button("Details").IsEnabled = !Busy && plan != null;
            Button("Verify").IsEnabled = section == Section.Home && !Busy && package != null && plan != null;
            Button("Undo").Content = history != null && history.Pending != null ? "恢复中断" : "恢复上次";
            Button("Undo").IsEnabled = section == Section.Home && CanUndo;
            var go = Button("Apply");
            go.IsEnabled = section == Section.Home && CanWrite && plan != null && plan.Target == card && plan.Changes > 0 && Store.Enough(card.Space, plan);
            go.Content = writing ? "正在写入…" : card != null && !card.Writable ? "只读保护" : "开始换包";
            go.Background = go.IsEnabled ? ColorOf("Primary") : ColorOf("Soft");
            go.Foreground = go.IsEnabled ? ColorOf("SignalInk") : ColorOf("Sub");
            Button("Cancel").Visibility = Busy && !writing ? Visibility.Visible : Visibility.Collapsed;
            Get<ProgressBar>("Progress").Visibility = Busy ? Visibility.Visible : Visibility.Collapsed;
            Label("Hint").Visibility = Busy ? Visibility.Collapsed : Visibility.Visible;
        }

        void Guide()
        {
            if (section == Section.Companion)
            {
                CompanionGuide();
                return;
            }
            if (section == Section.Themes)
            {
                ThemeStatus();
                return;
            }
            if ((section == Section.Maintenance || section == Section.Games) && TargetBlocked)
            {
                Status("目标未就绪 · 请核对环境", "如存在中断记录，请勿启动主机。先保护数据，再查看工作台的恢复选项。");
                return;
            }
            if (section != Section.Home && section != Section.Modules)
            {
                Status(section == Section.Backups ? "电脑备份 · 不写回 SD 卡" : "只读工具 · 不执行换包", SectionHint());
                return;
            }
            if (card != null && history != null && history.Pending != null)
            {
                Status("检测到中断记录", "请先保护数据，确认介质安全后再恢复。");
                return;
            }

            if (section == Section.Modules)
                Status("按模块核对自启标志", SectionHint());
            else if (package == null)
                Status("等待导入", "拖入一套整合包预览，或同时拖入两套进行只读对比。");
            else if (plan == null)
                Status("预览未完成", "刷新设备或重新选择整合包。");
            else if (!CanWrite)
                Status("预览模式 · 未写入 SD 卡", card != null && card.IsCopy ? "对比结果只适用于所选电脑副本。" : "可核对包内清单，不在告警卡上做文件比对。");
            else if (plan.Changes == 0)
                Status("无需写入", "当前规则下没有需要交换的文件。");
            else if (!Store.Enough(card.Space, plan))
                Status("可用空间不足", "需容纳暂存数据，并额外预留 128 MiB。");
            else
                Status("等待确认 · " + plan.Changes + " 项变更", "请先查看明细并备份重要数据。");
        }

        // Schedule after the operation's continuation. Waiting here would yield between
        // target validation and the caller's result checks, and can show stale UI.
        void QueueBoot()
        {
            if (bootPending) View.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(TryBoot));
        }

        async Task<bool> Work(Operation kind, string title, bool write, Action<Action<int, string>, CancellationToken> job)
        {
            if (Busy)
                return false;
            writing = write;
            running = new CancellationTokenSource();
            var token = running.Token;
            var bar = Get<ProgressBar>("Progress");
            bar.IsIndeterminate = true;
            Status(title, "");
            Paint();
            var tracker = new Progress<Tuple<int, string>>(s =>
            {
                if (running == null || running.Token != token)
                    return;
                bar.IsIndeterminate = s.Item1 < 0;
                bar.Value = Math.Max(0, Math.Min(100, s.Item1));
                Text("Status", s.Item2);
            }) as IProgress<Tuple<int, string>>;
            Exception error = null;
            try
            {
                await Task.Run(() => job((n, t) => tracker.Report(Tuple.Create(n, t)), token));
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                Record(kind, error == null, error is OperationCanceledException);
                running.Dispose();
                running = null;
                writing = false;
                Paint();
                Guide();
                AfterTask(kind, error == null, error is OperationCanceledException || token.IsCancellationRequested);
                if (section == Section.Log) RenderSection();
            }

            QueueBoot();
            if (error == null)
                return true;
            if (error is OperationCanceledException || token.IsCancellationRequested)
                Status("已取消", "未执行启动文件交换。");
            else
            {
                var msg = Safe.MaskError(error);
                Status("操作未完成", msg);
                Message("操作未完成", msg);
            }

            return false;
        }

        async void ToggleWarning()
        {
            var disk = card as WindowsCard;
            if (disk == null || !disk.OffersWarning || Busy || stale || Switching) return;
            if (disk.IgnoringWarning)
            {
                disk.RevokeWarning();
                await Inspect();
                return;
            }
            string drive = disk.Root.Substring(0, 2);
            if (!Dialog("忽略本卡卷告警", Paragraph(drive + "   /   " + disk.WarningName +
                "\n\n本次连接允许体检、换包写入和恢复。卷告警并未清除，读写可能损坏文件或导致无法启动。请先在其他介质上备份重要数据；出现读错、掉盘请立即停止。" +
                "\n\n仅适用于这张卡和当前告警。刷新、换卡或断开后失效。实际写入仍需核对清单和盘符。"),
                "忽略告警，允许读写", 575, 475, label: "VOLUME WARNING", deviceBound: true) || disk != card || stale || Busy) return;
            VolumeReading reading = null;
            string signature = null;
            if (!await Work(Operation.Inspect, "重新确认卷状态和核心文件…", false, (log, ct) =>
            {
                reading = disk.RecheckWarning(out signature);
                ct.ThrowIfCancellationRequested();
            }) || disk != card || stale || Busy) return;
            disk.AcceptWarning(reading, signature);
            await Inspect(); // Always discard the previous inventory, history and plan.
        }

        async void Refresh()
        {
            if (Busy)
                return;
            ForgetScan(true);
            stale = false;
            timer.Stop();
            var prev = card;
            if (prev != null) prev.RevokeWarning();
            card = null;
            inventory = null;
            history = null;
            plan = null;
            RenderSection();
            List<Medium> list = null;
            if (!await Work(Operation.Detect, "只读查询设备状态…", false, (log, c) =>
            {
                list = WindowsCard.Detect().Cast<Medium>().ToList();
            }))
                return;
            cards = list;
            card = cards.FirstOrDefault(t => prev != null && t.Root == prev.Root) ?? cards.FirstOrDefault();
            await Inspect();
        }

        async Task Inspect()
        {
            ForgetScan(true);
            var target = card;
            inventory = null;
            history = null;
            plan = null;
            Inventory inv = null;
            History hist = null;
            if (target != null && (target.IsCopy || target.Writable))
            {
                bool ok = await Work(Operation.Inspect, "统计应用和设置目录…", false, (log, c) =>
                {
                    target.Check(false);
                    hist = Store.Read(target);
                    if (hist.Pending == null) inv = Inventory.Read(target, c);
                });
                if (ok)
                {
                    inventory = inv;
                    history = hist;
                    if (companion.Enabled && companion.Frequency == 0 && !stale && inv != null && hist.Pending == null)
                        Speak("设备提示", target.IsCopy ? "正在查看电脑副本，不会写入 SD 卡。" : "操作前请先核对盘符、容量和独立备份。");
                }
            }

            await Replan();
            RenderSection();
            TryBoot();
        }

        async Task Replan()
        {
            plan = null;
            Paint();
            Guide();
            if (package == null)
                return;
            var current = card != null && (card.Writable || card.IsCopy) && inventory != null && history != null && history.Pending == null ? card : null;
            var snapshot = rules.Copy();
            var input = package;
            Plan result = null;
            if (await Work(Operation.Plan, "只读比对文件…", false, (log, c) =>
            {
                result = Plan.Make(current, input, snapshot, c);
            }))
            {
                plan = result;
                Paint();
                Guide();
            }
        }

        async void Preset(string which)
        {
            if (Busy)
                return;
            rules = new Options
            {
                OnlyCore = which == "Core",
                Quiet = which == "Quiet"
            };
            if (rules.Quiet)
                foreach (var g in rules.Rules.Keys.ToArray())
                    rules.Rules[g] = Policy.Skip;
            strategy = which;
            await Replan();
        }

        async void Import(string path)
        {
            if (Busy)
                return;
            Navigate(Section.Home);
            package = null;
            plan = null;
            Package result = null;
            if (await Work(Operation.Import, "读取整合包，建立文件指纹…", false, (log, c) => result = Package.Load(path, log, c)))
            {
                package = result;
                await Replan();
            }
        }

        void Open()
        {
            if (section == Section.Backups) { PickBackup(); return; }
            var d = new OpenFileDialog
            {
                Filter = "整合包 (*.zip;*.7z)|*.zip;*.7z",
                CheckFileExists = true,
                Multiselect = false,
                Title = "选择可信的本地包"
            };
            if (d.ShowDialog(View) == true)
            {
                if (section == Section.Pair) LoadPair(left == null ? d.FileName : null, left == null ? null : d.FileName);
                else Import(d.FileName);
            }
        }

        async void Compare()
        {
            if (Busy)
                return;
            using (var picker = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "选择电脑上的 SD 文件副本（只读对比，需含 atmosphere/package3）",
                ShowNewFolderButton = false
            }

            )
            {
                if (picker.ShowDialog(new OwnerHandle(View)) != System.Windows.Forms.DialogResult.OK)
                    return;
                try
                {
                    var selected = new ReferenceFolder(picker.SelectedPath);
                    if (section != Section.Health && section != Section.Modules && section != Section.Games && section != Section.Maintenance) Navigate(Section.Home);
                    if (card != null) card.RevokeWarning();
                    card = selected;
                    timer.Stop();
                    cards = new List<Medium>
                    {
                        card
                    };
                    stale = false;
                    await Inspect();
                }
                catch (Exception ex)
                {
                    Message("无法对比", Safe.MaskError(ex));
                }
            }
        }

        void Folder()
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "选择整合包根目录，内含 atmosphere 文件夹",
                ShowNewFolderButton = false
            }

            )
            {
                if (dialog.ShowDialog(new OwnerHandle(View)) == System.Windows.Forms.DialogResult.OK)
                    Import(dialog.SelectedPath);
            }
        }

        sealed class OwnerHandle : System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }

            public OwnerHandle(Window owner)
            {
                Handle = new WindowInteropHelper(owner).Handle;
            }
        }

        void Library()
        {
            try
            {
                var root = Safe.FixedPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "packages"));
                var menu = new ContextMenu();
                if (Directory.Exists(root))
                    foreach (var file in Directory.EnumerateFileSystemEntries(root).Where(n => Directory.Exists(n) || new[] { ".zip", ".7z" }.Contains(Path.GetExtension(n).ToLowerInvariant())).OrderBy(n => n).Take(100))
                    {
                        var item = new MenuItem
                        {
                            Header = Path.GetFileName(file).Replace("_", "__")
                        };
                        item.Click += (s, e) => Import(file);
                        menu.Items.Add(item);
                    }

                if (menu.Items.Count == 0)
                    menu.Items.Add(new MenuItem { Header = "将整合包放进程序旁的 packages 目录", IsEnabled = false });
                var more = new MenuItem
                {
                    Header = "选择电脑文件…    Ctrl+O"
                };
                more.Click += (s, e) => Open();
                menu.Items.Add(new Separator());
                menu.Items.Add(more);
                menu.PlacementTarget = Button("Library");
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                menu.IsOpen = true;
            }
            catch (Exception e)
            {
                Message("本地包库", Safe.MaskError(e));
            }
        }

        async void Simulate()
        {
            if (Busy || package == null || plan == null)
                return;
            var p = package;
            var files = p.Files.Where(x => x.Kind != Group.Protected).ToList();
            int done = 0;
            if (await Work(Operation.Verify, "复核源文件，模拟执行清单…", false, (log, ct) => p.Replay(files, (x, b) =>
            {
                if (++done % 16 == 0)
                    log(100 * done / files.Count, "重新核对源文件  " + done + " / " + files.Count);
            }, ct)))
                Status("电脑演练通过 · 未写卡", done + " 个文件与首次读取一致。来源可信度、硬件兼容性仍需自行核实。");
            else
            {
                plan = null;
                Paint();
            }
        }

        async void Apply()
        {
            if (section != Section.Home || !Button("Apply").IsEnabled || !CanWrite || plan == null)
                return;
            string versions = "";
            Version current, next;
            if (Version.TryParse(card.Version, out current) && Version.TryParse(package.Version, out next))
            {
                versions = "Atmosphère  " + current + " → " + next + "\n";
                if (next < current)
                    versions += "注意：目标版本较旧，未必支持现有系统，建议取消。\n";
            }

            await Authorize(plan, null, "确认换包", versions + "来自：" + package.Name + "\n" + plan.Summary() + "\n" + "暂存估算：" + Safe.Size(plan.Needed) + "。只使用你信任的包。");
        }

        async void Undo()
        {
            if (section != Section.Home || !CanUndo || !Button("Undo").IsEnabled)
                return;
            var target = card;
            var state = history;
            if (state.Pending != null)
            {
                await Authorize(null, state.Pending, "恢复中断", "将先核对中断记录和每个文件的实际状态。状态不符时不会强制覆盖。");
                return;
            }

            Plan revert = null;
            if (!await Work(Operation.Undo, "核对上次操作的备份与当前文件…", false, (log, ct) => revert = new Store(target, log, ct).UndoPlan()))
                return;
            if (target != card || stale || !CanWrite)
                return;
            if (!Review(revert, true))
                return;
            await Authorize(revert, null, "确认恢复上次", "将还原上一笔操作涉及的 " + revert.Changes + " 个文件。存档不会回滚。当前文件将留在新的回退区。");
        }

        async Task Authorize(Plan task, string pending, string title, string description)
        {
            if (!View.IsVisible || !CanAuthorize(task, pending))
                return;
            var destination = card;
            string drive = card.Root.Substring(0, 2);
            if (destination.IgnoringWarning) description = "已忽略卷告警：" + destination.WarningName + "。标记仍在，写入有风险。\n" + description;
            if (!Confirm(title, description, drive) || card != destination || !CanAuthorize(task, pending))
                return;
            string note = null;
            plan = null;
            bool ok = await Work(Operation.Write, "再次检查目标卷与文件指纹…", true, (log, ct) =>
            {
                Safe.FixedPath(AppDomain.CurrentDomain.BaseDirectory);
                note = new Store(destination, log, ct).Commit(task, drive, pending);
            });
            if (ok)
                Message("操作完成", note);
            Refresh();
        }
    }
}
