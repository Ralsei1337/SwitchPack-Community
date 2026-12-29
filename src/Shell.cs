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
[assembly: AssemblyInformationalVersion("3.0.0-rc.1")]
namespace SwitchPack
{
    partial class Shell
    {
        internal readonly Window View;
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
            "#F1F5FA",
            "#FFFFFF",
            "#F6F9FD",
            "#D8E1EF",
            "#152439",
            "#50637D",
            "#E6ECF5",
            "#155FCA",
            "#CC354F",
            "#E4EFFF",
            "#FDE8EC",
            "#895804",
            "#FFF2D9",
            "#087E60",
            "#DDF7EE"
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
        bool writing, day, stale, modal;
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

        void On(string name, Action action)
        {
            Button(name).Click += (s, e) => action();
        }

        [STAThread]
        public static void Main()
        {
            try
            {
                var app = new Application();
                app.DispatcherUnhandledException += (s, e) =>
                {
                    e.Handled = true;
                    MessageBox.Show(Safe.MaskError(e.Exception), "SwitchPack · 操作中止", MessageBoxButton.OK, MessageBoxImage.Warning);
                };
                var view = new Shell();
                view.View.Loaded += (s, e) => view.Refresh();
                app.Run(view.View);
            }
            catch (Exception e)
            {
                MessageBox.Show(Safe.MaskError(e), "SwitchPack 无法启动");
            }
        }

        internal Shell()
        {
            using (var data = Assembly.GetExecutingAssembly().GetManifestResourceStream("main"))
                View = (Window)XamlReader.Load(data);
            foreach (string k in keys)
                night[k] = ColorOf(k);
            Rect area = SystemParameters.WorkArea;
            View.MinHeight = Math.Min(View.MinHeight, area.Height);
            View.MinWidth = Math.Min(View.MinWidth, area.Width);
            View.Width = Math.Min(View.Width, area.Width);
            View.Height = Math.Min(View.Height, area.Height);
            On("Close", View.Close);
            On("Mini", () => View.WindowState = WindowState.Minimized);
            On("Maxi", () => View.WindowState = View.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
            View.StateChanged += (s, e) => Button("Maxi").Content = View.WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
            On("Help", Help);
            On("Theme", Toggle);
            On("Refresh", Refresh);
            On("Cards", Devices);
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
                e.Effects = !Busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            View.Drop += (s, e) =>
            {
                if (Busy)
                    return;
                string[] f = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (f != null && f.Length == 1)
                    Import(f[0]);
                else
                    Message("一次只能导入一套包", "请选一个 ZIP、7Z 或解压目录。");
            };
            View.PreviewKeyDown += (s, e) =>
            {
                if (Busy)
                    return;
                if (e.Key == Key.F5)
                    Refresh();
                else if (e.Key == Key.F1)
                    Help();
                else if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control)
                    Open();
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
            if (message == 0x219 && (wp.ToInt64() == 0x8000 || wp.ToInt64() == 0x8004))
            {
                stale = true;
                timer.Stop();
                timer.Start();
                if (!writing)
                {
                    Button("Apply").IsEnabled = false;
                    Button("Undo").IsEnabled = false;
                }
            }

            return IntPtr.Zero;
        }

        void Toggle()
        {
            day = !day;
            for (int i = 0; i < keys.Length; i++)
                View.Resources[keys[i]] = day ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(light[i])) : night[keys[i]];
            Button("Theme").Content = day ? "\uE708" : "\uE706";
            Paint();
        }

        void Meter()
        {
            double width = Get<Border>("Track").ActualWidth;
            var bar = Get<Border>("Fill");
            bar.Width = card != null && card.Capacity > 0 ? Math.Max(0, Math.Min(width, width * (1.0 - card.Space / (double)card.Capacity))) : 0;
            bar.Background = ColorOf(card != null && card.Space < 1024 * Safe.MiB ? "Gold" : "Blue");
        }

        void Status(string text, string hint)
        {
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

        bool CanWrite
        {
            get
            {
                return !Busy && !stale && inventory != null && card != null && card.Writable && history != null;
            }
        }

        void Paint()
        {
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
                else if (history == null || inventory == null)
                    DeviceInfo("未就绪", "Gold", "GoldBg", "设备或回退记录未就绪，当前不可写入。");
                else if (history.Pending != null)
                    DeviceInfo("操作中断", "Gold", "GoldBg", "请勿启动主机。先核对上次操作的中断记录，不要改动卡内回退目录。");
                else
                    DeviceInfo("已就绪", "Green", "GreenBg", "只更改预览中选定的文件。卡内回退不是独立备份，重要数据请另存电脑。");
            }

            Meter();
            Button("Cards").Content = cards.Count > 1 ? "切换设备  ›" : "设备详情  ›";
            Text("PackName", package == null ? "拖放压缩包或文件夹" : package.Name);
            Text("PackInfo", package == null ? "支持 ZIP、7Z 和解压目录" : "Atmosphère " + package.Version + "   /   " + package.Build);
            Text("BuildInfo", package == null ? "只使用你信任的包。程序不下载固件。" : package.Files.Count + " 个文件  ·  可识别内容 " + Safe.Size(package.Length) + "  ·  点击重新选包");
            Text("KeepTitle", strategy == "Custom" ? "自定义保留规则" : "保留优先");
            Text("KeepDesc", strategy == "Custom" ? "已调整分类规则，点击右上角查看或修改" : "更新核心，保留同名应用和配置，补齐缺失项");
            foreach (string k in new[]
            {
                "Keep",
                "Core",
                "Quiet"
            }

            )
            {
                bool selected = strategy == k || (k == "Keep" && strategy == "Custom");
                Button(k).Background = ColorOf(selected ? "BlueBg" : "Inner");
                Button(k).BorderBrush = ColorOf(selected ? "Blue" : "Line");
                Text(k + "Dot", selected ? "\uE73E" : "\uEA3A");
                Label(k + "Dot").Foreground = ColorOf(selected ? "Blue" : "Sub");
            }

            for (int i = 0; i < 5; i++)
                Text("M" + i, plan == null ? "—" : plan.Count((ActionKind)i).ToString("N0"));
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
            Button("Verify").IsEnabled = !Busy && package != null && plan != null;
            Button("Undo").Content = history != null && history.Pending != null ? "恢复中断" : "恢复上次";
            Button("Undo").IsEnabled = CanWrite && (history.Last != null || history.Pending != null);
            var go = Button("Apply");
            go.IsEnabled = CanWrite && plan != null && plan.Target == card && history.Pending == null && plan.Changes > 0 && Store.Enough(card.Space, plan);
            go.Content = writing ? "正在写入…" : card != null && !card.Writable ? "只读保护" : "开始换包";
            go.Background = go.IsEnabled ? new SolidColorBrush(Color.FromRgb(39, 116, 228)) : ColorOf("Soft");
            go.Foreground = go.IsEnabled ? Brushes.White : ColorOf("Sub");
            Button("Cancel").Visibility = Busy && !writing ? Visibility.Visible : Visibility.Collapsed;
            Get<ProgressBar>("Progress").Visibility = Busy ? Visibility.Visible : Visibility.Collapsed;
            Label("Hint").Visibility = Busy ? Visibility.Collapsed : Visibility.Visible;
        }

        void Guide()
        {
            if (card != null && history != null && history.Pending != null)
            {
                Status("检测到中断记录", "请先保护数据，确认介质安全后再恢复。");
                return;
            }

            if (package == null)
                Status("等待导入", "先选择电脑上的整合包。不会自动写卡。");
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

        async Task<bool> Work(string title, bool write, Action<Action<int, string>, CancellationToken> job)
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
                running.Dispose();
                running = null;
                writing = false;
                Paint();
                Guide();
            }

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

        async void Refresh()
        {
            if (Busy)
                return;
            stale = false;
            timer.Stop();
            var prev = card;
            card = null;
            inventory = null;
            history = null;
            plan = null;
            List<Medium> list = null;
            if (!await Work("只读查询设备状态…", false, (log, c) =>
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
            var target = card;
            inventory = null;
            history = null;
            plan = null;
            Inventory inv = null;
            History hist = null;
            if (target != null)
            {
                bool ok = await Work("统计应用和设置目录…", false, (log, c) =>
                {
                    inv = Inventory.Read(target);
                    hist = Store.Read(target);
                });
                if (ok)
                {
                    inventory = inv;
                    history = hist;
                }
            }

            await Replan();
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
            if (await Work("只读比对文件…", false, (log, c) =>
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
            package = null;
            plan = null;
            Package result = null;
            if (await Work("读取整合包，建立文件指纹…", false, (log, c) => result = Package.Load(path, log, c)))
            {
                package = result;
                await Replan();
            }
        }

        void Open()
        {
            var d = new OpenFileDialog
            {
                Filter = "整合包 (*.zip;*.7z)|*.zip;*.7z",
                CheckFileExists = true,
                Multiselect = false,
                Title = "选择可信的本地包"
            };
            if (d.ShowDialog(View) == true)
                Import(d.FileName);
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
                    card = new ReferenceFolder(picker.SelectedPath);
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
            if (await Work("复核源文件，模拟执行清单…", false, (log, ct) => p.Replay(files, (x, b) =>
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
            if (!Button("Apply").IsEnabled || !CanWrite || plan == null)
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
            if (!CanWrite || !Button("Undo").IsEnabled)
                return;
            var target = card;
            var state = history;
            if (state.Pending != null)
            {
                await Authorize(null, state.Pending, "恢复中断", "将先核对中断记录和每个文件的实际状态。状态不符时不会强制覆盖。");
                return;
            }

            Plan revert = null;
            if (!await Work("核对上次操作的备份与当前文件…", false, (log, ct) => revert = new Store(target, log, ct).UndoPlan()))
                return;
            if (target != card || stale || !CanWrite)
                return;
            if (!Review(revert, true))
                return;
            await Authorize(revert, null, "确认恢复上次", "将还原上一笔操作涉及的 " + revert.Changes + " 个文件。存档不会回滚。当前文件将留在新的回退区。");
        }

        async Task Authorize(Plan task, string pending, string title, string description)
        {
            if (!CanWrite || !View.IsVisible || card == null)
                return;
            var destination = card;
            string drive = card.Root.Substring(0, 2);
            if (!Confirm(title, description, drive) || stale || card != destination || !CanWrite)
                return;
            string note = null;
            plan = null;
            bool ok = await Work("再次检查目标卷与文件指纹…", true, (log, ct) =>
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
