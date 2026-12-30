using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace SwitchPack
{
    partial class Shell
    {
        readonly ThemeDesign[] designs = ThemeDesign.Collection();
        readonly List<Slider> ranges = new List<Slider>();
        readonly List<Border> selections = new List<Border>();
        readonly Geometry posterCorners = Geometry.Parse("M0,2 V0 H2 M22,0 H24 V2 M24,22 V24 H22 M2,24 H0 V22");
        readonly List<int> catalog = new List<int>();
        const int DeckSize = 6;
        int posterPage = -1, posterStyle = -1;
        int PageCount { get { return (catalog.Count + DeckSize - 1) / DeckSize; } }
        readonly List<Button> accents = new List<Button>();
        ThemeProfile theme, savedTheme;
        string themeFolder;
        bool syncing, badProfile, hasSavedTheme;
        ThemeDesign Design { get { return theme.Picture == null ? designs[theme.Style] : theme.Picture.Palette; } }
        bool Decorated { get { return theme != null && theme.Style != ThemeProfile.Classic; } }
        bool ShowingArt { get { return Decorated && theme.Showcase; } }
        bool CanAnimate { get { return theme.Motion && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast; } }

        ThemeProfile InitialTheme()
        {
            int style = designs[2].Installed ? 2 : 0;
            if (catalog.Contains(ThemeProfile.FirstOperator)) style = ThemeProfile.FirstOperator;
            if (SystemParameters.HighContrast) style = 0;
            return new ThemeProfile { Style = style, Light = !SystemParameters.HighContrast, Left = true,
                Opacity = style == ThemeProfile.FirstOperator ? 100 : 96, Glass = 94, Particles = 0 };
        }

        void InitThemes(string preferencesRoot)
        {
            // Preview supplies its own synthetic path. Never fall back from an unavailable profile to the working directory.
            if (!String.IsNullOrWhiteSpace(preferencesRoot)) themeFolder = System.IO.Path.Combine(preferencesRoot, "SwitchPack");
            for (int i = ThemeProfile.FirstOperator; i <= ThemeProfile.LastOperator; ++i)
                if (designs[i].Installed) catalog.Add(i);
            for (int i = 1; i < ThemeProfile.Custom; ++i) catalog.Add(i);
            savedTheme = themeFolder == null ? InitialTheme() : ThemeProfile.Load(themeFolder, InitialTheme(), out badProfile, out hasSavedTheme);
            library = new ThemeLibrary(themeFolder);
            theme = library.AtStartup(savedTheme, new Random(), catalog);
            var stage = Get<Grid>("Stage");
            stage.SizeChanged += (s, e) => DrawScenery();
            InitKinetics();
            On("Palette", () => Navigate(Section.Themes));
            On("PreviousCover", () => StepCover(-1));
            On("NextCover", () => StepCover(1));
            On("RelayToggle", ToggleRelay);
            On("Classic", () => SelectDesign(ThemeProfile.Classic));
            On("LightMode", Toggle);
            On("SaveTheme", SaveLook);
            On("RevertTheme", () => { theme = savedTheme.Copy(); posterPage = -1; ApplyLook(); });
            On("ResetTheme", () => { theme = InitialTheme(); posterPage = -1; ApplyLook(); });
            On("ThemeInfo", ThemeInfo);
            On("ViewWall", PreviewWallpaper);
            On("ImportWall", ChooseWallpaper);
            InitStudio();
            BindSwitch("Motion", value => theme.Motion = value);
            var particles = Get<ComboBox>("ParticleKind");
            particles.ItemsSource = EffectNames;
            particles.SelectionChanged += (s, e) =>
            {
                if (syncing || Busy || particles.SelectedIndex < 0) return;
                theme.Particles = particles.SelectedIndex;
                UpdateMotion();
                ThemeStatus();
            };
            AddRange("壁纸浓度", 0, 100, "%", value => { theme.Opacity = value; RefreshComposition(); });
            AddRange("面板不透明度", 55, 100, "%", value => { theme.Glass = value; PlateColor(); });
            AddRange("毛玻璃模糊", 0, 30, " px", value => { theme.Blur = value; UpdateBlur(); });
            AddRange("动效速度", 50, 150, "%", value => { theme.Speed = value; UpdateAmbient(); UpdateParticles(); }, true);
            On("FindPoster", () => {
                int index = catalog.IndexOf(theme.Style);
                if (index < 0 || Busy) return;
                int page = index / DeckSize;
                ShowDeck(page, Math.Sign(page - posterPage));
                ((Button)Get<UniformGrid>("Posters").Children[index]).Focus();
            });
            On("PrevDeck", () => ShowDeck(posterPage - 1, -1));
            On("NextDeck", () => ShowDeck(posterPage + 1, 1));
            foreach (int id in catalog)
            {
                AddPoster(id);
                Get<UniformGrid>("CoverTicks").Children.Add(new Border { Margin = new Thickness(0, 0, 3, 0) });
            }
            for (int i = 0; i <= 6; ++i) AddSwatch(i);
            ApplyLook();
        }

        void BindSwitch(string id, Action<bool> set)
        {
            var toggle = Get<ToggleButton>(id);
            toggle.Click += (s, e) =>
            {
                if (Busy) return;
                set(toggle.IsChecked == true);
                UpdateMotion();
                ThemeStatus();
            };
        }

        void AddRange(string text, int min, int max, string unit, Action<int> set, bool tempo = false)
        {
            ranges.Add(MakeRange(tempo ? "Tempo" : "Sliders", text, min, max, unit, set, tempo));
        }

        Slider MakeRange(string host, string text, int min, int max, string unit, Action<int> set, bool tempo = false)
        {
            var list = Get<StackPanel>(host);
            var line = new DockPanel { Margin = new Thickness(0, 9, 0, 0) };
            var number = new TextBlock { Width = 56, FontSize = 13, FontFamily = WideFace, FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center };
            number.SetValue(System.Windows.Documents.Typography.NumeralAlignmentProperty, FontNumeralAlignment.Tabular);
            number.SetResourceReference(TextBlock.BackgroundProperty, "Inner");
            number.SetResourceReference(TextBlock.ForegroundProperty, "Blue");
            DockPanel.SetDock(number, Dock.Right);
            line.Children.Add(number);
            line.Children.Add(new TextBlock { Text = text, FontSize = 13 });
            list.Children.Add(line);
            var range = new Slider { Minimum = min, Maximum = max, TickFrequency = tempo ? 5 : 1, SmallChange = tempo ? 5 : 1,
                AutoToolTipPlacement = AutoToolTipPlacement.TopLeft, AutoToolTipPrecision = 0 };
            System.Windows.Automation.AutomationProperties.SetName(range, text);
            // Pan starts at zero, not at its minimum. Syncing an unchanged zero raises no ValueChanged.
            number.Text = (int)Math.Round(range.Value) + unit;
            number.ToolTip = text + "  /  " + min + " – " + max + unit;
            range.IsKeyboardFocusWithinChanged += (s, e) =>
            {
                number.SetResourceReference(TextBlock.BackgroundProperty, range.IsKeyboardFocusWithin ? "Primary" : "Inner");
                number.SetResourceReference(TextBlock.ForegroundProperty, range.IsKeyboardFocusWithin ? "SignalInk" : "Blue");
            };
            range.ValueChanged += (s, e) =>
            {
                int value = (int)Math.Round(e.NewValue);
                number.Text = value + unit;
                if (syncing || Busy || value == (int)Math.Round(e.OldValue)) return;
                set(value);
                ThemeStatus();
            };
            list.Children.Add(range);
            return range;
        }

        void ShowDeck(int page, int direction)
        {
            if (Busy && direction != 0) return;
            posterPage = (page + PageCount) % PageCount;
            int first = posterPage * DeckSize, last = Math.Min(first + DeckSize, catalog.Count);
            Get<DockPanel>("DeckBar").Visibility = PageCount > 1 ? Visibility.Visible : Visibility.Collapsed;
            Text("DeckTitle", designs[catalog[first]].IsOperator ? "终末地  /  干员档案" : "精选主题");
            Text("DeckRange", (first + 1).ToString("00") + " — " + last.ToString("00"));
            Text("DeckNumber", (posterPage + 1).ToString("00") + " / " + PageCount.ToString("00"));
            var grid = Get<UniformGrid>("Posters");
            for (int i = 0; i < catalog.Count; ++i)
            {
                var tile = (Button)grid.Children[i];
                bool visible = i >= first && i < last;
                if (!visible && tile.Visibility == Visibility.Visible)
                {
                    var old = (PosterFace)tile.Content;
                    SettleReveal(old.Title); SettleReveal(old.Number); SettleReveal(selections[i]);
                }
                tile.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (direction != 0 && tile.Visibility == Visibility.Visible && Live && !Economy)
                {
                    // Only the identifier enters; the static portrait and its hit box stay fixed.
                    var skin = (PosterFace)tile.Content;
                    Reveal(skin.Title, direction * 14, 0, (i - first) * 35, 251);
                    Reveal(skin.Number, 0, -10, (i - first) * 35, 232);
                }
            }
            if (direction != 0) Reveal(Label("DeckNumber"), direction * 9, 0, 0, 205);
            UpdateLocator();
        }

        void UpdateLocator()
        {
            var find = Button("FindPoster");
            int slot = catalog.IndexOf(theme.Style);
            find.Visibility = slot >= 0 && slot / DeckSize != posterPage ? Visibility.Visible : Visibility.Collapsed;
            if (slot < 0) return;
            find.Content = "定位  " + (slot + 1).ToString("00");
            find.ToolTip = "返回「" + Design.Title + "」所在页，不改变当前外观";
        }

        // Keep press feedback independent of the stationary image and the button hit target.
        sealed class PosterFace : Grid
        {
            internal readonly Grid Labels = new Grid { RenderTransformOrigin = new Point(.5, .5) };
            internal TextBlock Title, Number;
        }

        void AddPoster(int index)
        {
            var design = designs[index];
            var face = new PosterFace { Background = Brushes.Transparent, ClipToBounds = true };
            var frame = new Border { Background = design.Poster(), CornerRadius = new CornerRadius(2), ClipToBounds = true };
            frame.Child = new Border { Background = new LinearGradientBrush(Color.FromArgb(0, 15, 15, 15),
                Color.FromArgb(249, 15, 15, 15), 90), Height = 64, VerticalAlignment = VerticalAlignment.Bottom };
            frame.SizeChanged += (s, e) => frame.Clip = new RectangleGeometry(new Rect(e.NewSize), 2, 2);
            face.Children.Add(frame);
            var label = new TextBlock { Text = design.Title, FontSize = 14, FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(3, 0, 3, 10), TextTrimming = TextTrimming.CharacterEllipsis };
            face.Title = label;
            face.Labels.Children.Add(label);
            var serial = new TextBlock { Text = (catalog.IndexOf(index) + 1).ToString("00"), FontFamily = WideFace,
                FontSize = 13, Foreground = Brushes.White, FontWeight = FontWeights.Bold, Padding = new Thickness(7, 3, 7, 3),
                Background = ThemeDesign.Tint(ThemeDesign.Hex("141414"), .86), HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top };
            face.Number = serial;
            face.Labels.Children.Add(serial);
            var mark = new Border { Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(7), CornerRadius = new CornerRadius(2), Child = new TextBlock { Text = "\uE73E", Foreground = ColorOf("SignalInk"),
                FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center } };
            mark.SetResourceReference(Border.BackgroundProperty, "Primary");
            face.Labels.Children.Add(mark);
            face.Children.Add(face.Labels);
            // Only the tick moves on selection. The registration marks stay pinned to the image.
            var corners = new System.Windows.Shapes.Path { Data = posterCorners, Stretch = Stretch.Fill, IsHitTestVisible = false,
                Stroke = ColorOf("Signal"), StrokeThickness = 2, SnapsToDevicePixels = true };
            corners.SetBinding(UIElement.VisibilityProperty, new Binding("Visibility") { Source = mark });
            face.Children.Add(corners);
            selections.Add(mark);
            var button = new Button { Content = face, Padding = new Thickness(2), Height = Double.NaN, Margin = new Thickness(4),
                Background = Brushes.Transparent, BorderThickness = new Thickness(2), HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch, ToolTip = design.Title + "  ·  " + design.Palette, Tag = "poster" };
            System.Windows.Automation.AutomationProperties.SetName(button, design.Title);
            button.Click += (s, e) => SelectDesign(index);
            Get<UniformGrid>("Posters").Children.Add(button);
        }

        void MarkSwatches(List<Button> colors, int active)
        {
            for (int i = 0; i < colors.Count; ++i)
            {
                var button = colors[i];
                bool selected = i == active;
                ((Grid)button.Content).Children[0].Visibility = selected ? Visibility.Visible : Visibility.Hidden;
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, selected ? "已选中" : "");
            }
        }

        void AddSwatch(int index, bool spark = false)
        {
            var dot = new Ellipse { Width = 21, Height = 21 };
            if (index == 0)
            {
                var gradient = new LinearGradientBrush(designs[1].Accent, designs[3].Glow, 52);
                gradient.GradientStops.Add(new GradientStop(designs[5].Accent, .44));
                dot.Fill = gradient;
            }
            else dot.Fill = ThemeDesign.Tint(designs[index].Accent, 1);
            string title = index == 0 ? "强调色跟随壁纸" : "强调色 · " + designs[index].Palette;
            if (spark) title = index == 0 ? "粒子原色" : "粒子 · " + designs[index].Palette;
            var ring = new Ellipse { Width = 29, Height = 29, StrokeThickness = 2, IsHitTestVisible = false };
            ring.SetResourceReference(Shape.StrokeProperty, "Ink");
            var button = new Button { Content = new Grid { Children = { ring, dot } }, Width = 32, Height = 32, Padding = new Thickness(0),
                Tag = "pill", Background = Brushes.Transparent, BorderThickness = new Thickness(0), ToolTip = title };
            System.Windows.Automation.AutomationProperties.SetName(button, title);
            button.Click += (s, e) =>
            {
                if (Busy || (spark ? theme.ParticleColor : theme.Accent) == index) return;
                if (spark)
                {
                    theme.ParticleColor = index;
                    MarkSwatches(sparkColors, index);
                    UpdateParticles();
                }
                else
                {
                    theme.Accent = index;
                    ApplyPalette();
                }
                ThemeStatus();
                if (Live && !Economy)
                {
                    var scale = dot.RenderTransform as ScaleTransform;
                    if (scale == null || scale.IsFrozen) dot.RenderTransform = scale = new ScaleTransform();
                    dot.RenderTransformOrigin = new Point(.5, .5);
                    Tween(scale, ScaleTransform.ScaleXProperty, .72, 1, 175, Decel);
                    Tween(scale, ScaleTransform.ScaleYProperty, .72, 1, 175, Decel);
                }
            };
            Get<UniformGrid>(spark ? "ParticleColors" : "Swatches").Children.Add(button);
            (spark ? sparkColors : accents).Add(button);
        }

        void StepCover(int delta)
        {
            if (section != Section.Maintenance || Busy || Switching || theme.Picture != null || TargetBlocked) return;
            int current = catalog.IndexOf(theme.Style);
            if (current < 0 && delta < 0) current = 0;
            SelectDesign(catalog[(current + delta + catalog.Count) % catalog.Count]);
            IndexCover(delta);
            if (!theme.SameAs(savedTheme)) Status("外观预览  ·  " + Design.Title, "仅本次预览。进入主题工坊可保存或撤销；本页不执行换包。");
            else Guide();
        }

        void SelectDesign(int index)
        {
            if (Busy) return;
            if (theme.Style == index) return; // Press feedback is independent of reapplying a theme.
            theme.Choose(index);
            ApplyLook();
            if (section != Section.Themes || !Live || Economy) return;
            int slot = catalog.IndexOf(index);
            if (slot >= 0) Reveal(selections[slot], 0, -10, 0, 200);
            // Only wipe the noninteractive preview lane, never the controls, the
            // source image or a full-bleed background behind text.
            if (!ShowingArt || Get<Grid>("Gallery").Width <= 0 || TargetBlocked) return;
            var veil = Get<Border>("WallVeil");
            veil.RenderTransformOrigin = new Point(theme.Left ? 0 : 1, 0);
            ((Border)veil.Child).HorizontalAlignment = theme.Left ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            var wipe = (ScaleTransform)veil.RenderTransform;
            if (wipe.IsFrozen) veil.RenderTransform = wipe = wipe.Clone();
            Tween(wipe, ScaleTransform.ScaleXProperty, 1, 0, 225, Decel);
        }

        void ChooseWallpaper()
        {
            var picker = new OpenFileDialog { Title = "选择本地静态壁纸", Filter = "PNG / JPG 图片|*.png;*.jpg;*.jpeg", CheckFileExists = true };
            modal = true;
            try { if (picker.ShowDialog(View) == true) ImportWallpaper(picker.FileName); }
            finally { modal = false; }
        }

        void PreviewWallpaper() { PresentDialog(WallpaperDialog()); }

        Window WallpaperDialog()
        {
            DrawScenery();
            var stage = Get<Grid>("Stage");
            var frame = new Rectangle { Width = stage.ActualWidth, Height = stage.ActualHeight, Fill = Get<Rectangle>("Sky").Fill };
            RenderOptions.SetBitmapScalingMode(frame, BitmapScalingMode.HighQuality);
            var composition = new Viewbox { Child = frame };
            var page = new DockPanel();
            var canvas = new Grid { Background = ColorOf("Inner"), ClipToBounds = true };
            canvas.Children.Add(composition);
            var source = Original;
            var d = BuildDialog("壁纸预览  ·  " + Design.Title, page, null, 940, 670, label: "WALLPAPER");
            if (source != null)
            {
                // Use the same unfiltered, full-resolution buffer in both modes. Never sample the card or the blur cache.
                var full = new Image { Source = source, Stretch = Stretch.Uniform, Visibility = Visibility.Collapsed };
                var pixels = new Image { Source = source, Stretch = Stretch.Fill, SnapsToDevicePixels = true,
                    Cursor = System.Windows.Input.Cursors.Hand };
                RenderOptions.SetBitmapScalingMode(full, BitmapScalingMode.HighQuality);
                RenderOptions.SetBitmapScalingMode(pixels, BitmapScalingMode.NearestNeighbor);
                var viewer = new ScrollViewer { Content = pixels, CanContentScroll = false, Visibility = Visibility.Collapsed,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                canvas.Children.Add(full);
                canvas.Children.Add(viewer);
                var bar = new WrapPanel { Margin = new Thickness(-9, 0, 0, 12) };
                var buttons = new[] { ActionButton("预览构图", false), ActionButton("查看原图", false), ActionButton("1:1 像素", false) };
                buttons[2].ToolTip = "按当前屏幕像素显示，按住鼠标左键拖动查看细节";
                Action<DpiScale> native = scale => {
                    pixels.Width = source.PixelWidth / scale.DpiScaleX;
                    pixels.Height = source.PixelHeight / scale.DpiScaleY;
                };
                d.DpiChanged += (s, e) => native(e.NewDpi);
                double x = Design.IsOperator ? Design.FaceX : .5, y = Design.IsOperator ? Design.FaceY : .5;
                Action<int> select = mode => {
                    for (int i = 0; i < buttons.Length; i++)
                    {
                        buttons[i].Background = ColorOf(mode == i ? "Signal" : "Card");
                        buttons[i].Foreground = ColorOf(mode == i ? "SignalInk" : "Ink");
                    }
                    composition.Visibility = mode == 0 ? Visibility.Visible : Visibility.Collapsed;
                    full.Visibility = mode == 1 ? Visibility.Visible : Visibility.Collapsed;
                    viewer.Visibility = mode == 2 ? Visibility.Visible : Visibility.Collapsed;
                    if (mode != 2) return;
                    native(VisualTreeHelper.GetDpi(viewer));
                    viewer.UpdateLayout();
                    viewer.ScrollToHorizontalOffset(pixels.Width * x - viewer.ViewportWidth / 2);
                    viewer.ScrollToVerticalOffset(pixels.Height * y - viewer.ViewportHeight / 2);
                };
                Point origin = new Point();
                pixels.MouseLeftButtonDown += (s, e) => {
                    var point = e.GetPosition(viewer);
                    origin = new Point(point.X + viewer.HorizontalOffset, point.Y + viewer.VerticalOffset);
                    e.Handled = pixels.CaptureMouse();
                };
                pixels.MouseMove += (s, e) => {
                    if (!pixels.IsMouseCaptured) return;
                    var offset = origin - e.GetPosition(viewer);
                    viewer.ScrollToHorizontalOffset(offset.X);
                    viewer.ScrollToVerticalOffset(offset.Y);
                };
                pixels.MouseLeftButtonUp += (s, e) => pixels.ReleaseMouseCapture();
                for (int i = 0; i < buttons.Length; ++i)
                {
                    int index = i;
                    buttons[i].Click += (s,e) => select(index);
                    bar.Children.Add(buttons[i]);
                }
                bar.Children.Add(new TextBlock { Text = source.PixelWidth + " × " + source.PixelHeight + "   PX",
                    FontFamily = WideFace, FontSize = 14, Foreground = ColorOf("Sub"), Margin = new Thickness(16, 5, 0, 5),
                    VerticalAlignment = VerticalAlignment.Center });
                Top(page, bar);
                select(0);
            }
            page.Children.Add(canvas);
            return d;
        }

        void ImportWallpaper(string file)
        {
            if (Busy) return;
            try
            {
                var image = WallpaperImage.Open(file, true);
                var draft = theme.Copy();
                draft.Choose(ThemeProfile.Custom, image);
                PreviewLook(draft);
                OpenStudio(Studio.Frame);
            }
            catch (Exception e)
            {
                Status("无法导入，已保留原主题", e is InvalidDataException ? e.Message : "请检查是否为可读取的本地 PNG 或 JPG。");
            }
        }

        void Toggle()
        {
            if (Busy) return;
            theme.Light = !theme.Light;
            ApplyLook();
            Ignite();
        }

        void SaveLook()
        {
            if (Busy) return;
            try
            {
                Safe.Need(themeFolder != null, "找不到本地应用数据目录。");
                theme.Save(themeFolder);
                savedTheme = theme.Copy();
                badProfile = false;
                hasSavedTheme = true;
                ThemeStatus();
            }
            catch (Exception)
            {
                Status("未能保存，当前预览仍然有效", "请检查本机应用数据目录的权限和剩余空间。原设置未被覆盖。");
            }
        }

        void ThemeStatus()
        {
            bool unsaved = !theme.SameAs(savedTheme);
            Button("RevertTheme").IsEnabled = unsaved;
            Text("CollectionHint", Design.Title + "   /   " + (theme.Light ? "浅色" : "深色"));
            // Keep the save state visible even when a collection or export message occupies the footer.
            if (unsaved) SetLookBadge("预览 · 未保存", "Primary", "SignalInk");
            else if (badProfile) SetLookBadge("读取失败", "RedBg", "Red");
            else if (!hasSavedTheme) SetLookBadge("默认外观", "Soft", "Sub");
            else SetLookBadge("已保存", "GreenBg", "Green");
            if (section != Section.Themes || Busy) return;
            string startup = theme.StartMode == 1 ? "下次启动随机选用内置壁纸。" : theme.StartMode == 2 ?
                "下次启动随机选用收藏，收藏不可用时使用保存的外观。" : "下次启动使用保存的外观。";
            Button("SaveTheme").ToolTip = "将外观和启动方式保存到本机。" + startup;
            if (badProfile && !unsaved) Status("已使用经典外观", "本机主题文件损坏或不可用。选好外观后可以重新保存。");
            else if (unsaved) Status("正在预览  ·  尚未保存", theme.StartMode == 0 ?
                "点「保存主题」记住当前外观，或点「撤销预览」还原。" : "保存后，" + startup);
            else if (!hasSavedTheme) Status("默认外观  ·  " + Design.Title, "调整后可即时预览，点击「保存主题」保存在本机。");
            else Status("主题已保存  ·  " + Design.Title, startup + "仅保存在本机，不改动 SD 卡。");
        }

        void ThemeInfo()
        {
            Message("壁纸与署名", "插画仅供本地非商业欣赏，不属于程序的 MIT 许可。未安装插画时显示独立配色。\n\n" +
                "终末地：干员插画 © 鹰角网络及相关权利人，仅限本机。陈千语分层动画另用本机提供的素材。静态原图来源和尺寸见 themes/operators/CREDITS.md。\n" +
                "AI 娘：ZipZipPipe，DeepSeek 原设上善无形；AI 梗图站整理，CC BY-NC-SA 4.0。\n" +
                "初音未来：© Crypton Future Media, Inc. 2007，绘制 KEI，CC BY-NC 3.0。\n" +
                "洛天依：© Vsinger，V4 形象设计 TID。非官方同人主题，不代表任何授权或背书。\n\n" +
                "详见 docs/Themes.md 和本机 themes/CREDITS.md。只导入你有权使用的本地静态图片。");
        }

        // A swatch changes two resource keys, not the wallpaper or the active animation clocks.
        bool? paletteDay;
        void ApplyPalette()
        {
            // The hub uses fixed local brushes. Drop only that static tree on palette changes.
            stationFocus = null;
            stationPage = null;
            stationField = null;
            bool day = theme.Light, colored = Decorated || theme.Accent != 0;
            for (int i = 0; i < keys.Length; i++)
            {
                bool secondary = keys[i] == "Blue" || keys[i] == "BlueBg";
                if (secondary ? colored : paletteDay == day) continue;
                View.Resources[keys[i]] = day ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(light[i])) : night[keys[i]];
            }
            paletteDay = day;
            // Accent is secondary: warning colours and signal/ink pairs never sample a wallpaper.
            var accent = theme.Accent == 0 ? Design : designs[theme.Accent];
            if (colored)
            {
                var baseColor = day ? Colors.White : ThemeDesign.Hex("1D1D1D");
                var accentInk = day ? ThemeDesign.Mix(accent.Deep, Colors.Black, .25) : ThemeDesign.Mix(accent.Accent, Colors.White, .38);
                if (theme.Picture == null && theme.Accent == 0) accentInk = ThemeDesign.Mix(accentInk, ((SolidColorBrush)ColorOf("Ink")).Color, .68);
                View.Resources["Blue"] = ThemeDesign.Tint(accentInk, 1);
                View.Resources["BlueBg"] = ThemeDesign.Tint(ThemeDesign.Mix(baseColor, accent.Glow, day ? .13 : .20), 1);
            }
            MarkSwatches(accents, theme.Accent);
            Button("Classic").BorderBrush = !Decorated ? ColorOf("Blue") : ColorOf("Line");
            Button("ImportWall").BorderBrush = theme.Picture != null ? ColorOf("Blue") : ColorOf("Line");
            Text("SampleLabel", (theme.Picture == null ? "主题配色" : "壁纸取色") + "   #" + Design.Glow.ToString().Substring(3) +
                (theme.Accent == 0 ? "   ·   跟随壁纸" : "   ·   固定强调色"));
        }

        void ApplyLook()
        {
            ApplyPalette();
            if (stationPlate != null && stationPlate.Design != Design) stationPlate = null;
            bool day = theme.Light;
            PlateColor();
            Button("Theme").Content = day ? "\uE708" : "\uE706";
            Button("LightMode").Content = day ? "切到深色" : "切到浅色";
            var posters = Get<UniformGrid>("Posters");
            int selected = catalog.IndexOf(theme.Style);
            if (posterPage < 0 || (selected >= 0 && theme.Style != posterStyle && selected / DeckSize != posterPage))
                ShowDeck(Math.Max(0, selected) / DeckSize, 0);
            posterStyle = theme.Style;
            for (int i = 0; i < selections.Count; ++i)
            {
                bool active = i == selected;
                selections[i].Visibility = active ? Visibility.Visible : Visibility.Hidden;
                var tile = (Button)posters.Children[i];
                tile.BorderBrush = active ? ColorOf("Ink") : Brushes.Transparent;
                var serial = ((PosterFace)tile.Content).Number;
                serial.Background = active ? ColorOf("Signal") : ThemeDesign.Tint(ThemeDesign.Hex("141414"), .86);
                serial.Foreground = active ? ColorOf("SignalInk") : Brushes.White;
                System.Windows.Automation.AutomationProperties.SetItemStatus(tile, active ? "已选中" : "");
            }
            UpdateLocator();
            Button("ViewWall").IsEnabled = Decorated;
            Get<StackPanel>("GlassControls").IsEnabled = Decorated;
            Get<StackPanel>("GlassControls").Opacity = Decorated ? 1 : .46;
            Get<ToggleButton>("Motion").IsChecked = theme.Motion;
            syncing = true;
            SyncEditor();
            Get<ComboBox>("ParticleKind").SelectedIndex = theme.Particles;
            ranges[0].Value = theme.Opacity;
            ranges[1].Value = theme.Glass;
            ranges[2].Value = theme.Blur;
            ranges[3].Value = theme.Speed;
            syncing = false;
            DrawScenery();
            UpdateMotion();
            Paint();
            RenderSection();
            ThemeStatus();
        }

        void PlateColor()
        {
            View.Resources["Plate"] = Decorated ? ThemeDesign.Tint(((SolidColorBrush)ColorOf("Card")).Color, theme.Glass / 100.0) : ColorOf("Card");
        }

        void PaintThemeNavigation()
        {
            Get<ScrollViewer>("ThemeViewport").Visibility = section == Section.Themes ? Visibility.Visible : Visibility.Collapsed;
            Get<ScrollViewer>("ThemeViewport").IsEnabled = !Busy;
            Get<StackPanel>("ThemeActions").Visibility = section == Section.Themes && !Busy ? Visibility.Visible : Visibility.Collapsed;
            Button("Palette").IsEnabled = Button("Theme").IsEnabled = !Busy;
            UpdateParticles();
        }

        void DrawScenery()
        {
            tones.Stop();
            var stage = Get<Grid>("Stage");
            var size = stage.RenderSize;
            double w = size.Width;
            LayoutNavigation(w > 0 ? w + 2 : View.Width);
            // Keep the framing hint above the fixed footer on short windows.
            Get<Viewbox>("FramePreviewBox").MaxHeight = Math.Max(150, Math.Min(218, size.Height - 238));
            bool station = section == Section.Maintenance;
            bool showcase = station && (!Decorated || theme.Showcase);
            // Keep the diagnostic sheet full-width. Give other workspaces a separate lane only if space permits.
            double gallery = ShowingArt && section != Section.Games && w >= 1060 ? Math.Min(w * .26, w - 886) : 0;
            if (station) gallery = StationLane(w);
            var lane = Get<Grid>("Gallery");
            lane.Visibility = gallery > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (lane.Width != gallery)
            {
                lane.Width = gallery;
                // A page change can alter the lane without a resize.
                ((DockPanel)lane.Parent).InvalidateMeasure();
            }
            Get<Grid>("Cover").Visibility = station && gallery > 0 ? Visibility.Visible : Visibility.Collapsed;
            var chooser = Get<StackPanel>("CoverChooser");
            chooser.HorizontalAlignment = theme.Left ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            chooser.Visibility = gallery >= 400 && theme.Picture == null ? Visibility.Visible : Visibility.Collapsed;
            Get<StackPanel>("CoverInfo").HorizontalAlignment = theme.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            var shade = Get<Rectangle>("CoverShade");
            shade.OpacityMask = new LinearGradientBrush(Colors.Black, Colors.Transparent, theme.Left ? 0 : 180) {
                GradientStops = new GradientStopCollection { new GradientStop(Colors.Black, .62), new GradientStop(Colors.Transparent, 1) }
            };
            var field = Get<Grid>("DepthField");
            field.HorizontalAlignment = theme.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            // Never composite moving gradients across the entire workbench when the gallery collapses.
            field.Width = gallery;
            bool framed = showcase && gallery > 0 && size.Height > 0;
            depth.Arrange(gallery, size.Height, theme.Light, Design.Accent);
            if (!framed) depth.Atlas.Fill = null;
            Get<Rectangle>("Terrain").Fill = framed ? StationImage(gallery, size.Height) : null;
            DrawRelay(framed, gallery, size.Height);
            var readout = Get<Grid>("FieldReadout");
            readout.Visibility = framed && Design.IsOperator && Original != null ? Visibility.Visible : Visibility.Collapsed;
            if (readout.Visibility == Visibility.Visible) Text("UnitIndex", (theme.Style - ThemeProfile.FirstOperator + 1).ToString("00"));
            var ticks = Get<UniformGrid>("CoverTicks");
            int marker = catalog.IndexOf(theme.Style);
            ticks.Visibility = marker >= 0 ? Visibility.Visible : Visibility.Collapsed;
            for (int i = 0; i < ticks.Children.Count; i++)
                ((Border)ticks.Children[i]).Background = i == marker ? ColorOf("Signal") : Brushes.Gray;
            UpdateAmbient();
            DockPanel.SetDock(Get<Grid>("Gallery"), theme.Left ? Dock.Left : Dock.Right);
            Text("LayoutLabel", !Decorated ? "布局 · 纯色" : ShowingArt && gallery == 0 ? "工坊侧栏收起" : "壁纸布局");
            Get<Border>("ArtCaption").Visibility = gallery > 156 ? Visibility.Visible : Visibility.Collapsed;
            PlaceBuddy();
            Text("ArtTitle", Design.Title);
            Get<Ellipse>("ArtDot").Fill = ThemeDesign.Tint(Design.Accent, 1);
            Get<Grid>("Scenery").Visibility = (Decorated && section != Section.Games) || station ? Visibility.Visible : Visibility.Collapsed;
            var sky = Get<Rectangle>("Sky");
            var frost = Get<Rectangle>("Frost");
            var editor = Get<Rectangle>("EditorSurface");
            if (!Decorated || w < 1 || size.Height < 1 || showcase || section == Section.Games)
            {
                editor.Fill = sky.Fill = frost.Fill = Get<Rectangle>("Shade").Fill = null;
                wallTravel = new Vector();
                RefreshFraming();
                Get<Border>("FrostMask").CacheMode = null;
                UpdateParticles();
                return;
            }
            if (station)
            {
                Text("CoverLabel", "APPEARANCE   /   WALLPAPER");
                Text("CoverTitle", Design.Title);
                Text("CoverDetail", "全幅铺满    /    主题工坊");
            }
            editor.Width = size.Width;
            editor.Height = size.Height;
            RenderComposition(size, station ? 0 : gallery);
            RefreshFraming();
            // One frosted layer under the controls. Only the chosen showcase lane stays sharp.
            var mask = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            if (theme.Left)
            {
                mask.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
                mask.GradientStops.Add(new GradientStop(Colors.Transparent, (gallery - 20) / w));
                mask.GradientStops.Add(new GradientStop(Colors.Black, (gallery + 20) / w));
            }
            else
            {
                mask.GradientStops.Add(new GradientStop(Colors.Black, Math.Max(0, (w - gallery - 22) / w)));
                mask.GradientStops.Add(new GradientStop(Colors.Transparent, Math.Min(1, (w - gallery + 24) / w)));
            }
            Get<Border>("FrostMask").OpacityMask = gallery > 0 ? mask : null;
            Get<Rectangle>("Shade").Fill = ThemeDesign.Tint(theme.Light ? Colors.White : ThemeDesign.Hex("141414"), theme.Picture == null && gallery > 0 ? .71 : .74);
            Get<Rectangle>("Shade").OpacityMask = gallery > 0 ? mask : null;
            UpdateBlur();
            UpdateParticles();
        }

        // Cropping does not change the layout, mask, particles, tabs or device status.
        // Share the exact frozen brush with both the sharp layer and the blurred layer.
        void RefreshComposition()
        {
            var size = Get<Grid>("Stage").RenderSize;
            if (section != Section.Themes || !Decorated || size.Width < 1 || size.Height < 1)
            {
                DrawScenery();
                return;
            }
            RenderComposition(size, Get<Grid>("Gallery").Width);
            RefreshCrop(size);
        }

        Vector wallTravel;
        void RenderComposition(Size size, double gallery)
        {
            var image = wallpaperFilter.Filter(Original, theme.Brightness, theme.Saturation);
            Get<Rectangle>("EditorSurface").Fill = Get<Rectangle>("Sky").Fill = Get<Rectangle>("Frost").Fill =
                Design.Wallpaper(size, gallery, 0, theme, image, out wallTravel);
        }

        void UpdateBlur()
        {
            var frost = Get<Rectangle>("Frost");
            var layer = Get<Border>("FrostMask");
            bool visible = theme.Blur > 0 && frost.Fill != null;
            frost.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (!visible) { layer.CacheMode = null; frost.Effect = null; return; }
            // Isolate the stationary blur from the moving foreground. Do not cache the
            // foreground, text, or particles. Bound the texture size on large monitors.
            double radius = Economy ? Math.Min(5, theme.EffectiveBlur) : theme.EffectiveBlur;
            var blur = frost.Effect as BlurEffect;
            if (blur == null || blur.Radius != radius)
                frost.Effect = new BlurEffect { Radius = radius, RenderingBias = RenderingBias.Performance };
            var size = Get<Grid>("Stage").RenderSize;
            double factor = Math.Min(Economy ? .38 : .57, 1350.0 / Math.Max(1, Math.Max(size.Width, size.Height)));
            var cache = layer.CacheMode as BitmapCache;
            if (cache == null || Math.Abs(cache.RenderAtScale - factor) > .005)
                layer.CacheMode = new BitmapCache(factor);
        }
    }
}
