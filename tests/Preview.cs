using System;
using System.IO;
using Path = System.IO.Path;
using System.Text;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchPack
{
    // Fixed fictional values for documentation. No device enumeration in the screenshot generator.
    sealed class DemoMedium : Medium
    {
        public DemoMedium() : base(@"S:\")
        {
            Capacity = 128L * 1024 * Safe.MiB;
            Space = 54L * 1024 * Safe.MiB;
            Format = "FAT32";
        }

        public override void Check(bool write)
        {
            throw new InvalidOperationException("Demo never touches a drive");
        }
    }

    partial class Shell
    {
        public void Simulated(bool label)
        {
            card = new DemoMedium();
            cards.Add(card);
            inventory = new Inventory
            {
                Apps = 12,
                Configs = 8,
                Overlays = 6,
                Exports = 2,
                Version = "1.10.1", Romfs = true, Update = true, Nyx = true, Emu = true,
                Flags = 3
            };
            for (int i = 1; i <= 3; i++)
                inventory.Modules.Add(new ModuleInfo("010000000000010" + i) { Flag = true, Binary = i != 3 });
            history = new History();
            package = new Package
            {
                Name = "Example-Community.zip",
                Version = "1.10.2",
                Build = "02a1b3cd"
            };
            plan = new Plan
            {
                Target = card,
                Input = package
            };
            int[] counts =
            {
                16,
                5,
                24,
                12,
                0
            };
            for (int i = 0; i < 5; i++)
                for (int j = 0; j < counts[i]; j++)
                {
                    var mode = (ActionKind)i;
                    var file = new PackageFile { Path = "switch/Demo" + package.Files.Count + ".nro", Kind = Group.Homebrew,
                        Length = (1 + j % 3) * Safe.MiB };
                    var entry = new Item { Mode = mode, Kind = file.Kind, Length = file.Length, Path = file.Path, Source = file };
                    plan.Items.Add(entry);
                    package.Files.Add(file);
                    package.Length += file.Length;
                    if (entry.Changes) plan.Needed += file.Length;
                }

            Paint();
            Guide();
            if (label)
                Status("示例预览 · " + plan.Changes + " 项变更", "演示数据，不代表实际设备。请先查看明细。");
        }

        static Package Example(bool newer)
        {
            var demo = new Package { Name = newer ? "Example-Next.zip" : "Example-Base.zip", Version = newer ? "1.10.2" : "1.10.1" };
            var entries = new[] { "atmosphere/package3", "atmosphere/stratosphere.romfs", "switch/Example/Example.nro", "config/example/settings.ini",
                "config/example/display.json", "atmosphere/contents/0100000000000101/exefs.nsp", "atmosphere/contents/0100000000000101/flags/boot2.flag",
                newer ? "switch/NewTool.nro" : "switch/OldTool.nro", newer ? "switch/.overlays/Display.ovl" : "themes/Sample.nxtheme" };
            for (int i = 0; i < entries.Length; i++)
                demo.Files.Add(new PackageFile { Path = entries[i], Kind = Layout.Classify(entries[i]), Digest = i < 5 && newer ? "b" : "a",
                    Length = i == 6 ? 0 : (i == 0 ? (newer ? 9437184 : 8388608) : 1580 + i * 10 + (i < 5 && newer ? 240 : 0)) });
            demo.Length = demo.Files.Where(f => f.Kind != Group.Protected).Sum(f => f.Length);
            return demo;
        }

        static void Click(ButtonBase b)
        {
            Safe.Need(b.IsEnabled, "button disabled: " + b.Name);
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        public void PreviewThemes(string scratch)
        {
            var original = savedTheme;
            PreviewSavedLayout(Safe.Join(scratch, "layout"));
            Click(Button("Palette"));
            Safe.Need(section == Section.Themes && Button("Apply").Visibility == Visibility.Collapsed && !Button("Undo").IsEnabled, "themes are isolated from deployment");
            var all = Get<UniformGrid>("Posters").Children.OfType<Button>().ToArray();
            int installed = catalog.Count - 6;
            Safe.Need(all.Length == catalog.Count && accents.Count == 7 && PageCount >= 1, "theme and accent controls");
            ShowDeck(0, 0);
            Draw("operator-index.png", 1236, 790);
            Safe.Need(Label("LookBadge").Text == "默认外观" && !hasSavedTheme, "no false saved label on first launch");
            if (Design.IsOperator && Original != null)
            {
                var d = WallpaperDialog();
                var frame = DrawDialog(d, null);
                var modes = Visuals<Button>(frame).ToArray();
                Click(modes.Single(b => (b.Content as string) == "查看原图"));
                DrawDialog(d, "operator-fit.png");
                Safe.Need(Visuals<Image>(frame).Any(v => v.Source == Original && v.Visibility == Visibility.Visible && v.Stretch == Stretch.Uniform), "fit original, not the edited background");
                Click(modes.Single(b => (b.Content as string) == "1:1 像素"));
                DrawDialog(d, "operator-pixels.png");
                var scroll = Visuals<ScrollViewer>(frame).Single(v => v.Content is Image);
                var pixels = (Image)scroll.Content;
                Safe.Need(scroll.Visibility == Visibility.Visible && pixels.Source == Original &&
                    Math.Abs(pixels.ActualWidth * VisualTreeHelper.GetDpi(pixels).DpiScaleX - Original.PixelWidth) < 1 &&
                    scroll.HorizontalOffset > 0 && scroll.VerticalOffset > 0, "native resolution at current DPI, initially centered on the face");
                Click(modes.Single(b => (b.Content as string) == "预览构图"));
                Safe.Need(scroll.Visibility == Visibility.Collapsed, "can return to composition");
                d.Close();
            }
            Click(Button("PrevDeck"));
            Safe.Need(posterPage == PageCount - 1, "reverse page wrap");
            Toggle(); Toggle();
            Safe.Need(posterPage == PageCount - 1, "night mode preserves the page being browsed");
            Click(Button("NextDeck"));
            Safe.Need(posterPage == 0, "forward page wrap");
            for (int i = 0; i < installed; ++i)
            {
                if (i > 0 && i % DeckSize == 0) Click(Button("NextDeck"));
                Safe.Need(all[i].Visibility == Visibility.Visible && all.Count(b => b.Visibility == Visibility.Visible) ==
                    Math.Min(DeckSize, catalog.Count - posterPage * DeckSize), "only current page is visible");
                Click(all[i]);
                Safe.Need(theme.Style == catalog[i] && selections[i].Visibility == Visibility.Visible && Design.IsOperator,
                    "operator deck follows stable preset IDs");
                Safe.Need(Original != null && Original.PixelWidth >= 1400 && Original.PixelHeight >= 1400, "full resolution, not a thumbnail: " + Design.Id);
            }
            if (installed == 0)
            {
                SelectDesign(ThemeProfile.FirstOperator);
                Safe.Need(Original == null && !Button("ClearFrame").IsEnabled && Button("ViewWall").IsEnabled,
                    "an operator ID imported without illustrations falls back to its palette");
                Safe.Need(Get<DockPanel>("DeckBar").Visibility == Visibility.Collapsed, "single-page catalog needs no pager");
            }
            Console.WriteLine("PASS UI: art catalog, stable paging, wrap, no-art fallback or native resolution; operators: " + installed);
            var posters = all.Skip(installed).ToArray();
            for (int i = 0; i < posters.Length; ++i)
            {
                ShowDeck((installed + i) / DeckSize, 0);
                Click(posters[i]);
                Safe.Need(theme.Style == i + 1 && selections[installed + i].Visibility == Visibility.Visible, "theme selection");
            }
            Click(posters[0]);
            Draw("themes.png", 1236, 790);
            var frost = Get<Rectangle>("Frost");
            Safe.Need(Get<Grid>("Gallery").Width > 180 && frost.Effect is BlurEffect && !Get<Grid>("Scenery").IsHitTestVisible,
                "separate noninteractive blurred wallpaper and sharp showcase");
            Safe.Need(Get<ScrollViewer>("ThemeViewport").ScrollableHeight == 0, "all appearance controls fit at default size");
            ranges[2].Value = 0;
            Safe.Need(frost.Effect == null && frost.Visibility == Visibility.Collapsed, "zero blur removes the effect");
            ranges[0].Value = 88;
            ranges[1].Value = 78;
            ranges[2].Value = 15;
            ranges[3].Value = 75;
            Safe.Need(((BlurEffect)frost.Effect).Radius == 15 && theme.Opacity == 88 && theme.Speed == 75 &&
                ColorOf("Plate").Opacity == .78 && ColorOf("Card").Opacity == 1, "live glass settings keep dialog surfaces opaque");
            var pick = Get<ComboBox>("ParticleKind");
            var layer = Get<Canvas>("Sparks");
            for (int i = 1; i <= ThemeProfile.LastEffect; i++)
            {
                pick.SelectedIndex = i;
                PopulateParticles(layer, new Size(1100, 640));
                Safe.Need(layer.Children.Count > 0 && layer.Children[0].HasAnimatedProperties && !Get<Rectangle>("Sky").HasAnimatedProperties, "only independent decorations animate");
                UpdateParticles(true);
                Safe.Need(layer.Children.Count == 0, "inactive window stops particle clocks");
            }
            pick.SelectedIndex = 3;
            Click(accents[4]);
            var motion = Get<ToggleButton>("Motion");
            motion.IsChecked = false;
            Click(motion);
            Safe.Need(!CanAnimate && !pick.IsEnabled && theme.Accent == 4 && !Directory.Exists(themeFolder), "motion master switch and no implicit saving");
            Safe.Need(Label("LookBadge").Text.Contains("未保存"), "draft badge");
            Click(Button("SaveTheme"));
            Safe.Need(Label("LookBadge").Text == "已保存" && hasSavedTheme, "saved badge after explicit commit");
            bool broken;
            Safe.Need(ThemeProfile.Load(themeFolder, original, out broken).SameAs(theme) && !broken && File.Exists(Path.Combine(themeFolder, ThemeProfile.Name)), "explicit preference commit");
            Click(Button("Classic"));
            Safe.Need(!Decorated && Get<Grid>("Scenery").Visibility == Visibility.Collapsed && Get<Grid>("Gallery").Width == 0, "classic has no backdrop");
            Click(Button("RevertTheme"));
            Safe.Need(theme.Style == 1 && theme.Particles == 3 && !theme.Motion && theme.Speed == 75, "undo restores saved settings");
            Click(Button("ResetTheme"));
            Safe.Need(theme.SameAs(original), "defaults restored");
            Click(posters[2]);
            Navigate(Section.Home);
            Draw("gemini.png", 1236, 790);
            Navigate(Section.Themes);
            Click(posters[4]);
            Toggle();
            Draw("miku.png", 940, 620);
            Safe.Need(Get<Grid>("Gallery").Width == 0 && Get<ScrollViewer>("ThemeViewport").ScrollableHeight > 0 &&
                Get<StackPanel>("ThemeActions").Visibility == Visibility.Visible, "compact layout keeps a separate fixed footer");
            Draw("miku-wide.png", 1440, 860);
            Navigate(Section.Home);
            SelectDesign(6);
            Draw("tianyi.png", 1236, 790);
            Toggle();
            Navigate(Section.Themes);
            PreviewStudio(scratch);
            string input = Safe.Join(scratch, "preview.png");
            using (var bitmap = new System.Drawing.Bitmap(50, 20))
            using (var painter = System.Drawing.Graphics.FromImage(bitmap))
            {
                painter.Clear(System.Drawing.Color.FromArgb(57, 172, 124));
                painter.FillEllipse(System.Drawing.Brushes.Gold, 14, 2, 16, 16);
                bitmap.Save(input, System.Drawing.Imaging.ImageFormat.Png);
            }
            ImportWallpaper(input);
            Safe.Need(theme.Picture != null && theme.Style == ThemeProfile.Custom && !theme.Showcase, "custom image applied");
            Safe.Need(studio == Studio.Frame && Design.Glow == Color.FromRgb(57, 172, 124) && theme.Accent == 0, "wallpaper palette follows dominant green");
            zoom.Value = 173;
            brightness.Value = 84;
            saturation.Value = 127;
            DrawScenery();
            originX = originY = 0;
            DragFrame(new Vector(-travel.X / 2, travel.Y / 4));
            Safe.Need(theme.PanX == -50 && theme.PanY == 25 && theme.Zoom == 173, "normalized drag matches crop");
            var before = theme.Copy();
            ImportWallpaper(Path.Combine(scratch, "missing.png"));
            Safe.Need(theme.SameAs(before), "failed import does not destroy draft");
            Click(Button("SaveTheme"));
            File.Delete(input);
            var restarted = new Shell(scratch);
            Safe.Need(restarted.theme.Style == ThemeProfile.Custom && restarted.theme.Picture.Source.PixelWidth == 50 && restarted.theme.Brightness == 84 &&
                restarted.theme.Saturation == 127 && restarted.theme.PanX == -50 && restarted.theme.Zoom == 173, "custom theme survives restart without the source image");
            Console.WriteLine("PASS UI: theme selection, glass, particles, save/restart, reset, compact layout; installed art: " + designs.Count(d => d.Installed));
            Navigate(Section.Home);
            SelectDesign(0);
            theme.Showcase = true;
        }

        // This profile belongs only to the synthetic test area. Saving the defaults
        // is different from never saving; changing the live preview must not commit it.
        void PreviewSavedLayout(string scratch)
        {
            var setup = new Shell(scratch, () => new FakeAudio());
            setup.Navigate(Section.Themes);
            Click(setup.Button("SaveTheme"));
            var editor = new Shell(scratch, () => new FakeAudio());
            editor.Navigate(Section.Themes);
            Safe.Need(editor.hasSavedTheme && editor.Label("LookBadge").Text == "已保存", "explicitly saved defaults survive reload");
            editor.SelectDesign(catalog.Contains(ThemeProfile.FirstOperator) ? ThemeProfile.FirstOperator : 1);
            var selector = editor.Get<ComboBox>("WallLayout");
            selector.SelectedIndex = 0;
            Click(editor.Button("SaveTheme"));
            selector.SelectedIndex = 1;
            Safe.Need(editor.theme.Left && editor.Label("LookBadge").Text.Contains("未保存"), "opposite side is only a draft");
            var reopened = new Shell(scratch, () => new FakeAudio());
            reopened.Navigate(Section.Maintenance);
            reopened.Draw("signal-right-small.png", 940, 540);
            Safe.Need(!reopened.theme.Left && reopened.theme.Showcase && DockPanel.GetDock(reopened.Get<Grid>("Gallery")) == Dock.Right &&
                reopened.Get<ComboBox>("WallLayout").SelectedIndex == 0, "actual right-hand gallery matches saved side");
            Console.WriteLine("PASS UI: saved defaults, unsaved opposite draft and right-hand restart on a compact hub");
        }

        void PreviewStudio(string scratch)
        {
            SelectDesign(3);
            Click(Button("FrameTab"));
            var layout = Get<ComboBox>("WallLayout");
            layout.SelectedIndex = 1;
            if (Original != null)
            {
                zoom.Value = 112;
                horizontal.Value = -5;
                vertical.Value = 6;
                brightness.Value = 105;
                saturation.Value = 118;
            }
            DrawScenery();
            Draw("editor.png", 1236, 790);
            Safe.Need(studio == Studio.Frame && DockPanel.GetDock(Get<Grid>("Gallery")) == Dock.Left && theme.Left,
                "left layout and editor");
            Safe.Need(Get<Rectangle>("Sky").Fill == Get<Rectangle>("EditorSurface").Fill, "editor displays actual scene");
            if (Original != null)
            {
                Click(Button("ClearFrame"));
                Safe.Need(theme.Zoom == 100 && theme.Brightness == 100 && theme.Saturation == 100 && theme.PanY == 0, "reset image adjustments");
            }
            layout.SelectedIndex = 0;
            Click(Button("EffectsTab"));
            Get<ComboBox>("ParticleKind").SelectedIndex = 4;
            density.Value = 155;
            Click(sparkColors[2]);
            Safe.Need(theme.Particles == 4 && theme.Density == 155 && theme.ParticleColor == 2, "particle detail controls");
            var eco = Get<ToggleButton>("Eco");
            eco.IsChecked = true;
            Click(eco);
            var layer = Get<Canvas>("Sparks");
            PopulateParticles(layer, new Size(1236, 640));
            Safe.Need(layer.Children.Count <= 10 && ((BlurEffect)Get<Rectangle>("Frost").Effect).Radius == 5 && theme.Blur == 8,
                "performance mode limits rendering without changing controls");
            UpdateParticles(true);
            Draw("effects.png", 1236, 790);
            library.Store("双子星云", theme, false);
            SelectDesign(5);
            library.Store("薄荷晴空", theme, false);
            SelectDesign(1);
            library.Store("深海鲸落", theme, false);
            Click(Button("LooksTab"));
            var rows = Get<StackPanel>("LookRows");
            Safe.Need(rows.Children.Count == 3 && studio == Studio.Looks, "saved presets visible");
            Get<ComboBox>("StartupLook").SelectedIndex = 2;
            ManageLook("双子星云", "预览");
            Safe.Need(theme.Style == 3 && theme.StartMode == 2 && savedTheme.Style == 1 && !Button("Apply").IsEnabled, "preview preset does not save or change rotation");
            for (int i = 0; i < 5; ++i) library.Store("Test" + i, theme, false);
            ListLooks();
            Draw("library-small.png", 940, 560);
            Safe.Need(rows.Children.Count == 8 && Get<StackPanel>("ThemeActions").Visibility == Visibility.Visible, "scrolling collection with compact footer");
            for (int i = 0; i < 5; ++i) library.Remove("Test" + i);
            ListLooks();
            Draw("library.png", 1236, 790);
            string path = Safe.Join(scratch, "sample.sptheme");
            ThemeLibrary.Export(path, theme);
            SelectDesign(4);
            ImportLook(path);
            Safe.Need(theme.Style == 3 && theme.StartMode == 2 && theme.Eco, "portable theme imports into draft");
            var draft = theme.Copy();
            File.WriteAllBytes(path, new byte[] { 1, 2 });
            ImportLook(path);
            Safe.Need(theme.SameAs(draft), "malformed theme preserves draft");
            Click(Button("ResetTheme"));
            Click(Button("BrowseTab"));
            Console.WriteLine("PASS UI: studio tabs, editor, layout, named presets, portable drafts, eco mode, seven independent effects");
        }

        public void PreviewShares()
        {
            var source = plan;
            var summary = Get<Border>("SummaryPanel");
            Action inspect = () =>
            {
                for (int i = 0; i < 5; ++i)
                {
                    int count = source.Count((ActionKind)i);
                    var track = Get<Border>("ShareTrack" + i);
                    double width = Get<Border>("Share" + i).RenderTransform.Value.M11;
                    var parent = (FrameworkElement)track.Parent;
                    Safe.Need(track.ActualHeight == 3 && track.ActualWidth > 90 && track.Visibility == Visibility.Visible &&
                        track.TranslatePoint(new Point(0, 3), parent).Y <= parent.ActualHeight &&
                        track.TranslatePoint(new Point(0, 3), summary).Y < summary.ActualHeight &&
                        Math.Abs(width * source.Items.Count - count) < .001 && Label("M" + i).Text == count.ToString("N0"),
                        "visible and proportionate entry share " + i);
                }
            };
            inspect();
            Draw("flow-workbench-small.png", 940, 540); inspect();
            Get<ScrollViewer>("Viewport").ScrollToBottom(); Draw("flow-review-small.png", 940, 540); inspect();
            Get<ScrollViewer>("Viewport").ScrollToTop();
            plan = new Plan { Input = package }; Paint();
            Safe.Need(Label("M1").Text == "—" && Label("M2").Text == "—" && Label("M0Hint").Text == "候选文件" &&
                Get<Border>("ShareTrack0").Visibility != Visibility.Visible && !Button("Apply").IsEnabled, "no invented offline shares");
            var prior = theme.Copy(); theme.Motion = true; theme.Eco = false; motionSurface = true; MotionPolicy();
            plan = source; Paint(); SeekMotion(56);
            var bar = Get<Border>("Share0").RenderTransform;
            if (Live && !Economy) Safe.Need(bar.Value.M11 > 0 && bar.Value.M11 < source.Count(ActionKind.Add) / (double)source.Items.Count,
                "plan shares animate to the real counts");
            double before = bar.Value.M11;
            Paint(); Safe.Need(before == bar.Value.M11, "unchanged repaint preserves progress");
            motionSurface = false; theme = prior; MotionPolicy();
            Draw("flow-workbench.png", 1236, 790); inspect();
            Safe.Need(!bar.HasAnimatedProperties && Button("Apply").IsEnabled, "interruption settles share without affecting authorization");
            Console.WriteLine("PASS UI: FLOW workbench counts and bars, partial plans, compact viewport and interruption");
        }

        public void PreviewTools()
        {
            left = Example(false); right = Example(true);
            pair = new PairComparison(left, right);
            var saved = plan;
            SelectDesign(1);
            Draw("whale.png", 1236, 790);
            Safe.Need(Label("Badge").ActualWidth >= Label("Badge").DesiredSize.Width && Button("Apply").IsEnabled, "status badge still fits alongside themed dashboard");
            Navigate(Section.Themes);
            Safe.Need(!Button("Apply").IsEnabled && !Button("Undo").IsEnabled && plan == saved, "themes cannot arm a plan");
            running = new CancellationTokenSource();
            Paint();
            Safe.Need(!Button("Theme").IsEnabled && !Get<ScrollViewer>("ThemeViewport").IsEnabled &&
                Get<StackPanel>("ThemeActions").Visibility == Visibility.Collapsed, "no editing or saving during work");
            running.Dispose();
            running = null;
            Paint();
            Navigate(Section.Pair);
            Draw("blue-pair.png", 1236, 790);
            SelectDesign(0);
            Safe.Need(Button("Apply").Visibility == Visibility.Collapsed && plan == saved, "compare must not arm a deployment");
            Draw("compare.png", 1236, 790);
            var page = (DockPanel)Get<ContentControl>("ToolsBody").Content;
            var table = page.Children.OfType<DataGrid>().Single();
            var search = page.Children.OfType<DockPanel>().Last();
            var filter = search.Children.OfType<ComboBox>().Single();
            var query = search.Children.OfType<TextBox>().Single();
            Safe.Need(table.Items.Count == 9 && !Button("Apply").IsEnabled, "only differences in comparison");
            filter.SelectedIndex = 1;
            Safe.Need(table.Items.Count == 2, "show changed settings only");
            query.Text = "SETTINGS";
            Safe.Need(table.Items.Count == 1, "case insensitive settings search");
            table.SelectedIndex = 0;
            Safe.Need(search.Children.OfType<Button>().Single().IsEnabled, "line comparison offered for selected config");
            filter.SelectedIndex = 5;
            query.Text = "";
            Safe.Need(table.Items.Count == 11 && !Button("Undo").IsEnabled, "all rows, no undo from tools");
            Navigate(Section.Health);
            Draw("health.png", 1236, 790);
            Navigate(Section.Modules);
            Draw("modules.png", 1080, 660);
            Navigate(Section.Backups);
            Draw("backup.png", 1080, 660);
            Record(Operation.Inspect, true, false);
            Navigate(Section.Log);
            Draw("events.png", 1080, 660);
            Navigate(Section.Home);
            Safe.Need(plan == saved && Button("Apply").IsEnabled, "dashboard preview preserved");
            var savedInventory = inventory;
            history.Pending = "demo";
            inventory = null;
            Paint();
            Safe.Need(!CanWrite && Button("Undo").IsEnabled && !CanAuthorize(plan, null) && CanAuthorize(null, "demo"), "pending permits recovery only");
            history.Pending = null;
            inventory = savedInventory;
            Paint();
            Console.WriteLine("PASS UI: tool isolation, filtering, search, selection and recovery guards");
        }

        static System.Collections.Generic.IEnumerable<T> Visuals<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); ++i)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T) yield return (T)child;
                foreach (var nested in Visuals<T>(child)) yield return nested;
            }
        }

        // Use the production dialog factories; no Show, device enumeration, write or clipboard commands.
        FrameworkElement DrawDialog(Window dialog, string name, int width = 0, int height = 0)
        {
            var panel = (FrameworkElement)dialog.Content;
            if (width == 0) width = (int)dialog.Width;
            if (height == 0) height = (int)dialog.Height;
            panel.Measure(new Size(width, height));
            panel.Arrange(new Rect(0, 0, width, height));
            panel.UpdateLayout();
            panel.Dispatcher.Invoke(DispatcherPriority.Render, new Action(() => { }));
            panel.UpdateLayout();
            var buttons = Visuals<Button>(panel).ToArray();
            Safe.Need(buttons.Any(b => b.IsCancel) && !buttons.Any(b => b.IsDefault), "safe dialog defaults");
            foreach (var b in buttons.Where(b => b.IsCancel || b.Template == (ControlTemplate)View.Resources["decision"]))
            {
                var corner = b.TranslatePoint(new Point(b.ActualWidth, b.ActualHeight), panel);
                Safe.Need(corner.X <= width && corner.Y <= height && b.ActualHeight >= 36, "dialog actions fit " + name);
            }
            if (name == null) return panel;
            var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(panel);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var stream = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name))) png.Save(stream);
            return panel;
        }

        public void PreviewDialogs(string scratch)
        {
            var sample = Safe.Join(scratch, "dialog-input");
            var copy = Safe.Join(scratch, "dialog-copy");
            Action<string, string, byte[]> make = (root, name, data) =>
            {
                var file = Path.Combine(root, name);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllBytes(file, data);
            };
            var core = new byte[Safe.MiB];
            Encoding.ASCII.GetBytes("PK31").CopyTo(core, 0);
            Encoding.ASCII.GetBytes("FSS0").CopyTo(core, 32);
            core[59] = 1;
            core[58] = 10;
            foreach (var root in new[] { copy, sample })
            {
                make(root, "atmosphere/package3", core);
                make(root, "config/example/settings.ini", new byte[] { 1 });
                core[57]++;
            }
            foreach (var file in new[] { "atmosphere/stratosphere.romfs", "switch/Example/Example.nro", "switch/.overlays/Panel.ovl",
                "config/example/display.json", "themes/example.nxtheme", "atmosphere/contents/0100000000000101/exefs.nsp", "config/example/hidden.sav" })
                make(sample, file, Encoding.UTF8.GetBytes("sample " + file));
            var input = Package.Load(sample, (n, t) => { }, CancellationToken.None);
            var folder = new ReferenceFolder(copy);
            var compared = Plan.Make(folder, input, new Options(), CancellationToken.None);
            var offline = Plan.Make(null, input, new Options(), CancellationToken.None);
            var picker = DialogPicker("目标设备");
            cards.Add(folder);
            var device = DeviceDialog(picker);
            var frame = DrawDialog(device, "dialog-device.png");
            Func<string, bool> has = query => Visuals<TextBlock>(frame).Any(t => t.Text.Contains(query));
            Safe.Need(has("自制应用文件") && has(inventory.Version) && has("可用 "), "current device readings");
            picker.SelectedItem = folder;
            DrawDialog(device, null);
            Safe.Need(!has("自制应用文件") && !has("可用 ") && has("尚未读取") && !card.IsCopy, "draft never borrows counts or capacity");
            device.Close();
            cards.Remove(folder);

            var write = WriteDialog("确认换包", "合成示例 · 不会写入\n" + plan.Summary(), "S:");
            frame = DrawDialog(write, "dialog-write.png");
            var consent = Visuals<CheckBox>(frame).Single();
            var field = Visuals<TextBox>(frame).Single();
            var accept = Visuals<Button>(frame).Single(b => Object.Equals(b.Content, "确认写入"));
            Safe.Need(!accept.IsEnabled && consent.IsChecked == false && ((Button)System.Windows.Input.FocusManager.GetFocusedElement(write)).IsCancel, "cancel first");
            consent.IsChecked = true;
            field.Text = "A:";
            Safe.Need(!accept.IsEnabled && has("盘符不匹配"), "mismatched drive");
            field.Text = "s：";
            Safe.Need(accept.IsEnabled, "drive plus explicit consent");
            consent.IsChecked = false;
            Safe.Need(!accept.IsEnabled, "revoke consent");
            consent.IsChecked = true;
            DrawDialog(write, "dialog-write-small.png", 450, 338);
            write.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            stale = true;
            TargetInvalidated();
            DrawDialog(write, null);
            Safe.Need(!accept.IsEnabled && has("设备状态已变") && !has("本次更改"), "unplug invalidates the form");
            write.Close();
            stale = false;
            Safe.Need(TargetInvalidated == null, "detach invalidation after close");

            var review = ReviewDialog(compared, false);
            frame = DrawDialog(review, "dialog-review.png");
            var files = Visuals<ListView>(frame).Single();
            var search = Visuals<TextBox>(frame).Single();
            Safe.Need(compared.Items.Any(i => i.Path.Contains("hidden.sav") && i.Kind == Group.Protected) &&
                files.Items.Count == compared.Items.Count && files.Items.Cast<Row>().All(r => !r.Name.Contains("hidden.sav")), "review uses masked display rows");
            var total = Visuals<Button>(frame).Single(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("变更合计："));
            Click(total);
            Safe.Need(files.Items.Count == compared.Changes, "total shortcut excludes retained and skipped files");
            var tab = Visuals<Button>(frame).Single(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("新增："));
            Click(tab);
            Safe.Need(files.Items.Count == compared.Count(ActionKind.Add) && files.Items.Count > 0, "action tab matches plan");
            search.Text = "Example.nro";
            Safe.Need(files.Items.Count == 1, "combined search");
            search.Text = "hidden.sav";
            Safe.Need(files.Items.Count == 0, "protected name not searchable");
            Click(Visuals<Button>(frame).Single(b => Object.Equals(b.Content, "重置")));
            Safe.Need(files.Items.Count == compared.Items.Count && search.Text == "", "clear filters");
            review.Close();
            Toggle();
            review = ReviewDialog(offline, false);
            frame = DrawDialog(review, "dialog-offline.png", 660, 442);
            Safe.Need(!has("新增") && has("候选") && !has("只看变更"), "no speculative offline changes");
            review.Close();
            Toggle();
            Safe.Need(!offline.Summary().Contains("新增"), "offline summary reports candidates only");
            var savedPlan = plan;
            plan = offline;
            Paint();
            Safe.Need(Label("M1").Text == "—" && Label("M2").Text == "—" && Label("M4").Text == "—" &&
                Label("M0").Text == offline.Count(ActionKind.Add).ToString("N0"), "no speculative offline zeros");
            plan = savedPlan;
            Paint();
            Safe.Need(Visuals<ListView>(frame).Single().ActualHeight >= 140, "short review keeps room for rows");
            Console.WriteLine("PASS UI: live device snapshot, consent, invalidation, masked review and offline candidates");
        }

        public void PreviewDialogTools()
        {
            var guide = GuideDialog();
            var frame = DrawDialog(guide, "dialog-guide.png");
            var query = Visuals<TextBox>(frame).Single();
            Func<string, bool> has = text => Visuals<TextBlock>(frame).Any(t => t.Text.Contains(text));
            query.Text = "SwitchPack.Rollback";
            Safe.Need(has("1 / "), "guide matches content and reports visible sections");
            query.Text = "no-article";
            Safe.Need(has("0 / "), "guide zero state");
            Click(Visuals<Button>(frame).Single(b => Object.Equals(b.Content, "清空")));
            Safe.Need(query.Text.Length == 0, "clear guide search");
            guide.Close();

            var picks = new System.Collections.Generic.Dictionary<Group, ComboBox>();
            var policy = PolicyDialog(picks);
            frame = DrawDialog(policy, null);
            Policy before = rules.For(Group.Config);
            picks[Group.Config].SelectedIndex = (int)Policy.Replace;
            DrawDialog(policy, "dialog-policies.png");
            Safe.Need(has("已调整  1 / " + picks.Count) && rules.For(Group.Config) == before, "policy draft is isolated");
            Click(Visuals<Button>(frame).Single(b => Object.Equals(b.Content, "恢复默认规则")));
            Safe.Need(picks.All(p => p.Value.SelectedIndex == (int)new Options().For(p.Key)) && has("已调整  0 / "), "draft defaults");
            policy.Close();

            var saves = Check("已导出的存档目录", true);
            var apps = Check("自制软件与悬浮菜单", false);
            var config = Check("可识别的设置与配置", false);
            var risk = Check("合成演示 · 了解读取风险", false);
            var warning = new DemoMedium { Block = "模拟卷告警" };
            var backup = BackupDialog(warning, saves, apps, config, risk);
            frame = DrawDialog(backup, "dialog-backup.png");
            var save = Visuals<Button>(frame).Single(b => Object.Equals(b.Content, "选择保存位置"));
            Safe.Need(!save.IsEnabled && has("已选  1 / 3"), "backup risk default");
            risk.IsChecked = true;
            Safe.Need(save.IsEnabled && has("已选  1 / 3"), "consent is not a category");
            saves.IsChecked = false;
            Safe.Need(!save.IsEnabled && has("已选  0 / 3"), "no category");
            backup.Close();

            var digest = Safe.HashText("synthetic input");
            var sha = ChecksumDialog("Example.zip", digest);
            frame = DrawDialog(sha, null);
            var value = Visuals<TextBox>(frame).Single(t => !t.IsReadOnly);
            Safe.Need(has("等待比对"), "no implicit hash success");
            value.Text = digest.Substring(1);
            Safe.Need(has("63 / 64") && has("请输入完整"), "incomplete digest");
            value.Text = Safe.HashText("different");
            Safe.Need(has("摘要不一致"), "hash mismatch");
            value.Text = digest.ToUpperInvariant();
            DrawDialog(sha, "dialog-checksum.png");
            Safe.Need(has("64 / 64") && has("摘要一致"), "case independent match");
            value.Clear();
            Safe.Need(has("等待比对"), "clear digest");
            sha.Close();

            var pairStats = PairStatsDialog(new PairComparison(Example(false), Example(true)));
            frame = DrawDialog(pairStats, "dialog-pair.png");
            var table = Visuals<DataGrid>(frame).Single();
            var all = table.Items.Count;
            Visuals<CheckBox>(frame).Single().IsChecked = true;
            Safe.Need(table.Items.Count > 0 && table.Items.Count < all && has("显示  " + table.Items.Count + " / " + all), "difference category count");
            pairStats.Close();
            Console.WriteLine("PASS UI: searchable guide, policy and backup drafts, checksum states, comparison categories");
        }

        public void PreviewStation()
        {
            Navigate(Section.Maintenance);
            if (Design.IsOperator)
            {
                Draw("station-hd.png", 1600, 990);
                Draw("station-compact.png", 940, 540);
                var next = Get<StackPanel>("CoverChooser");
                var edit = Button("EditCover");
                Safe.Need(edit.TranslatePoint(new Point(edit.ActualWidth, 0), next).X < 0, "cover tools remain separate on a compact screen");
            }
            Draw("station-start.png", 1236, 790);
            Safe.Need(!Button("Apply").IsEnabled && Get<Grid>("Gallery").Width > 420 && Get<Rectangle>("Terrain").Fill != null, "landing plate and read-only startup");
            if (Design.IsOperator && CanAnimate && !Economy)
            {
                var original = Original;
                var plate = Get<Rectangle>("Terrain");
                var fill = plate.Fill;
                motionSurface = true; MotionPolicy();
                depth.Aim(new Point(0, 800), Get<Grid>("Stage").RenderSize);
                for (int i = 0; i < 65; i++) depth.Step(1000.0 / 60);
                Safe.Need(Original == original && plate.Fill == fill && plate.RenderTransform.Value.IsIdentity &&
                    depth.Atlas.RenderTransform.Value.OffsetX < -10, "HD still remains at the focal plane while contours move");
                motionSurface = false; MotionPolicy();
            }
            var initial = theme.Copy();
            if (!SystemParameters.HighContrast && catalog.Contains(ThemeProfile.FirstOperator))
                Safe.Need(initial.Style == 8 && Design.Id == "chen" && Get<Grid>("FieldReadout").Visibility == Visibility.Visible, "default plate: Chen Qianyu");
            Click(Button("NextCover"));
            Safe.Need(theme.Style == catalog[(catalog.IndexOf(initial.Style) + 1) % catalog.Count] && !theme.SameAs(savedTheme), "next plate only previews a theme");
            Click(Button("PreviousCover"));
            Safe.Need(theme.Style == (initial.Style == 0 ? catalog.Last() : initial.Style), "previous plate and wrap");
            theme = initial;
            ApplyLook();
            Click(Button("SwitchTools"));
            Draw("station-switch.png", 940, 540);
            Safe.Need(Switching && !Get<Grid>("Desk").IsEnabled && navigation.All(b => b.ActualWidth > 172 && b.ActualHeight >= 40), "tool switcher owns input at minimum size");
            var query = Get<TextBox>("SwitchQuery");
            query.Text = "NOT-A-TOOL";
            Safe.Need(!navigation.Any(b => b.Visibility == Visibility.Visible) && Label("SwitchCount").Text == "0 / " + navigation.Count, "no invisible default match");
            Click(Button("ResetSwitch"));
            Safe.Need(query.Text == "" && Label("SwitchCount").Text == navigation.Count + " / " + navigation.Count, "clear tool filter and reset count");
            query.Text = "diag";
            Safe.Need(navigation.Single(b => b.Visibility == Visibility.Visible) == navigation[(int)Section.Games], "quick filter by name");
            Click(navigation[(int)Section.Games]);
            Safe.Need(!Switching && section == Section.Games && Get<Grid>("Desk").IsEnabled && !Button("Apply").IsEnabled, "navigation cannot apply");
            Click(Button("Station"));
            Click(Button("Theme"));
            Draw("station-night.png", 1236, 790);
            Click(Button("Theme"));
            Click(Button("SwitchTools"));
            Click(Button("Dismiss"));
            Safe.Need(!Switching && section == Section.Maintenance && !Directory.Exists(themeFolder), "dismissal without saving");
            running = new CancellationTokenSource();
            Paint();
            ToggleSwitcher();
            Safe.Need(!Switching && !Button("EditCover").IsEnabled && !Button("NextCover").IsEnabled && !Button("Station").IsEnabled, "busy locks all navigation");
            running.Dispose();
            running = null;
            Paint();
            var sample = new StackPanel();
            var ack = Check("示例：核对设备与备份", false);
            var caution = DialogWarning("仅用于界面检查", "这是合成内容，不执行任何操作。");
            sample.Children.Add(caution);
            sample.Children.Add(ack);
            var action = ActionButton("示例操作", true);
            sample.Children.Add(action);
            sample.Measure(new Size(480, 380));
            sample.Arrange(new Rect(0, 0, 480, 380));
            sample.UpdateLayout();
            Safe.Need(!action.IsDefault && ack.IsChecked == false && action.Foreground == ColorOf("SignalInk") && action.Background == ColorOf("Signal") && caution.BorderBrush == ColorOf("Red"), "dialog warning, unchecked consent, explicit signal button");
            ack.IsChecked = true;
            if (!SystemParameters.HighContrast) Safe.Need(((UIElement)ack.Template.FindName("tick", ack)).Visibility == Visibility.Visible, "dialog check indicators track consent");
            Console.WriteLine("PASS UI: modal controls, confirmation defaults, busy lock and artwork navigation");
            Navigate(Section.Home);
            Console.WriteLine("PASS UI: industrial station, day/night, tool switcher, focus isolation and read-only startup");
        }

        public void PreviewMaintenance(string scratch)
        {
            var savedPlan = plan;
            Navigate(Section.Maintenance);
            Draw("toolbox.png", 1236, 790);
            var indices = Visuals<TextBlock>(Get<ContentControl>("ToolsBody")).Where(t => t.Name == "TileIndex").ToList();
            Safe.Need(indices.Select(t => t.Text).SequenceEqual(new[] { "01", "02", "03", "04", "05", "06" }) &&
                indices.All(t => t.Visibility == Visibility.Visible && !t.IsHitTestVisible), "numbered tool annotations");
            Draw("toolbox-small.png", 940, 540);
            Safe.Need(indices.All(t => t.Visibility == Visibility.Collapsed), "compact tool tiles drop the numbers");
            Safe.Need(navigation.Count == 12 && !Button("Apply").IsEnabled && !Button("Undo").IsEnabled, "maintenance is isolated from card writes");
            var body = Get<ContentControl>("ToolsBody");
            var tiles = Visuals<Button>(body).Where(b => Titles.Contains(System.Windows.Automation.AutomationProperties.GetName(b))).ToArray();
            Safe.Need(tiles.Length == 9 && tiles.All(b => b.ActualWidth >= 110 && b.ActualHeight >= 36 &&
                b.TranslatePoint(new Point(0, b.ActualHeight), body).Y <= body.ActualHeight) && Get<ScrollViewer>("ToolViewport").ScrollableHeight == 0,
                "nine reachable station shortcuts with no cropping at 940x540");
            Visuals<TextBox>(body).Single().Text = "0x4A8";
            Click(tiles.Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "报错查询"));
            Safe.Need(section == Section.Errors && errorQuery == "0x4A8" && !Button("Apply").IsEnabled, "home search passes Result to offline index");
            stationQuery = errorQuery = "";
            Click(Button("Station"));
            Draw("station-return.png", 940, 540);
            Safe.Need(Get<ScrollViewer>("ToolViewport").ScrollableHeight == 0, "station return layout");
            Click(Visuals<Button>(body).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "游戏排障"));
            Safe.Need(section == Section.Games && plan == savedPlan, "game shortcut");
            Draw("games-start.png", 1236, 790);
            string id = "0100123456789000";
            var disk = Safe.Join(scratch, "copy");
            Directory.CreateDirectory(Path.Combine(disk, "atmosphere", "contents", id, "romfs"));
            Directory.CreateDirectory(Path.Combine(disk, "atmosphere", "contents", id, "cheats"));
            File.WriteAllText(Path.Combine(disk, "atmosphere", "contents", id, "cheats", "sample.txt"), "fixture");
            File.WriteAllText(Path.Combine(disk, "atmosphere", "package3"), "fixture");
            var logs = Directory.CreateDirectory(Path.Combine(disk, "atmosphere", "crash_reports"));
            var report = Path.Combine(logs.FullName, "sample.log");
            File.WriteAllText(report, "Atmosphère Crash Report (v1.7):\nResult: 0x4A8 (2168-0002)\nProcess Info:\n    Program ID: " + id + "\nException Info:\n    Type: Data Abort\n", Safe.Utf8);
            File.SetLastWriteTime(report, new DateTime(2026, 6, 12, 19, 21, 0));
            var target = new ReferenceFolder(disk);
            var originalCard = card;
            card = target;
            gameScan = GameSnapshot.Scan(target, new History(), inventory, CancellationToken.None);
            Safe.Need(gameScan.Ids.Single() == id && gameScan.Logs.Count == 1, "local game ID suggestions");
            DataGrid ids;
            var picker = TitleDialog(gameScan, out ids);
            var titlePanel = DrawDialog(picker, "dialog-title.png");
            var choose = Visuals<Button>(titlePanel).Single(b => Object.Equals(b.Content, "选用 ID"));
            Safe.Need(!choose.IsEnabled, "explicit ID selection");
            ids.SelectedIndex = 0;
            Safe.Need(choose.IsEnabled && (string)ids.SelectedValue == id, "actual selected ID");
            Visuals<TextBox>(titlePanel).Single().Text = "not-a-match";
            Safe.Need(!choose.IsEnabled && ids.Items.Count == 0 && ids.SelectedItem == null, "filter clears prior selection");
            picker.Close();
            gameLabel = "示例游戏";
            gameSymptom = 0;
            gameContext = 2;
            UseCrash(CrashEvidence.OpenLocal(report));
            Safe.Need(check.Linked && check.Code == "2168-0002" && check.Matched == 1 && !Button("Apply").IsEnabled, "link report and scanned game only by program ID");
            Draw("game-check.png", 1236, 790);
            Safe.Need(Get<Grid>("Gallery").Width == 0 && Get<Grid>("Scenery").Visibility == Visibility.Collapsed, "report prioritises reading over the gallery");
            check.Record(0, false);
            check.Record(1, true);
            ComboBox condition, outcome;
            var trial = TrialDialog(check, out condition, out outcome);
            var trialPanel = DrawDialog(trial, "dialog-retest.png");
            var record = Visuals<Button>(trialPanel).Single(b => Object.Equals(b.Content, "保存到排障单"));
            Safe.Need(!record.IsEnabled, "no assumed test result");
            outcome.SelectedIndex = 2;
            Safe.Need(record.IsEnabled, "explicit outcome enables saving");
            condition.SelectedIndex = 0;
            Safe.Need(!record.IsEnabled && outcome.SelectedIndex == 0 && check.Trials.Count == 2, "condition change requires a fresh result");
            trial.Close();
            RenderSection();
            Draw("game-trial.png", 1236, 790);
            Draw("game-small.png", 940, 540);
            Safe.Need(Visuals<TextBlock>(body).Any(t => t.Text.Contains("正常 1  /  仍异常 1") && t.ActualWidth > 0),
                "compact footer counts actual successful and failed trials");
            check.Record(0, true); RenderSection(); ((FrameworkElement)View.Content).UpdateLayout();
            Safe.Need(check.Trials.Count == 2 && Visuals<TextBlock>(body).Any(t => t.Text.Contains("正常 2  /  仍异常 0")),
                "overwriting a condition replaces its result, never increments the total");
            check.Record(0, false); RenderSection(); ((FrameworkElement)View.Content).UpdateLayout();
            Safe.Need(Get<ScrollViewer>("ToolViewport").ScrollableHeight == 0 && Visuals<Button>(body).Where(b => (b.Content as string ?? "").Contains("记录复测") || (string.Equals(b.Content, "重新生成排障单")))
                .Count(b => b.ActualHeight >= 36 && b.TranslatePoint(new Point(0,b.ActualHeight),body).Y <= body.ActualHeight) == 2, "record and refresh always visible at 940x540");
            Safe.Need(!check.Report().Contains(id) && !check.Report().Contains(gameLabel) && check.Report().Contains(GameCheck.Tests[1]), "anonymous game report with trial comparison");
            ForgetScan(true);
            card = null;
            RenderSection();
            Safe.Need(gameScan == null && check.Trials.Count == 2 && check.Scanned, "device change drops scan index, retains detached checklist");
            card = target;
            ShowCode("0x4A8");
            Draw("errors.png", 1236, 790);
            var page = (DockPanel)body.Content;
            var query = page.Children.OfType<DockPanel>().SelectMany(p => p.Children.OfType<TextBox>()).Single();
            var entries = (StackPanel)page.Children.OfType<ScrollViewer>().Single().Content;
            Safe.Need(entries.Children.Count == 1, "exact Result lookup");
            query.Text = "网络";
            Safe.Need(entries.Children.Count >= 2, "keyword filtering");
            Draw("errors-search.png", 940, 600);
            query.Text = "2002-4153";
            var action = page.Children.OfType<DockPanel>().SelectMany(p => p.Children.OfType<Button>()).Single(b => (string)b.Content == "带入游戏排障");
            Click(action);
            Safe.Need(section == Section.Games && check.Code == "2002-4153" && !check.Report().Contains(id), "screen error can override older report");
            history.Pending = "fixture";
            ForgetScan();
            RunGameCheck();
            Draw("game-locked.png", 940, 540);
            Safe.Need(check.Blocked && !check.Scanned && !Button("Apply").IsEnabled && Visuals<Button>(body).Any(b => !b.IsEnabled && (b.Content as string ?? "").Contains("记录复测")), "incomplete transaction blocks game retest");
            history.Pending = null;
            ResetGame();
            card = originalCard;
            errorQuery = "";
            SelectDesign(1);
            Navigate(Section.Maintenance);
            Draw("toolbox-art.png", 1236, 790);
            Navigate(Section.Games);
            Draw("games-art.png", 1236, 790);
            Navigate(Section.Home);
            SelectDesign(0);
            Safe.Need(plan == savedPlan && Button("Apply").IsEnabled, "maintenance never changes the package plan");
            Console.WriteLine("PASS UI: 9 maintenance tiles, game scan, crash matching, checklists, privacy, offline errors, cross-page lookup, recovery lock");
        }

        public void PreviewCompanion(string scratch, Func<FakeAudio> last, bool standalone = false)
        {
            if (standalone)
            {
                theme = new ThemeProfile { Style = 1, Light = true, Left = false, Particles = 0 };
                theme.Save(themeFolder);
                ApplyLook();
                Simulated(true);
            }
            var initialPlan = plan;
            SelectDesign(1);
            Click(Button("MusicRoom"));
            var themeFile = Safe.Join(themeFolder, ThemeProfile.Name);
            string fingerprint = Safe.HashFile(themeFile);
            string prefs = Safe.Join(themeFolder, CompanionProfile.FileName);
            Safe.Need(section == Section.Companion && !Button("Apply").IsEnabled && !Button("Undo").IsEnabled && !File.Exists(prefs), "companion is not a write page");
            var pane = Get<ScrollViewer>("CompanionViewport");
            var choice = Get<ComboBox>("AvatarChoice");
            Safe.Need(choice.SelectedIndex == 0 && Label("BuddySource").Text == designs[1].Title, "avatar follows the current palette");
            choice.SelectedIndex = 2;
            Safe.Need(Label("BuddySource").Text == designs[2].Title, "independent avatar selection");
            Click(Button("RevertBuddy"));
            Safe.Need(choice.SelectedIndex == 0 && companion.Avatar == 0, "revert unsaved edits");
            if (standalone) SelectDesign(catalog[0]);
            string prefix = standalone ? "pulse-" : "";
            Draw(prefix + "companion-empty.png", 1236, 790);
            Safe.Need(pane.ScrollableHeight == 0 && !Button("PlayTrack").IsEnabled && !playClock.IsEnabled, "idle player fits, no worker started");
            var first = FakeAudio.Signal(scratch, "频谱校准 · 白噪声.wav", true);
            var second = FakeAudio.Signal(scratch, "信号测试 · 1 kHz.wav", false);
            var cardPanel = Get<Border>("PlayerCard");
            var switches = Get<ToggleButton>("PauseHidden");
            Safe.Need(switches.TranslatePoint(new Point(0, switches.ActualHeight), cardPanel).Y <= cardPanel.ActualHeight - 10,
                "both audio toggles fit inside the player");
            AddMusic(new[] { first, first, themeFile });
            Safe.Need(deck.Count == 1 && Label("QueueHint").Text.Contains("跳过"), "invalid rows skipped with explanation");
            AddMusic(new[] { second });
            Safe.Need(deck.Count == 2 && last() == null && plan == initialPlan && !File.Exists(prefs), "session queue only, dedup, no autoplay");
            Get<Slider>("Volume").Value = 42;
            Click(Button("MuteTrack"));
            Safe.Need(deck.Volume == 0, "mute");
            Click(Button("MuteTrack"));
            Get<ComboBox>("PlayMode").SelectedIndex = 2;
            Click(Button("PlayTrack"));
            Safe.Need(last().Volume == .42 && deck.Mode == 2 && !deck.Playing, "volume and shuffle applied before open");
            last().Duration = 1;
            last().Ready();
            Get<Slider>("Seek").Value = .3;
            Safe.Need(deck.Playing && playClock.IsEnabled && deck.Position == .3, "fake output receives progress seek");
            for (int i = 0; analysis != null && i < 500; ++i)
            {
                View.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
                Thread.Sleep(10);
            }
            PlayerFrame();
            if (CanAnimate && !analysisFailed)
                Safe.Need(analysis == null && bars.Any(b => b.Height * ((ScaleTransform)b.RenderTransform).ScaleY > 2), "bars from actual decoded noise");
            else Console.WriteLine("SKIP UI: spectrum not available or Windows reduced motion");
            var firstRow = Get<StackPanel>("TrackRows").Children[0];
            Safe.Need(Math.Abs(discProgress.StrokeDashOffset / DiscArc - .7) < .001 && Label("TrackNumber").Text == "01",
                "record and seek bar share a playhead");
            if (CanAnimate && !Economy && !analysisFailed)
                Safe.Need(deckLight.Opacity > 0 && peaks.Any(p => p.Y < 0), "audio drives the local light and peaks");
            Draw(prefix + "companion.png", 1236, 790);
            Draw(prefix + "companion-small.png", 940, 600);
            Safe.Need(pane.ScrollableHeight > 0 && Get<StackPanel>("CompanionActions").Visibility == Visibility.Visible &&
                Button("MiniPlay").Visibility == Visibility.Visible && Button("PlayTrack").ActualWidth > 0, "narrow player and fixed footer");
            Click(Button("MiniPlay"));
            Safe.Need(!deck.Playing && !playClock.IsEnabled && bars.All(b => b.Height * ((ScaleTransform)b.RenderTransform).ScaleY == 2), "pause stops the spectrum and timer");
            Safe.Need(deckLight.Opacity == 0 && buddyPulse.Opacity == 0 && peaks.All(p => p.Y > 0) &&
                Get<StackPanel>("TrackRows").Children[0] == firstRow, "pause clears effects without replacing queue rows");
            var toggle = Get<ToggleButton>("SpectrumOn");
            toggle.IsChecked = false;
            Click(toggle);
            if (standalone) motionSurface = true;
            Click(Button("NextTrack"));
            last().Ready();
            Safe.Need(Label("TrackNumber").Text == "02" && Label("TrackTitle").Text == deck.Current.Title &&
                Get<StackPanel>("TrackRows").Children[0] == firstRow, "track change preserves the queue and advances the disc");
            if (standalone)
            {
                if (Live && !Economy) Safe.Need(Label("TrackTitle").HasAnimatedProperties, "new title enters only once");
                motionSurface = false; MotionPolicy();
            }
            Safe.Need(deck.Index == 1 && deck.Playing && spectrum == null, "next track with analysis disabled");
            var name = Get<TextBox>("BuddyName");
            name.Text = "泡沫";
            companion.Chatter = "{昵称}，陪你一起核对变更清单。";
            Click(Button("AnotherLine"));
            Safe.Need(Label("BuddyLine").Text.StartsWith("泡沫，"), "manual local dialogue");
            Click(Button("SaveBuddy"));
            Safe.Need(Safe.HashFile(themeFile) == fingerprint && !Encoding.UTF8.GetString(File.ReadAllBytes(prefs)).Contains("频谱校准"),
                "saving does not touch themes or store track names");
            var restart = new Shell(scratch);
            Safe.Need(restart.deck.Count == 0 && !restart.deck.Playing && restart.companion.Name == name.Text &&
                restart.deck.Volume == 42 && restart.deck.Mode == 2 && !restart.companion.ShowSpectrum, "restart restores preferences but never queue");
            string report = Activity.Report(card, inventory, history, package, pair, activities);
            Safe.Need(!report.Contains(name.Text) && !report.Contains("频谱校准") && !report.Contains("信号测试"), "no nickname or audio in report");
            Navigate(Section.Home);
            Draw(prefix + "companion-home.png", 1236, 790);
            Safe.Need(deck.Playing && !playClock.IsEnabled && Get<Border>("GalleryBuddy").Visibility == Visibility.Visible,
                "background playback with no hidden spectrum, noninteractive buddy");
            var alert = Label("Alert").Text;
            var status = Label("Status").Text;
            AfterTask(Operation.Verify, true, false);
            var note = message;
            AfterTask(Operation.Write, true, false);
            Safe.Need(note == message && Label("Alert").Text == alert && Label("Status").Text == status, "buddy cannot change the task status or announce writes");
            stale = true;
            Paint();
            Safe.Need(!Button("Apply").IsEnabled && Get<Border>("GalleryBuddy").Visibility == Visibility.Collapsed, "stale target hides buddy");
            stale = false;
            writing = true;
            running = new CancellationTokenSource();
            Paint();
            Safe.Need(!deck.Playing && !Button("MiniPlay").IsEnabled && !pane.IsEnabled && Get<Border>("GalleryBuddy").Visibility == Visibility.Collapsed,
                "write preflight pauses audio and locks player");
            writing = false;
            running.Dispose();
            running = null;
            Paint();
            Safe.Need(!deck.Playing && plan == initialPlan, "write completion never auto resumes");
            Navigate(Section.Companion);
            var buddy = Get<ToggleButton>("BuddyOn");
            buddy.IsChecked = false;
            Click(buddy);
            Click(Button("ClearMusic"));
            Navigate(Section.Home);
            Safe.Need(deck.Count == 0 && File.Exists(second) && !companion.Enabled && Get<Border>("GalleryBuddy").Visibility == Visibility.Collapsed,
                "assistant stays off; queue removal never deletes audio");
            SelectDesign(0);
            Console.WriteLine("PASS UI: companion preferences, isolation, local playback controls, spectrum lifecycle, write pause and privacy");
        }

        public void BlockDemo()
        {
            card.Block = "卷状态异常，仅可预览。不会执行扫描修复。";
            Paint();
            Guide();
            Safe.Need(!Button("Apply").IsEnabled && !Button("Undo").IsEnabled, "read-only UI");
        }

        public void Draw(string file, int width, int height, Action beforeCapture = null)
        {
            LayoutNavigation(width);
            FrameworkElement pane = (FrameworkElement)View.Content;
            pane.Width = width;
            pane.Height = height;
            ((Border)pane).Background = View.Background;
            pane.InvalidateMeasure();
            pane.Measure(new Size(width, height));
            pane.Arrange(new Rect(0, 0, width, height));
            pane.UpdateLayout();
            View.Dispatcher.Invoke(DispatcherPriority.Render, new Action(() =>
            {
            }));
            pane.UpdateLayout();
            var lane = Get<Grid>("Gallery");
            var work = Get<Grid>("Workspace");
            Safe.Need(Math.Abs(work.ActualWidth + lane.Width - Get<Grid>("Stage").ActualWidth) <= 2, "workspace fills the remaining lane: " + file);
            var nav = Get<StackPanel>("TopNav");
            Safe.Need(nav.ActualWidth >= nav.DesiredSize.Width && nav.TranslatePoint(new Point(nav.ActualWidth,0),Get<StackPanel>("TopCommands")).X <= 1, "no overlap with title-bar commands: " + file);
            if (beforeCapture != null) beforeCapture();
            var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(pane);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, file)))
                encoder.Save(fs);
            Console.WriteLine(file + "   scroll=" + Get<ScrollViewer>("Viewport").ScrollableHeight + "   enabled=" + Button("Apply").IsEnabled);
        }

        public void Light()
        {
            Toggle();
        }
    }

    static class Preview
    {
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
                // The optimized GUI entry point can initialize Shell before WPF registers pack://.
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(Shell).TypeHandle);
                Console.WriteLine("PASS cold Shell initialization before Application");
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var scratch = Safe.Join(Safe.FixedPath(AppDomain.CurrentDomain.BaseDirectory), "fixture-ui-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Safe.Need(!Directory.Exists(scratch), "scratch collision");
                Directory.CreateDirectory(scratch);
                // GridView's native column-resize cursor uses a temporary WPF stream file.
                Environment.SetEnvironmentVariable("TEMP", scratch, EnvironmentVariableTarget.Process);
                Environment.SetEnvironmentVariable("TMP", scratch, EnvironmentVariableTarget.Process);
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                FakeAudio last = null;
                var w = new Shell(scratch, () => last = new FakeAudio());
                if (args.Contains("--aura")) { w.PreviewAura(); return 0; }
                if (args.Contains("--snap")) { w.PreviewSnap(); return 0; }
                if (args.Contains("--companion")) { w.PreviewCompanion(scratch, () => last, true); return 0; }
                bool depthFilm = args.Contains("--depth-frames");
                bool relayFilm = args.Contains("--relay-frames");
                bool film = depthFilm || relayFilm || args.Contains("--frames");
                w.PreviewMotion(film, depthFilm, relayFilm);
                if (film) return 0;
                w.PreviewOverrides();
                var plus = new Shell(Safe.Join(scratch, "plus"), () => new FakeAudio());
                plus.PreviewPlus();
                plus.PreviewScaleAndHost();
                w = new Shell(scratch, () => last = new FakeAudio());
                w.PreviewStation();
                w.PreviewThemes(scratch);
                w.Draw("empty.png", 1236, 790);
                w.Simulated(true);
                w.PreviewDialogs(scratch);
                w.PreviewDialogTools();
                w.Draw("overview.png", 1236, 790);
                w.PreviewShares();
                w.PreviewTools();
                w.PreviewMaintenance(scratch);
                w.PreviewCompanion(scratch, () => last);
                w.Light();
                w.BlockDemo();
                w.Draw("light.png", 1024, 776);
                return 0;
            }
            catch (Exception e)
            {
                Console.WriteLine(e.ToString());
                return 1;
            }
            finally
            {
                // The offscreen runner never enters Application.Run. Release all its
                // synthetic windows, media and animation resources on the owning STA.
                var app = Application.Current;
                if (app != null && !app.Dispatcher.HasShutdownStarted)
                {
                    foreach (var window in app.Windows.Cast<Window>().ToArray()) window.Close();
                    app.Dispatcher.InvokeShutdown();
                }
            }
        }
    }
}
