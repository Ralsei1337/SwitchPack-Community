using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SwitchPack
{
    partial class Shell
    {
        enum Studio { Browse, Frame, Looks, Effects }
        Studio studio;
        ThemeLibrary library;
        readonly WallpaperEdit wallpaperFilter = new WallpaperEdit();
        readonly DispatcherTimer tones = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
        readonly List<Button> sparkColors = new List<Button>();
        Slider zoom, horizontal, vertical, brightness, saturation, density;
        Vector travel;
        Point dragAnchor;
        int originX, originY;
        ThemeDesign decodedDesign;
        BitmapSource decodedStill;
        BitmapSource Original
        {
            get
            {
                if (theme.Picture != null) return theme.Picture.Source;
                if (Design != decodedDesign)
                {
                    decodedDesign = Design;
                    decodedStill = decodedDesign.OpenStill();
                }
                return decodedStill;
            }
        }

        void SetLookBadge(string text, string fill, string ink)
        {
            var lookBadge = Label("LookBadge");
            if (lookBadge.Text == text) return;
            lookBadge.Text = text;
            lookBadge.SetResourceReference(TextBlock.BackgroundProperty, fill);
            lookBadge.SetResourceReference(TextBlock.ForegroundProperty, ink);
            System.Windows.Automation.AutomationProperties.SetItemStatus(Button("SaveTheme"), text);
        }

        void InitStudio()
        {
            foreach (Studio page in Enum.GetValues(typeof(Studio)))
            {
                var target = page;
                On(page + "Tab", () => OpenStudio(target));
            }
            var layout = Get<ComboBox>("WallLayout");
            layout.ItemsSource = new[] { "右侧展示", "左侧展示", "全幅铺满" };
            layout.SelectionChanged += (s, e) =>
            {
                if (syncing || Busy || layout.SelectedIndex < 0) return;
                theme.Showcase = layout.SelectedIndex != 2;
                theme.Left = layout.SelectedIndex == 1;
                DrawScenery();
                ThemeStatus();
            };
            var startup = Get<ComboBox>("StartupLook");
            startup.ItemsSource = new[] { "使用保存的外观", "随机一款内置壁纸", "随机一套收藏" };
            startup.SelectionChanged += (s, e) =>
            {
                if (syncing || Busy || startup.SelectedIndex < 0) return;
                theme.StartMode = startup.SelectedIndex;
                ThemeStatus();
            };
            On("AddLook", AddLook);
            On("ReadLook", () => PickLook(false));
            On("WriteLook", () => PickLook(true));
            On("ClearFrame", () => { theme.ResetFrame(); ApplyLook(); });
            On("FrameMode", () => {
                if (Busy) return;
                proofRequested = !proofRequested;
                RefreshFraming();
            });
            zoom = MakeRange("ZoomControl", "缩放", 50, 250, "%", v => { theme.Zoom = v; RefreshComposition(); });
            horizontal = MakeRange("HorizontalControl", "水平位置", -100, 100, "", v => { theme.PanX = v; RefreshComposition(); });
            vertical = MakeRange("VerticalControl", "垂直位置", -100, 100, "", v => { theme.PanY = v; RefreshComposition(); });
            brightness = MakeRange("LightControl", "亮度", 40, 160, "%", v => { theme.Brightness = v; DeferTone(); });
            saturation = MakeRange("ColorControl", "饱和度", 0, 200, "%", v => { theme.Saturation = v; DeferTone(); });
            density = MakeRange("DensityControl", "粒子密度", 20, 180, "%", v => { theme.Density = v; MotionLabel(); UpdateParticles(); });
            BindSwitch("Eco", value => { theme.Eco = value; UpdateBlur(); });
            for (int i = 0; i <= 6; ++i) AddSwatch(i, true);
            tones.Tick += (s, e) => { tones.Stop(); RefreshComposition(); };
            View.Closed += (s, e) => tones.Stop();
            var surface = Get<Rectangle>("EditorSurface");
            surface.MouseLeftButtonDown += (s, e) =>
            {
                if (Busy || Original == null) return;
                dragAnchor = e.GetPosition(surface);
                originX = theme.PanX;
                originY = theme.PanY;
                surface.CaptureMouse();
                e.Handled = true;
            };
            surface.MouseMove += (s, e) =>
            {
                if (!surface.IsMouseCaptured || Busy || e.LeftButton != MouseButtonState.Pressed) return;
                DragFrame(e.GetPosition(surface) - dragAnchor);
            };
            surface.MouseLeftButtonUp += (s, e) => { if (surface.IsMouseCaptured) surface.ReleaseMouseCapture(); };
            surface.MouseWheel += (s, e) =>
            {
                if (Busy || Original == null) return;
                zoom.Value += Math.Sign(e.Delta) * 5;
                e.Handled = true;
            };
            Get<Canvas>("SampleSparks").SizeChanged += (s, e) => UpdateParticles();
        }

        void OpenStudio(Studio target)
        {
            if (Busy) return;
            var before = studio;
            studio = target;
            PaintStudio();
            if (target == Studio.Looks) ListLooks();
            if (target == Studio.Frame || before == Studio.Frame) RefreshFraming();
            if (target != before)
            {
                SettleReveal(Get<Grid>(before + "Panel"));
                AlignStudio(true);
                Reveal(Get<Grid>(target + "Panel"), (int)target > (int)before ? 14 : -14, 0, 0, 220);
            }
            Get<ScrollViewer>("ThemeViewport").ScrollToTop();
            UpdateParticles();
        }

        void PaintStudio()
        {
            foreach (Studio page in Enum.GetValues(typeof(Studio)))
            {
                bool selected = page == studio;
                var tab = Button(page + "Tab");
                tab.Background = Brushes.Transparent;
                tab.Foreground = ColorOf(selected ? "Ink" : "Sub");
                tab.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
                Get<Grid>(page + "Panel").Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        void SyncEditor()
        {
            PaintStudio();
            var layout = Get<ComboBox>("WallLayout");
            layout.SelectedIndex = theme.Showcase ? (theme.Left ? 1 : 0) : 2;
            string help = Decorated ? "右侧展示：人物或壁纸在右，工具在左。左侧展示则相反。\n" +
                "全幅铺满：壁纸作为整页背景。窄窗只收起工坊侧栏，主页仍按所选方向展示。\nAlt + ↓ 展开，↑ / ↓ 选择，Enter 确认。" :
                "经典纯色不显示壁纸。选用或导入壁纸后即可切换布局。";
            layout.ToolTip = help;
            System.Windows.Automation.AutomationProperties.SetHelpText(layout, help);
            Get<ComboBox>("StartupLook").SelectedIndex = theme.StartMode;
            Get<ToggleButton>("Eco").IsChecked = theme.Eco;
            density.Value = theme.Density;
            zoom.Minimum = theme.Picture == null ? 50 : 100;
            zoom.Value = theme.Zoom;
            horizontal.Value = theme.PanX;
            vertical.Value = theme.PanY;
            brightness.Value = theme.Brightness;
            saturation.Value = theme.Saturation;
            bool canEdit = Original != null;
            Button("ClearFrame").IsEnabled = canEdit;
            var controls = Get<StackPanel>("FrameOptions");
            controls.IsEnabled = canEdit;
            controls.Opacity = canEdit ? 1 : .45;
            Get<Rectangle>("EditorSurface").Cursor = canEdit ? Cursors.SizeAll : Cursors.Arrow;
            Get<Ellipse>("SampleColor").Fill = ThemeDesign.Tint(Design.Glow, 1);
            MarkSwatches(sparkColors, theme.ParticleColor);
        }

        // Proofing is a viewing mode, not another wallpaper setting. The static
        // preview and the live hub share the same crop, canvas dimensions and side.
        bool proofRequested;
        void RefreshFraming()
        {
            var size = Get<Grid>("Stage").RenderSize;
            double lane = StationLane(size.Width);
            bool eligible = ShowingArt && lane > 0 && size.Height > 0;
            bool proof = proofRequested && eligible && studio == Studio.Frame && section == Section.Themes;
            var mode = Button("FrameMode");
            mode.IsEnabled = eligible;
            mode.Content = proof ? "返回工坊构图" : "主页取景";
            mode.Background = ColorOf(proof ? "Signal" : "Inner");
            mode.Foreground = ColorOf(proof ? "SignalInk" : "Ink");
            mode.ToolTip = eligible ? "在工坊构图和维护中枢静态取景间切换，不改变保存状态" : "选择左侧或右侧展示布局后可预览主页取景";
            var screen = Get<DockPanel>("FrameProof");
            screen.Visibility = proof ? Visibility.Visible : Visibility.Collapsed;
            if (proof)
            {
                var edge = Get<Grid>("ProofLane");
                edge.Width = lane;
                DockPanel.SetDock(edge, theme.Left ? Dock.Left : Dock.Right);
            }
            else Get<Rectangle>("ProofMap").Fill = Get<Rectangle>("ProofArt").Fill = null;
            RefreshCrop(size);
            if (studio == Studio.Frame)
                Text("FrameHint", proof ? (theme.Left ? "左侧展示" : "右侧展示") + "  /  主页静态取景 · 工具区为示意" + (Original == null ? "" : "，可拖动调整，滚轮缩放。") :
                    Original == null ? "选择带插画的主题或导入本地壁纸后即可编辑。" : theme.Showcase ?
                    "拖动调整位置，滚轮缩放。点「主页取景」核对人物在首页的位置。" : "全幅铺满 · 拖动构图，滚轮缩放。放大后可移动裁切范围。");
        }

        // Panning only changes the image and available travel, not the proof layout.
        void RefreshCrop(Size size)
        {
            travel = wallTravel;
            if (Get<DockPanel>("FrameProof").Visibility == Visibility.Visible)
            {
                var plate = ComposeStation(StationLane(size.Width), size.Height);
                Get<Rectangle>("ProofMap").Fill = plate.Back;
                Get<Rectangle>("ProofArt").Fill = plate.Front;
                travel = plate.Travel;
            }
            horizontal.IsEnabled = travel.X > .5;
            vertical.IsEnabled = travel.Y > .5;
        }

        void DragFrame(Vector delta)
        {
            if (syncing || Busy) return;
            // Commit both axes together. A diagonal mouse move needs one composition, not two.
            int x = theme.PanX, y = theme.PanY;
            syncing = true;
            try
            {
                if (travel.X > .5) horizontal.Value = Math.Round(originX + delta.X * 100 / travel.X);
                if (travel.Y > .5) vertical.Value = Math.Round(originY + delta.Y * 100 / travel.Y);
                theme.PanX = (int)horizontal.Value;
                theme.PanY = (int)vertical.Value;
            }
            finally { syncing = false; }
            if (theme.PanX == x && theme.PanY == y) return;
            RefreshComposition();
            ThemeStatus();
        }

        void DeferTone()
        {
            // Coalesce slider events so that a large photograph is not reprocessed for each mouse pixel.
            tones.Stop();
            tones.Start();
        }

        void ListLooks()
        {
            var rows = Get<StackPanel>("LookRows");
            rows.Children.Clear();
            try
            {
                var names = library.Names();
                Text("LookCount", "本地收藏   " + names.Count + " / " + ThemeLibrary.Limit);
                Button("AddLook").IsEnabled = names.Count < ThemeLibrary.Limit;
                if (names.Count == 0)
                {
                    var empty = Paragraph("还没有收藏的主题。\n调好喜欢的壁纸和动效后，点「收藏当前」。");
                    empty.Margin = new Thickness(10, 36, 10, 0);
                    empty.TextAlignment = TextAlignment.Center;
                    rows.Children.Add(empty);
                }
                foreach (string name in names)
                {
                    string item = name;
                    var line = new DockPanel { Margin = new Thickness(0, 2, 0, 2), Height = 56 };
                    int style = library.PosterId(item);
                    var poster = style < 0 ? null : designs[style];
                    var cover = new Border { Width = 48, Height = 46, CornerRadius = new CornerRadius(7),
                        Margin = new Thickness(3, 0, 4, 0), Background = poster == null ? ColorOf("RedBg") : poster.Poster() };
                    if (style == ThemeProfile.Custom || style < 0)
                        cover.Child = new TextBlock { Text = style < 0 ? "!" : "\uEB9F", Foreground = Brushes.White,
                            FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center };
                    line.Children.Add(cover);
                    foreach (string op in new[] { "删除", "更新", "预览" })
                    {
                        string action = op;
                        var button = new Button { Content = op, Style = (Style)View.Resources["clear"] };
                        button.SetResourceReference(ButtonBase.ForegroundProperty, op == "预览" ? "Blue" : op == "删除" ? "Red" : "Sub");
                        System.Windows.Automation.AutomationProperties.SetName(button, op + " " + name);
                        button.Click += (s, e) => ManageLook(item, action);
                        DockPanel.SetDock(button, Dock.Right);
                        line.Children.Add(button);
                    }
                    var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 3, 0) };
                    info.Children.Add(new TextBlock { Text = item, ToolTip = item, FontWeight = FontWeights.SemiBold,
                        TextTrimming = TextTrimming.CharacterEllipsis });
                    info.Children.Add(new TextBlock { Text = poster == null ? "不可用" : poster.Title, Style = (Style)View.Resources["muted"],
                        FontSize = 12, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
                    line.Children.Add(info);
                    rows.Children.Add(line);
                }
            }
            catch (Exception) { Button("AddLook").IsEnabled = false; Text("LookCount", "无法读取本地收藏"); }
        }

        void AddLook()
        {
            if (Busy) return;
            var panel = new StackPanel();
            var input = Field();
            input.MaxLength = 24;
            input.Text = Design.Title + (theme.Light ? " 浅色" : " 深色");
            panel.Children.Add(Paragraph("给这套外观起个名字。可用文字、数字、空格、短横线和下划线。"));
            input.Margin = new Thickness(0, 14, 0, 12);
            panel.Children.Add(input);
            panel.Children.Add(Paragraph("仅保存到本机收藏。自定义壁纸会包含完整图片副本。"));
            if (!Dialog("收藏当前主题", panel, "收藏", 520, 365, label: "SAVE THEME")) return;
            try
            {
                library.Store(input.Text.Trim(), theme, false);
                ListLooks();
                Status("已添加到我的主题", "收藏不会自动改动启动设置。点「保存主题」可记住当前外观。");
            }
            catch (Exception e) { LookFailure(e); }
        }

        void ManageLook(string name, string action)
        {
            if (Busy) return;
            try
            {
                if (action == "预览") { PreviewLook(library.Open(name)); return; }
                bool update = action == "更新";
                if (!Dialog(action + "收藏", Paragraph((update ? "用当前预览覆盖" : "从本机主题库删除") + "「" + name + "」？此操作无法撤销，不影响已保存的启动外观。"), action, 480, 312)) return;
                if (update) library.Store(name, theme, true);
                else library.Remove(name);
                ListLooks();
                Status("已" + action + "收藏", "原始壁纸文件和当前预览不会改变。");
            }
            catch (Exception e) { LookFailure(e); }
        }

        void PreviewLook(ThemeProfile draft)
        {
            var previous = theme;
            draft.StartMode = previous.StartMode;
            theme = draft;
            try { ApplyLook(); }
            catch
            {
                theme = previous;
                ApplyLook();
                throw;
            }
        }

        void ImportLook(string path)
        {
            if (Busy) return;
            try
            {
                PreviewLook(ThemeLibrary.Import(path));
                OpenStudio(Studio.Looks);
                Status("已导入预览", "点「收藏当前」保存为一套收藏，或点「保存主题」设为启动外观。");
            }
            catch (Exception e) { LookFailure(e); }
        }

        void PickLook(bool export)
        {
            if (Busy) return;
            if (export && theme.Picture != null && !Dialog("导出自定义主题", Paragraph("主题包包含整张重编码的壁纸，包括画面以外的区域，不是裁剪后的局部。请确认图片中没有隐私信息，且你有权分享。"), "继续导出", 510, 320)) return;
            const string type = "SwitchPack 主题|*.sptheme";
            FileDialog picker = export ? (FileDialog)new SaveFileDialog { Title = "另存当前主题", FileName = "星海.sptheme",
                Filter = type, DefaultExt = ThemeLibrary.Extension, OverwritePrompt = false } :
                new OpenFileDialog { Title = "导入主题预览", Filter = type, CheckFileExists = true };
            modal = true;
            try
            {
                if (picker.ShowDialog(View) != true) return;
                if (!export) { ImportLook(picker.FileName); return; }
                ThemeLibrary.Export(picker.FileName, theme);
                Status("已导出主题包", theme.Picture == null ? "仅保存配色与外观参数，不附带内置角色图片。" : "文件包含一份未加密的自定义壁纸。请妥善保管。");
            }
            catch (Exception e) { LookFailure(e); }
            finally { modal = false; }
        }

        void LookFailure(Exception e)
        {
            Status("未完成主题操作", e is InvalidDataException ? e.Message : "请检查本地文件及目录权限。导出时请使用未占用的新文件名。");
        }
    }
}
