using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace SwitchPack
{
    // Isolated render tree. No Window.Show, Shell.Main, device hooks, personal artwork or audio.
    partial class Shell
    {
        public void PreviewOverrides()
        {
            Simulated(false);
            var target = card;
            var warning = new VolumeReading(true, 1, new ushort[] { 53263 });
            target.Block = warning.Reason;
            target.OfferWarning(warning);
            var previousHistory = history;
            var previousInventory = inventory;
            history = null; inventory = null;
            theme.Style = 0;
            theme.Light = false;
            ApplyLook();
            Safe.Need(Visuals<TextBlock>(StationContext()).Any(t => t.Text.Contains("目标未就绪")), "locked station omits inventory");
            Navigate(Section.Health);
            Draw("volume-warning.png", 1236, 790);
            var body = Get<ContentControl>("ToolsBody");
            Safe.Need(!target.Writable && TargetBlocked && !CanWrite && !CanUndo &&
                Visuals<Button>(body).Any(b => b.IsEnabled && (b.Content as string ?? "").Contains("忽略本卡告警")), "opt-in on health page, locked by default");
            Navigate(Section.Home);
            Safe.Need(Button("DriveWarning").Visibility == Visibility.Visible && !Button("Apply").IsEnabled, "workbench exception starts off");
            target.AcceptWarning(warning, "demo");
            Paint();
            Safe.Need(!Button("Apply").IsEnabled && !CanWrite, "warning exception alone never arms the preview");
            history = previousHistory; inventory = previousInventory;
            Paint(); Guide();
            Draw("volume-enabled.png", 1236, 790);
            Safe.Need(CanWrite && Button("Apply").IsEnabled && Label("Badge").Text == "已忽略告警" && Button("DriveWarning").Content.ToString() == "恢复只读", "visible override and revoke in workbench");
            Navigate(Section.Health);
            Draw("volume-accepted.png", 940, 540);
            Safe.Need(!Button("Apply").IsEnabled && Visuals<Button>(body).Any(b => (b.Content as string ?? "").Contains("恢复只读")), "no apply on health, revoke action present");
            Navigate(Section.Maintenance);
            Safe.Need(Visuals<TextBlock>(StationContext()).Any(t => t.Text.Contains("已忽略告警")), "exception stays visible at the hub");
            Draw("signal-warning.png", 940, 540);
            bool priorEco = theme.Eco;
            theme.Eco = false;
            motionSurface = true; MotionPolicy();
            depth.Aim(new Point(), Get<Grid>("Stage").RenderSize);
            if (CanAnimate && !Economy) Safe.Need(depth.Ticking, "synthetic removal interrupts a moving background");
            bool handled = false;
            DeviceMessage(IntPtr.Zero, 0x219, new IntPtr(0x8004), IntPtr.Zero, ref handled);
            timer.Stop(); // Do not run the debounce timer or enumerate any device.
            Safe.Need(stale && !target.Writable && !CanWrite && !CanUndo, "synthetic hot unplug revokes exception");
            Safe.Need(!depth.Ticking && !depth.Following && !ambient, "unplug stops depth before device refresh");
            motionSurface = false; theme.Eco = priorEco; MotionPolicy();
            Navigate(Section.Health);
            target.Block = "写保护";
            stale = false; Paint(); RenderSection();
            Draw("volume-hard-block.png", 940, 540);
            Safe.Need(Button("DriveWarning").Visibility == Visibility.Collapsed && !Visuals<Button>(body).Any(b => (b.Content as string ?? "").Contains("忽略本卡告警")), "no hard-block bypass");
            Console.WriteLine("PASS UI: warning opt-in, reinspection gate, workbench, revoke, hot unplug, hard block");
        }

        void SeekMotion(double time)
        {
            foreach (var clock in motions.Values.ToArray())
            {
                clock.Controller.Pause();
                clock.Controller.SeekAlignedToLastTick(TimeSpan.FromMilliseconds(time), TimeSeekOrigin.BeginTime);
            }
        }

        void SeekContact(double ms)
        {
            foreach (var pulse in new[] { contactZoom, contactSpin, contactAlpha, echoSize, echoAlpha })
                if (pulse != null)
                {
                    pulse.Controller.Pause();
                    pulse.Controller.SeekAlignedToLastTick(TimeSpan.FromMilliseconds(ms), TimeSeekOrigin.BeginTime);
                }
        }

        Button PreviewTile()
        {
            return Visuals<Button>(Get<ContentControl>("ToolsBody")).First(b =>
                System.Windows.Automation.AutomationProperties.GetName(b) == "环境体检");
        }

        Button PreviewCTA()
        {
            return Visuals<Button>(Get<ContentControl>("ToolsBody")).First(b => b.Tag as string == "cta");
        }

        // Step the actual attached WPF clocks. Optional capture is separated from tests:
        // only the explicit local relay capture may use the dedicated layered atlas.
        public void PreviewMotion(bool film, bool depthFilm, bool relayFilm)
        {
            theme = new ThemeProfile { Style = 0, Light = true, Left = true, Motion = true, Particles = 0 };
            companion.Enabled = false;
            ApplyLook();
            Navigate(Section.Maintenance);
            Draw("motion-home.png", 1236, 790);
            var pane = (FrameworkElement)View.Content;
            var curtain = Get<Border>("Curtain");
            Safe.Need(WideFace.FamilyNames.Values.Any(n => n.StartsWith("SP Terminal")) && DisplayFace.FamilyNames.Values.Contains("SP Terminal Display"), "embedded Saira faces");
            Console.WriteLine("Fonts: " + String.Join(",", WideFace.FamilyNames.Values) + " / " + String.Join(",", DisplayFace.FamilyNames.Values));
            Console.WriteLine("WPF tier: " + RenderTier + ", process mode: " + RenderOptions.ProcessRenderMode + ", system animation: " + CanAnimate);
            bool full = CanAnimate && !Economy;
            motionSurface = true;
            MotionPolicy();
            PageEntrance(); Sweep(true);
            if (full)
            {
                Safe.Need(ambient && motions.Count > 20 && !curtain.IsHitTestVisible, "animated layered entrance");
                SeekMotion(80);
                var index = Get<Grid>("CoverIndexPass");
                var head = Get<Grid>("TransitHead");
                Safe.Need(index.Opacity > .5 && head.Opacity > .5 && !head.IsHitTestVisible && !index.IsHitTestVisible,
                    "both travel indicators fire without intercepting input");
                double first = head.RenderTransform.Value.OffsetX;
                var scale = (ScaleTransform)curtain.RenderTransform;
                double start = scale.ScaleX;
                SeekMotion(325);
                Safe.Need(start > scale.ScaleX && scale.ScaleX > 0 && scale.ScaleX < 1, "boot shutter travels, no static overlay");
                Safe.Need(head.RenderTransform.Value.OffsetX > first, "forward navigation direction");
                PageEntrance(-1);
                SeekMotion(80);
                Safe.Need(head.RenderTransform.Value.OffsetX > first + 100, "navigation can reverse mid-flight");
                StopMotion();
                Safe.Need(scale.ScaleX == 0 && motions.Count == 0 && index.Opacity == 0 && head.Opacity == 0, "shutter fully clears on interruption");
            }
            if (film)
            {
                Safe.Need(full && (relayFilm || !designs.Any(d => d.Installed)), "vector captures require the isolated no-art build");
                if (depthFilm || relayFilm) CaptureDepth(pane, relayFilm); else CaptureMotion(pane);
                return;
            }
            PreviewDepth(full);
            PreviewRelay(full);
            var cta = PreviewCTA();
            var hover = new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseEnterEvent };
            cta.RaiseEvent(hover);
            if (full)
            {
                Safe.Need(motions.Count >= 8, "bar, chevron, text and radius follow focus");
                var light = Visuals<System.Windows.Shapes.Path>(cta).Single(b => b.Name == "SpecularPass");
                SeekMotion(176);
                Safe.Need(light.Opacity > .8 && light.RenderTransform.Value.OffsetX > 0, "specular pass across the action");
                var tile = PreviewTile();
                tile.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
                SeekMotion(93);
                var marker = Visuals<Grid>(tile).Single(b => b.Name == "TileLock");
                Safe.Need(marker.Opacity > 0 && marker.Opacity < 1 && !marker.IsHitTestVisible, "tile indicator appears above the existing target");
                SeekMotion(400);
                Safe.Need(marker.Opacity == 1, "tile hover persists after its clock completes");
                tile.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
                StopMotion();
                Safe.Need(light.Opacity == 0 && marker.Opacity == 0, "no stuck tile or highlight");
            }
            cta.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseLeaveEvent });
            if (full)
            {
                Hold(cta, new Point(810, 235), true);
                SeekMotion(16);
                var press = heldScale;
                double partial = press.ScaleY;
                ReleasePress(true); SeekMotion(0);
                Safe.Need(partial < 1 && Math.Abs(partial - press.ScaleY) < .0001, "short release starts from the displayed compression");
                SeekMotion(26);
                double returning = press.ScaleY;
                Hold(cta, new Point(810, 235), true); SeekMotion(0);
                Safe.Need(returning > partial && heldScale == press && Math.Abs(heldScale.ScaleY - returning) < .0001,
                    "rapid second press reuses the moving skin");
                SeekMotion(70);
                Safe.Need(heldScale.ScaleY < .99 && !Get<Canvas>("TouchPlane").IsHitTestVisible, "down compression is visible, target is unchanged");
                var edge = VisualTreeHelper.HitTest(cta, new Point(1, cta.ActualHeight / 2));
                Safe.Need(edge != null && SourceButton(edge.VisualHit) == cta, "pressed button edges stay clickable");
                var skin = heldScale;
                SeekContact(94);
                var echo = Get<Grid>("ContactEcho");
                Safe.Need(echo.Opacity > .88 && echoScale.ScaleX < 1, "corners latch on press");
                ReleasePress(true);
                StopMotion();
                Safe.Need(skin.ScaleY == 1 && Get<Grid>("ContactInk").HasAnimatedProperties, "navigation cancels page clocks but retains release feedback");
                SeekContact(170);
                Safe.Need(echo.Opacity > .4 && echoScale.ScaleX > 1, "release expands independently of the destination page");
                Hold(cta, new Point(790, 245), true);
                ReleasePress(false);
                Safe.Need(Get<Grid>("ContactInk").Opacity == 0 && !contactSize.HasAnimatedProperties &&
                    echo.Opacity == 0 && !echoScale.HasAnimatedProperties && echoAlpha == null, "interrupted click clears both layers");
            }
            ChangeHover(Button("Station")); ChangeHover(Button("Close")); ChangeHover(null);
            ToggleMeter();
            Safe.Need(measuring, "optional render meter starts");
            StopMeter();
            ToggleSwitcher();
            Safe.Need(!ambient && Switching && !measuring && !depth.Following && !depth.Ticking, "no idle animation under switcher");
            Get<TextBox>("SwitchQuery").Text = "game";
            ToggleSwitcher();
            Navigate(Section.Themes);
            Draw("motion-studio.png", 1236, 790);
            Safe.Need(!depth.Following && Get<Grid>("DepthField").Width == 0, "no full-window parallax on a collapsed gallery");
            if (full && PageCount > 1)
            {
                Click(Button("NextDeck"));
                SeekMotion(68);
                var grid = Get<System.Windows.Controls.Primitives.UniformGrid>("Posters");
                var card = (PosterFace)((Button)grid.Children[DeckSize]).Content;
                Safe.Need(card.Title.Opacity < 1 && card.Number.Opacity < 1 && !card.Children[0].HasAnimatedProperties,
                    "page turn animates labels instead of the portrait");
                Click(Button("PrevDeck"));
                StopMotion();
                Safe.Need(posterPage == 0 && card.Number.Opacity == 1, "rapid reverse cancels safely");
            }
            OpenStudio(Studio.Effects);
            Safe.Need(!measuring && Button("EffectsTab").ActualWidth > 0 && Get<Border>("StudioMark").Width > 0, "studio glider is laid out");
            PreviewNavigation(full);
            PreviewFlow(full);
            theme.Motion = false; MotionPolicy();
            Safe.Need(!ambient && !measuring && !depth.Following && !depth.Ticking && motions.Count == 0 && Get<Canvas>("Sparks").Children.Count == 0, "reduced motion cancels all clocks");
            Navigate(Section.Maintenance); PageEntrance(); Sweep(true);
            Safe.Need(motions.Count == 0 && !ambient && curtain.RenderTransform.Value.M11 == 0, "reduced motion never occludes content");
            theme.Motion = true; theme.Eco = true; MotionPolicy();
            Sweep(true);
            Safe.Need(!ambient && !depth.Following && !depth.Ticking && !curtain.RenderTransform.HasAnimatedProperties, "lightweight skips continuous and curtain");
            motionSurface = false; MotionPolicy();
            Console.WriteLine("PASS UI: directional sweeps, tile lock, CTA, mouse-down compression, corner echo and cross-page release, F8 subscription, interruption, switcher, gliders, eco, reduced motion" + (full ? " (full curves exercised)" : " (full motion not available)"));
        }

        // Read both edges of the actual rendered bar, not just its declared width. A
        // stopped clock must leave the same geometry as its last visible frame.
        void CheckMark(string id, bool local = false)
        {
            var track = Get<Panel>(local ? "StudioTabs" : "TopNav");
            var bar = Get<Border>(local ? "StudioMark" : "NavMark");
            var tab = Button(id);
            var left = tab.TranslatePoint(new Point(), track).X;
            var actual = bar.TranslatePoint(new Point(), track).X;
            var right = bar.TranslatePoint(new Point(bar.ActualWidth, 0), track).X;
            Safe.Need(!bar.IsHitTestVisible && tab.ActualWidth > 0 && Math.Abs(actual - left) < .1 &&
                Math.Abs(right - left - tab.ActualWidth) < .1, "marker " + id + ": " + actual + ".." + right + " expected " + left + "+" + tab.ActualWidth);
        }

        void PreviewNavigation(bool full)
        {
            var pane = (FrameworkElement)View.Content;
            var bar = Get<Border>("NavMark");
            Action settle = () => { pane.UpdateLayout(); SeekMotion(600); StopMotion(); pane.UpdateLayout(); };
            settle(); CheckMark("Palette"); CheckMark("EffectsTab", true);
            foreach (var id in new[] { "Station", "Palette", "MusicRoom", "Station", "MusicRoom", "Palette" })
            {
                Click(Button(id)); pane.UpdateLayout(); SeekMotion(320); CheckMark(id);
                StopMotion(); CheckMark(id);
            }
            foreach (var id in new[] { "BrowseTab", "FrameTab", "LooksTab", "EffectsTab", "EffectsTab" })
            {
                Click(Button(id)); pane.UpdateLayout(); SeekMotion(101); CheckMark("Palette");
                settle(); CheckMark(id, true); CheckMark("Palette");
            }
            Click(Button("Palette")); CheckMark("Palette");
            Click(Button("LightMode")); SeekMotion(80); CheckMark("Palette");
            Safe.Need(!Get<Border>("ChapterLine").RenderTransform.HasAnimatedProperties, "color changes never replay page sweeps");
            Click(Button("LightMode")); settle(); CheckMark("Palette");
            if (full)
            {
                var top = Button("MusicRoom");
                ChangeHover(top); Hold(top, new Point(575, 24), true); SeekMotion(55);
                var trace = (Border)top.Template.FindName("trace", top);
                Safe.Need(heldScale.ScaleY < 1 && trace.RenderTransform.Value.M11 == 0 && contactAlpha == null,
                    "tabs have press feedback, no extra trace or reticle");
                ReleasePress(true); Click(top); pane.UpdateLayout(); SeekMotion(104);
                var before = bar.RenderTransform.Value;
                Safe.Need(before.OffsetX > Button("Station").ActualWidth && before.M11 > 1, "lead edge advances ahead of the trailing edge");
                Click(Button("Station")); pane.UpdateLayout(); SeekMotion(0);
                var after = bar.RenderTransform.Value;
                Safe.Need(!Get<Grid>("TransitHead").HasAnimatedProperties && !Get<Border>("ChapterLine").RenderTransform.HasAnimatedProperties,
                    "fast redirection keeps the tab motion without restarting the page sweep");
                Safe.Need(Math.Abs(before.OffsetX - after.OffsetX) < .1 && Math.Abs(before.M11 - after.M11) < .001,
                    "rapid reversal starts at the currently visible edges");
                SeekMotion(74); Click(Button("Palette")); pane.UpdateLayout(); SeekMotion(60);
                motionSurface = false; MotionPolicy(); CheckMark("Palette");
                motionSurface = true; MotionPolicy();
            }
            var prior = theme.Copy();
            Click(Button("BrowseTab")); settle();
            int slot = catalog.Contains(ThemeProfile.FirstOperator) ? ThemeProfile.FirstOperator : 1;
            SelectDesign(slot); pane.UpdateLayout(); SeekMotion(48);
            var veil = Get<Border>("WallVeil");
            if (full) Safe.Need(veil.RenderTransform.Value.M11 > 0 && !veil.IsHitTestVisible, "selection sweep stays in preview lane");
            CheckMark("Palette"); settle();
            Safe.Need(veil.RenderTransform.Value.M11 == 0, "preview sweep clears");
            var layout = Get<ComboBox>("WallLayout");
            foreach (int index in new[] { 1, 2, 0 })
            {
                layout.SelectedIndex = index;
                pane.UpdateLayout(); CheckMark("Palette"); CheckMark("BrowseTab", true);
                Safe.Need(theme.Showcase == (index != 2) && theme.Left == (index == 1) &&
                    Visuals<Border>(layout).Any(b => b.Name == "diagram" && b.ActualWidth > 0), "layout pictogram and position " + index);
            }
            Draw("signal-layout.png", 1236, 790);
            Click(accents[3]); ranges[0].Value = 82; pane.UpdateLayout(); SeekMotion(90);
            CheckMark("Palette"); CheckMark("BrowseTab", true);
            Safe.Need(!mainRail.Shift.HasAnimatedProperties && !mainRail.Span.HasAnimatedProperties,
                "appearance controls do not restart the main indicator");
            theme = prior; posterPage = -1; ApplyLook(); Click(Button("EffectsTab")); settle();
            Draw("signal-compact.png", 940, 540); CheckMark("Palette"); CheckMark("EffectsTab", true);
            Draw("signal-studio.png", 1236, 790); CheckMark("Palette"); CheckMark("EffectsTab", true);
            theme.Eco = true; MotionPolicy(); Click(Button("MusicRoom")); pane.UpdateLayout(); CheckMark("MusicRoom");
            theme.Motion = false; theme.Eco = false; MotionPolicy(); Click(Button("Palette")); pane.UpdateLayout(); CheckMark("Palette");
            theme.Motion = true; MotionPolicy();
            Console.WriteLine("PASS UI: top and studio markers, settled edges, local controls, resize, focus, eco and motion policy" + (full ? ", live reversal" : ""));
        }

        void PreviewFlow(bool full)
        {
            var pane = (FrameworkElement)View.Content;
            StopMotion();
            if (full)
            {
                var tab = Button("Palette");
                Hold(tab, new Point(), true);
                var skin = heldScale;
                SeekMotion(0); ReleasePress(true); SeekMotion(38);
                Safe.Need(skin.ScaleY < .98 && skin.ScaleX < .99, "down/up in one frame still produces a tap");
                SeekMotion(250); StopMotion();
                Safe.Need(skin.ScaleY == 1 && skin.ScaleX == 1, "tap returns to rest");
                CheckMark("Palette");

                var toggle = Get<System.Windows.Controls.Primitives.ToggleButton>("DepthSwitch");
                var dot = (FrameworkElement)toggle.Template.FindName("dot", toggle);
                double x = dot.TranslatePoint(new Point(), toggle).X;
                toggle.IsChecked = toggle.IsChecked != true; Click(toggle); pane.UpdateLayout(); SeekMotion(40);
                double visible = dot.TranslatePoint(new Point(), toggle).X;
                toggle.IsChecked = toggle.IsChecked != true; Click(toggle); pane.UpdateLayout(); SeekMotion(0);
                Safe.Need(Math.Abs(visible - x) > 1 && Math.Abs(visible - dot.TranslatePoint(new Point(), toggle).X) < .1,
                    "fast switch reversal starts on the current dot, not the old endpoint");
                SeekMotion(250); StopMotion();
                Safe.Need(Math.Abs(dot.TranslatePoint(new Point(), toggle).X - x) < .1, "double toggle restores the original position");
                Click(Button("LooksTab")); SeekMotion(32); Click(Button("EffectsTab")); pane.UpdateLayout();
                var hidden = Get<Grid>("LooksPanel");
                Safe.Need(!hidden.HasAnimatedProperties && !hidden.RenderTransform.HasAnimatedProperties, "hidden studio clocks retired");
                StopMotion(); CheckMark("Palette"); CheckMark("EffectsTab", true);
            }

            ToggleSwitcher(); pane.UpdateLayout(); SeekMotion(35);
            var query = Get<TextBox>("SwitchQuery");
            var panel = Get<Border>("CommandPanel");
            var origin = query.TranslatePoint(new Point(), panel);
            if (full) Safe.Need(navigation.Last().Opacity < .5, "opening stagger present");
            foreach (var text in new[] { "g", "ga", "gam", "game", "xyz!", "", "体检" })
            {
                query.Text = text; pane.UpdateLayout();
                Safe.Need(navigation.All(b => b.Opacity == 1 && !b.RenderTransform.HasAnimatedProperties) &&
                    query.TranslatePoint(new Point(), panel) == origin && panel.ActualHeight == 450,
                    "filtering never replays tile entrances or moves the query box: " + text);
                Safe.Need((Get<StackPanel>("SwitchEmpty").Visibility == Visibility.Visible) == (text == "xyz!"), "empty-state accuracy");
            }
            Safe.Need(Label("SwitchHelp").Text.Contains("环境体检"), "Enter hint names the actual first result");
            ToggleSwitcher();
            Safe.Need(!panel.HasAnimatedProperties && !panel.RenderTransform.HasAnimatedProperties && !Switching, "command panel settles on close");
            ToggleSwitcher(); StopMotion(); Draw("flow-switch.png", 940, 540);
            query.Text = "体检"; Draw("flow-filter.png", 940, 540);
            Click(navigation[(int)Section.Health]); pane.UpdateLayout(); SeekMotion(55);
            var page = (DockPanel)Get<ContentControl>("ToolsBody").Content;
            if (full) Safe.Need(page.Children[0].HasAnimatedProperties && !Get<ContentControl>("ToolsBody").HasAnimatedProperties,
                "tool page entrance leaves the document fully readable");
            StopMotion(); RenderSection(); pane.UpdateLayout();
            Safe.Need(motions.Count == 0, "refresh does not replay page, heading or empty state");
            CheckMark("Station");
            Navigate(Section.Themes); pane.UpdateLayout(); StopMotion(); CheckMark("Palette");
            theme.Motion = false; MotionPolicy(); ToggleSwitcher(); query.Text = "game"; ToggleSwitcher();
            Safe.Need(motions.Count == 0 && !Switching, "static switcher honors reduced motion");
            theme.Motion = true; MotionPolicy();
            Console.WriteLine("PASS UI: FLOW tap, switch reversal, hidden tab cleanup, anchored search, same-page refresh and reduced motion");
        }

        public void PreviewAura()
        {
            theme = new ThemeProfile { Style = catalog[0], Light = true, Left = false, Motion = true, Particles = 0 };
            preferStill = true;
            ApplyLook(); Navigate(Section.Maintenance);
            motionSurface = true; MotionPolicy();
            Draw("aura-home.png", 1236, 790);
            var rim = Get<System.Windows.Shapes.Rectangle>("DepthRim");
            var prism = Get<System.Windows.Shapes.Rectangle>("DepthPrism");
            var art = Get<System.Windows.Shapes.Rectangle>("Terrain");
            var source = art.Fill;
            var curtain = Get<Border>("Curtain");
            var badge = Get<StackPanel>("BootBadge");
            var edge = Get<Border>("BootEdge");
            bool full = Live && !Economy;
            if (full)
            {
                Safe.Need(rim.HasAnimatedProperties && prism.HasAnimatedProperties && rim.Fill.IsFrozen && prism.Fill.IsFrozen &&
                    !Get<Grid>("DepthField").IsHitTestVisible, "noninteractive, cached edge lights");
                depth.Aim(new Point(0,0), Get<Grid>("Stage").RenderSize); depth.Step(32);
                Safe.Need(rim.RenderTransform.Value.OffsetX < 0 && prism.RenderTransform.Value.OffsetX > 0 &&
                    art.Fill == source && art.RenderTransform.Value.IsIdentity, "opposite optical planes, stable framing");
                depth.Recenter();
                ToggleDepth();
                Safe.Need(!rim.HasAnimatedProperties && !prism.HasAnimatedProperties && !depth.Ticking &&
                    rim.Visibility == Visibility.Collapsed && prism.RenderTransform.Value.IsIdentity, "F7 stops both strips");
                ToggleDepth();
                // Seek after the layout/render dispatcher turn, not before its clock tick.
                Draw("aura-boot.png", 1236, 790, () => {
                    PageEntrance(1, true); SeekMotion(162);
                    Safe.Need(curtain.RenderTransformOrigin.X == 1 && badge.Opacity > .9 && !curtain.IsHitTestVisible &&
                        !Get<Grid>("TransitHead").HasAnimatedProperties, "right opening with independent badge");
                });
                SeekMotion(410);
                double scale = curtain.RenderTransform.Value.M11;
                Safe.Need(scale > 0 && scale < 1 && badge.Opacity == 0 && edge.RenderTransform.Value.OffsetX > 0,
                    "shutter timing: scale=" + scale + ", badge=" + badge.Opacity + ", edge=" + edge.RenderTransform.Value.OffsetX);
                SkipBoot();
                Safe.Need(curtain.RenderTransform.Value.M11 == 0 && edge.Opacity == 0 && badge.Opacity == 0 &&
                    Get<StackPanel>("CoverInfo").Opacity == 1, "input immediately clears the shutter");
                StopMotion();
                theme.Left = true; theme.Light = false; ApplyLook();
                Draw("aura-left.png", 940, 540);
                PageEntrance(-1, true); SeekMotion(410);
                Safe.Need(curtain.RenderTransformOrigin.X == 0 && DockPanel.GetDock(Get<Grid>("Gallery")) == Dock.Left &&
                    Math.Abs(edge.RenderTransform.Value.OffsetX + 5 - Get<Grid>("Gallery").Width * scale) < .1,
                    "left and right opening match the selected side");
                Navigate(Section.Themes);
                Safe.Need(!curtain.RenderTransform.HasAnimatedProperties && !rim.HasAnimatedProperties && !prism.HasAnimatedProperties,
                    "navigation retires the opening and light clocks");
            }
            theme.Eco = true; MotionPolicy(); Navigate(Section.Maintenance); PageEntrance(1, true);
            Safe.Need(!rim.HasAnimatedProperties && !prism.HasAnimatedProperties && !curtain.RenderTransform.HasAnimatedProperties,
                "economy skips ambient light and boot");
            motionSurface = false; MotionPolicy();
            Console.WriteLine("PASS UI: AURA " + (full ? "left/right shutter, input skip, stable art, F7, navigation, economy" : "reduced motion"));
        }

        public void PreviewSnap()
        {
            theme = new ThemeProfile { Style = 1, Motion = true, Light = true, Particles = 0 };
            ApplyLook(); Navigate(Section.Companion);
            Draw("snap-compact.png", 940, 540);
            var pane = (FrameworkElement)View.Content;
            var view = Get<ScrollViewer>("CompanionViewport");
            var add = Button("AddMusic");
            motionSurface = true; MotionPolicy();
            if (Live && !Economy)
            {
                ChangeHover(add); SeekMotion(95);
                var edge = (Border)add.Template.FindName("trace", add);
                var stroke = (ScaleTransform)edge.RenderTransform;
                Safe.Need(stroke.ScaleX > 0 && stroke.ScaleX < 1, "hover edge draws locally");
                add.IsEnabled = false; StopMotion(); add.IsEnabled = true;
                Safe.Need(hovered == null && stroke.ScaleX == 0, "disabled target clears the hover stroke");
                Hold(add, new Point(), true); SeekMotion(0); ReleasePress(true);
                var skin = (ScaleTransform)((Grid)add.Template.FindName("chrome", add)).RenderTransform;
                SeekMotion(38); Safe.Need(skin.ScaleY < .98, "same-frame tap compresses");
                SeekMotion(150); Safe.Need(skin.ScaleY > 1 && skin.ScaleY < 1.009, "small rebound");
                double prior = skin.ScaleY;
                Hold(add, new Point(), true); SeekMotion(0);
                Safe.Need(Math.Abs(prior - skin.ScaleY) < .0001, "second press uses the current scale");
                ReleasePress(false); StopMotion(); CheckMark("MusicRoom");
            }
            Safe.Need(view.ScrollableHeight > 64 && StartWheel(view, 48) && StartWheel(view, 48), "wheel accumulates notches");
            StepWheel(.4); pane.UpdateLayout();
            double shown = view.VerticalOffset;
            Safe.Need(shown > 48 && shown < 96 && StartWheel(view, -48) && wheelTarget < shown, "reverse from displayed offset");
            StepWheel(1); pane.UpdateLayout();
            Safe.Need(wheelView == null && Math.Abs(view.VerticalOffset - (shown - 48)) < 1, "wheel settles and unsubscribes");
            StartWheel(view, 48); Click(Button("Palette")); pane.UpdateLayout(); StopMotion(); CheckMark("Palette");
            Safe.Need(wheelView == null, "page switch interrupts scrolling");
            var dialog = BuildDialog("操作确认", Paragraph("仅用于离屏检查，未连接设备。"), "确认", 450, 338);
            DrawDialog(dialog, "snap-dialog.png");
            var returnLayer = Get<Grid>("DialogReturn");
            RetractDialog(new Rect(10,10,450,338));
            if (Live && !Economy)
            {
                SeekMotion(65);
                Safe.Need(!returnLayer.IsHitTestVisible && returnLayer.Opacity > 0 &&
                    ((ScaleTransform)returnLayer.RenderTransform).ScaleX < 1, "decorative return only");
            }
            theme.Eco = true; MotionPolicy(); RetractDialog(new Rect(10,10,450,338));
            Safe.Need(returnLayer.Opacity == 0 && !returnLayer.HasAnimatedProperties, "eco mode retires the return layer");
            motionSurface = false; MotionPolicy();
            Console.WriteLine("PASS UI: SNAP scroll reversal, page interruption, marks, dialog and economy" +
                (CanAnimate && RenderTier >= 2 ? ", hover, re-press and corner clocks" : ", reduced motion"));
        }

        public void PreviewPlus()
        {
            var pane = (FrameworkElement)View.Content;
            theme = new ThemeProfile { Style = catalog[0], Light = true, Left = false, Motion = true, Particles = 1 };
            ApplyLook(); Navigate(Section.Themes);
            Draw("plus-catalog.png", 1236, 790);
            var active = theme.Copy();
            var original = Original;
            var sky = Get<System.Windows.Shapes.Rectangle>("Sky");
            var current = sky.Fill;
            var plate = ColorOf("Plate");
            var posters = Get<System.Windows.Controls.Primitives.UniformGrid>("Posters");
            for (int i = 0; i < 5; ++i) Click((Button)posters.Children[0]);
            Safe.Need(Original == original && sky.Fill == current && ColorOf("Plate") == plate, "picking the same poster never rebinds the scene");
            if (PageCount > 1)
            {
                Click(Button("NextDeck")); Draw("plus-locate.png", 940, 540);
                Safe.Need(Button("FindPoster").Visibility == Visibility.Visible && Button("FindPoster").ActualWidth > 55, "locate affordance when outside the chosen page");
                Click(Button("FindPoster"));
                Safe.Need(posterPage == 0 && theme.SameAs(active) && Button("FindPoster").Visibility == Visibility.Collapsed, "locating a wallpaper is not selection or save");
            }
            motionSurface = true; MotionPolicy();
            var layer = Get<Canvas>("Sparks");
            UIElement first = Live ? layer.Children[0] : null;
            foreach (string tab in new[] { "EffectsTab", "BrowseTab", "FrameTab" }) { Click(Button(tab)); pane.UpdateLayout(); StopMotion(); }
            var mask = Get<Border>("FrostMask").OpacityMask;
            var canvas = ColorOf("Canvas");
            var accent = ColorOf("Blue");
            var paper = sky.Fill;
            Click(accents[3]);
            Safe.Need(theme.Accent == 3 && ColorOf("Blue") != accent && ColorOf("Canvas") == canvas && sky.Fill == paper &&
                Label("SampleLabel").Text.Contains("固定强调色"), "accent updates controls but not the wallpaper");
            Click(accents[0]);
            ranges[0].Value = 90;
            Safe.Need((!Live || layer.Children[0] == first) && mask == Get<Border>("FrostMask").OpacityMask && Original == original,
                "changing the pane and opacity leaves the background particle clocks, mask and source alone");
            ranges[0].Value = active.Opacity;
            ApplyLook();
            Safe.Need(!Live || layer.Children[0] == first, "palette refresh keeps the particle field");
            var kind = Get<ComboBox>("ParticleKind");
            kind.SelectedIndex = 2;
            Safe.Need(!Live || layer.Children[0] != first, "changing the particle effect replaces the field");
            kind.SelectedIndex = active.Particles;
            Click(Button("FrameMode"));
            Safe.Need(theme.SameAs(active) && !Get<DockPanel>("FrameProof").IsHitTestVisible, "proof never saves or captures pointer input");
            motionSurface = false; MotionPolicy();
            var layout = Get<ComboBox>("WallLayout");
            foreach (var size in new[] { new Size(1236,790), new Size(940,540) })
            {
                foreach (bool left in new[] { false, true })
                {
                    layout.SelectedIndex = left ? 1 : 0;
                    var suffix = (left ? "left" : "right") + (size.Width < 1000 ? "-small" : "") + ".png";
                    Draw("plus-proof-" + suffix, (int)size.Width, (int)size.Height);
                    var view = Get<ScrollViewer>("ThemeViewport");
                    var hint = Label("FrameHint");
                    Safe.Need(hint.TranslatePoint(new Point(0, hint.ActualHeight), view).Y <= view.ActualHeight + 1,
                        "framing hint above the footer: " + suffix);
                    var lane = Get<Grid>("ProofLane");
                    var proof = Get<System.Windows.Shapes.Rectangle>("ProofArt").Fill;
                    Safe.Need(proof != null && proof.IsFrozen && DockPanel.GetDock(lane) == (left ? Dock.Left : Dock.Right) &&
                        lane.ActualWidth > 300 && !Button("Apply").IsEnabled, "proof side, immutable crop and read-only actions");
                    var width = lane.ActualWidth;
                    Navigate(Section.Maintenance); Draw("plus-hub-" + suffix, (int)size.Width, (int)size.Height);
                    var gallery = Get<Grid>("Gallery");
                    Safe.Need(Math.Abs(gallery.ActualWidth - width) < 1 && DockPanel.GetDock(gallery) == DockPanel.GetDock(lane) &&
                        Get<System.Windows.Shapes.Rectangle>("Terrain").Fill == proof, "hub and proof share exact art and dimensions: " + suffix);
                    Navigate(Section.Themes);
                }
            }
            layout.SelectedIndex = 2; pane.UpdateLayout();
            Safe.Need(!Button("FrameMode").IsEnabled && Get<DockPanel>("FrameProof").Visibility == Visibility.Collapsed &&
                sky.Fill == Get<System.Windows.Shapes.Rectangle>("EditorSurface").Fill, "full bleed has no artificial split");
            layout.SelectedIndex = 0; pane.UpdateLayout();
            if (Original != null)
            {
                var map = stationPlate.Back; var art = stationPlate.Front;
                originX = originY = 0; DragFrame(new Vector(.10 * travel.X, -.20 * travel.Y));
                Safe.Need(theme.PanX == 10 && theme.PanY == -20 && stationPlate.Back == map && stationPlate.Front != art,
                    "two-axis proof drag keeps the stationary map and changes the crop");
            }
            Click(Button("FrameMode"));
            Navigate(Section.Maintenance); pane.UpdateLayout();
            var tile = PreviewTile();
            var mark = Visuals<Grid>(tile).Single(t => t.Name == "TileLock");
            motionSurface = true; MotionPolicy();
            tile.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
            SeekMotion(230);
            if (Live && !Economy) Safe.Need(mark.Opacity == 1, "hub hover latched");
            Navigate(Section.Themes); Navigate(Section.Maintenance); pane.UpdateLayout(); StopMotion();
            Safe.Need(tile == PreviewTile() && mark.Opacity == 0, "reused hub drops the old hover latch even without MouseLeave");
            stale = true; RenderSection(); pane.UpdateLayout();
            Safe.Need(Visuals<TextBlock>(stationPage).Any(t => t.Text.Contains("目标未就绪")), "reused hub gets fresh blocked status");
            stale = false; RenderSection(); pane.UpdateLayout();
            Safe.Need(!Visuals<TextBlock>(stationPage).Any(t => t.Text.Contains("目标未就绪")), "blocked text never leaks across refresh");
            motionSurface = false; MotionPolicy();
            Console.WriteLine("PASS UI: FLOW+ identical proof and hub crops, selected wallpaper locator, non-restarting layers, fresh status and hover reset");
        }

        public void PreviewScaleAndHost()
        {
            // Keep the application Window uninitialized. Only its content goes to
            // the native test surface, so no shell hook, drive refresh or input focus.
            var pane = (Border)View.Content;
            View.Content = null;
            pane.Resources.MergedDictionaries.Add(View.Resources);
            pane.UseLayoutRounding = true;
            TextBlock.SetFontFamily(pane, View.FontFamily);
            TextBlock.SetFontSize(pane, View.FontSize);
            TextOptions.SetTextFormattingMode(pane, TextFormattingMode.Display);
            theme = new ThemeProfile { Style = 1, Left = false, Motion = true, Particles = 0, Light = true };
            ApplyLook(); Navigate(Section.Maintenance);
            Action<int, int> fit = (w,h) => {
                LayoutNavigation(w);
                pane.Width = w; pane.Height = h;
                pane.Measure(new Size(w,h)); pane.Arrange(new Rect(0,0,w,h)); pane.UpdateLayout();
                var top = Get<StackPanel>("TopNav");
                Safe.Need(top.TranslatePoint(new Point(top.ActualWidth, 0), Get<StackPanel>("TopCommands")).X <= 1,
                    "scaled title bar stays clear of window commands");
                CheckMark(TopTab);
            };
            foreach (double scale in new[] { 1, 1.25, 1.5 })
            {
                VisualTreeHelper.SetRootDpi(pane, new DpiScale(scale,scale));
                foreach (int width in new[] { 940, 1090, 1236 })
                {
                    Click(Button("Station")); fit(width, width == 940 ? 540 : 790);
                    Safe.Need(Get<ScrollViewer>("ToolViewport").ScrollableHeight < 1 && PreviewTile().ActualWidth > 110, "hub is reachable at " + scale);
                    Click(Button("Palette")); Click(Button("FrameTab")); fit(width, 790); CheckMark("FrameTab", true);
                    Click(Button("MusicRoom")); fit(width, 790);
                }
                Safe.Need(VisualTreeHelper.GetDpi(pane).DpiScaleX == scale, "simulated root DPI applied");
            }
            VisualTreeHelper.SetRootDpi(pane, new DpiScale(1,1));
            var options = new HwndSourceParameters("SwitchPack synthetic surface", 1236, 790) {
                WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x08000080 };
            using (var source = new HwndSource(options))
            {
                source.RootVisual = pane;
                Safe.Need(source.Handle != IntPtr.Zero && PresentationSource.FromVisual(pane) == source &&
                    PresentationSource.FromVisual(View) == null && !timer.IsEnabled, "hidden native test host only");
                Click(Button("Station")); fit(1236, 790);
                motionSurface = true; MotionPolicy();
                for (int i=0; i<4; i++)
                    foreach (var name in new[] { "Palette", "MusicRoom", "Station" })
                    {
                        Click(Button(name)); pane.UpdateLayout();
                        if (name == "Palette") { Click(Button("EffectsTab")); Click(Button("BrowseTab")); }
                    }
                Click(Button("Palette")); pane.UpdateLayout();
                if (Live && !Economy) Safe.Need(mainRail.Shift.HasAnimatedProperties, "hidden host starts a real rail clock");
                // Let the dispatcher advance real WPF clocks without any synthetic seeking.
                var frame = new DispatcherFrame();
                var end = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(850) };
                end.Tick += (s,e) => { end.Stop(); frame.Continue = false; };
                end.Start(); Dispatcher.PushFrame(frame);
                pane.UpdateLayout(); CheckMark("Palette"); CheckMark("BrowseTab", true);
                Safe.Need(!mainRail.Shift.HasAnimatedProperties && !studioRail.Shift.HasAnimatedProperties && !timer.IsEnabled,
                    "real-time indicator clocks retired without device or render hooks");
                motionSurface = false; MotionPolicy(); source.RootVisual = null;
            }
            pane.Resources.MergedDictionaries.Remove(View.Resources);
            View.Content = pane;
            Console.WriteLine("PASS UI: FLOW+ 100/125/150% root DPI, 940/1090/1236 widths, hidden HWND, 13 main switches and real clock settlement");
        }

        void PreviewDepth(bool full)
        {
            var stage = Get<Grid>("Stage");
            var plate = Get<System.Windows.Shapes.Rectangle>("Terrain");
            var front = Get<System.Windows.Shapes.Rectangle>("DepthLens");
            var light = Get<System.Windows.Shapes.Rectangle>("DepthLight");
            var gauges = Get<Grid>("DepthGauges");
            var image = plate.Fill;
            var contours = depth.Atlas.Fill;
            Safe.Need(depth.Following == full && !depth.Ticking && !Get<Grid>("DepthField").IsHitTestVisible,
                "depth starts idle and allows clicks through");
            if (full)
            {
                var button = PreviewCTA();
                var origin = button.TranslatePoint(new Point(), stage);
                Action<int> step = fps => { for (int i = 0; i < fps; ++i) depth.Step(1000.0 / fps); };
                var edge = new Point(stage.ActualWidth * 2, stage.ActualHeight * 2);
                depth.Aim(edge, stage.RenderSize);
                Safe.Need(depth.Ticking && front.RenderTransform.Value.IsIdentity, "input only updates destination");
                depth.Step(1000.0 / 60);
                double early = front.RenderTransform.Value.OffsetX;
                Safe.Need(early < 0 && early > -42 && depth.Atlas.RenderTransform.Value.OffsetX > 0, "damped opposing planes");
                step(60);
                Safe.Need(!depth.Ticking && depth.Atlas.RenderTransform.Value.OffsetX == 14 && light.RenderTransform.Value.OffsetX == 28 &&
                    gauges.RenderTransform.Value.OffsetY == -8 && front.RenderTransform.Value.OffsetX == -42 &&
                    Get<Grid>("DepthParticles").RenderTransform == front.RenderTransform, "bounded travel; no idle callback");
                Safe.Need(plate.RenderTransform.Value.IsIdentity && plate.Fill == image && depth.Atlas.Fill == contours &&
                    button.TranslatePoint(new Point(), stage) == origin, "no bitmap rebuild, artwork motion or button shift");
                depth.Aim(new Point(), stage.RenderSize);
                depth.Step(16);
                depth.Aim(edge, stage.RenderSize);
                depth.Step(16);
                depth.Aim(new Point(), stage.RenderSize);
                step(144);
                Safe.Need(!depth.Ticking && front.RenderTransform.Value.OffsetX == 42, "rapid reversal settles at 144 Hz");
                depth.Recenter(); depth.Step(16);
                Safe.Need(front.RenderTransform.Value.OffsetX > 0 && front.RenderTransform.Value.OffsetX < 42, "smooth return");
                step(60);
                Safe.Need(!depth.Ticking && front.RenderTransform.Value.IsIdentity && depth.Atlas.RenderTransform.Value.IsIdentity,
                    "leave returns exactly to origin");
                depth.Aim(edge, stage.RenderSize); depth.Step(16);
                ToggleDepth();
                Safe.Need(!depth.Ticking && !depth.Following && front.Visibility == Visibility.Collapsed && front.RenderTransform.Value.IsIdentity,
                    "F7 cancels and releases active planes");
                ToggleDepth(); depth.Aim(edge, stage.RenderSize); depth.Step(16);
                motionSurface = false; MotionPolicy();
                Safe.Need(!depth.Ticking && !depth.Following && light.RenderTransform.Value.IsIdentity, "deactivation releases render callback");
                motionSurface = true; MotionPolicy();
                Safe.Need(depth.Following && !depth.Ticking, "offscreen reactivation resumes without sampling the system pointer");
            }
            Console.WriteLine("PASS UI: pointer depth, damping, reversal, center, stable hit regions, F7, warning and focus policy" + (full ? " (60/144 Hz steps)" : " (reduced mode)"));
        }

        void SeekRelay(double ms)
        {
            foreach (var track in depth.Scene.Tracks)
            {
                track.Controller.Pause();
                track.Controller.SeekAlignedToLastTick(TimeSpan.FromMilliseconds(ms), TimeSeekOrigin.BeginTime);
            }
        }

        void EnterChen()
        {
            theme = new ThemeProfile { Style = ThemeProfile.FirstOperator, Left = true, Light = true, Motion = true, Opacity = 100, Particles = 0 };
            ApplyLook(); StopMotion();
        }

        void PreviewRelay(bool full)
        {
            var baseline = theme.Copy();
            var stage = Get<Canvas>("RelayStage");
            var drift = Get<Grid>("AtlasDrift").RenderTransform;
            var still = Get<System.Windows.Shapes.Rectangle>("Terrain");
            var toggle = Button("RelayToggle");
            Safe.Need(stage.Visibility == Visibility.Collapsed && toggle.Visibility == Visibility.Collapsed &&
                drift.HasAnimatedProperties == full, "no operator animation on a classic background");
            EnterChen();
            var rig = depth.Scene;
            if (rig == null)
            {
                ToggleRelay();
                Safe.Need(!preferStill && stage.Visibility == Visibility.Collapsed && toggle.Visibility == Visibility.Collapsed &&
                    still.Visibility == Visibility.Visible && still.Fill != null, "absent or invalid atlas leaves a usable still");
                Console.WriteLine("PASS UI: F6 relay static fallback (no valid local atlas)");
            }
            else
            {
                var snapshot = theme.Copy();
                var original = Original;
                Safe.Need(stage.Visibility == Visibility.Visible && !stage.IsHitTestVisible && stage.Children.Count == 1 &&
                    still.Visibility == Visibility.Collapsed && (rig.Tracks.Count > 0) == full, "default Chen layered scene, no double exposure");
                // Seek after dispatching Render; a new Pause() can take one tick to take effect.
                Draw("relay-day.png", 1600, 990, () => SeekRelay(1120));
                var root = (Canvas)stage.Children[0];
                var horizon = (Canvas)root.Children[0]; var body = (Canvas)root.Children[1];
                var face = (Canvas)body.Children[3];
                var eyes = (Canvas)face.Children[1];
                var strip = (Image)eyes.Children[0];
                var lids = (TranslateTransform)strip.RenderTransform;
                var texture = strip.Source;
                Safe.Need(eyes.ClipToBounds && eyes.Children.Count == 1 && face.Children.Count == 2 && texture.IsFrozen,
                    "single cached eye strip with no overlapping iris overlays");
                if (full)
                {
                    Safe.Need(lids.X == 0 && !face.RenderTransform.Value.IsIdentity && !body.RenderTransform.Value.IsIdentity, "open eyes, head and torso move separately");
                    Draw("relay-blink.png", 1236, 790, () => SeekRelay(1550));
                    Safe.Need(eyes.Width - lids.X == strip.Width, "blink reaches the final, fully closed cel");
                    int previous = 0;
                    for (int ms = 1450; ms <= 1680; ++ms)
                    {
                        SeekRelay(ms);
                        double index = -lids.X / 84;
                        Safe.Need(index == Math.Floor(index) && index >= 0 && index <= 15 &&
                            (ms <= 1550 ? index >= previous : index <= previous) && Math.Abs(index - previous) <= 1,
                            "blink advances one aligned cel at a time without reversals");
                        previous = (int)index;
                    }
                    Safe.Need(previous == 0 && strip.Source == texture, "eye reopens without redecoding");
                    for (int ms = 1700; ms <= 5350; ms += 25)
                    {
                        SeekRelay(ms);
                        Safe.Need(lids.X == 0, "no repeated double blink");
                    }
                    SeekRelay(2050);
                    double before = body.RenderTransform.Value.OffsetX;
                    depth.Aim(new Point(), Get<Grid>("Stage").RenderSize);
                    for (int i = 0; i < 72; i++) depth.Step(1000.0 / 60);
                    Safe.Need(!depth.Ticking && body.RenderTransform.Value.OffsetX > before && horizon.RenderTransform.Value.OffsetX < 0 &&
                        strip.Source == texture, "opposing depth without redecoding");
                    ToggleDepth();
                    Safe.Need(lids.HasAnimatedProperties && !depth.Following && !drift.HasAnimatedProperties &&
                        Math.Abs(body.RenderTransform.Value.OffsetX - before) < .001, "F7 leaves breathing alone");
                    ToggleDepth();
                    SeekRelay(5530);
                    Safe.Need(lids.X < 0, "second blink after a full rest");
                    motionSurface = false; MotionPolicy();
                    Safe.Need(rig.Tracks.Count == 0 && lids.X == 0 && !lids.HasAnimatedProperties && body.RenderTransform.Value.IsIdentity, "blur mid-blink restores open eyes");
                    motionSurface = true; MotionPolicy();
                    Safe.Need(rig.Tracks.Count > 0, "reactivation");
                }
                theme.Light = false; ApplyLook(); StopMotion();
                Draw("relay-night.png", 1236, 790, () => SeekRelay(3200));
                Draw("relay-small.png", 940, 540, () => SeekRelay(720));
                theme.Eco = true; MotionPolicy();
                Safe.Need(rig.Tracks.Count == 0 && !lids.HasAnimatedProperties && lids.X == 0, "lightweight still");
                theme.Eco = false; theme.Motion = false; MotionPolicy();
                Safe.Need(rig.Tracks.Count == 0 && stage.Visibility == Visibility.Visible, "reduced motion still");
                theme.Motion = true; theme.Light = true; ApplyLook();
                Click(toggle); StopMotion();
                Safe.Need(preferStill && theme.SameAs(snapshot) && stage.Visibility == Visibility.Collapsed && rig.Tracks.Count == 0 &&
                    still.Visibility == Visibility.Visible && Original == original && still.RenderTransform.Value.IsIdentity, "F6 restores HD without changing settings");
                Navigate(Section.Themes); ToggleRelay(); Navigate(Section.Maintenance); StopMotion();
                Safe.Need(preferStill && stage.Visibility == Visibility.Collapsed, "session choice survives navigation");
                ToggleRelay(); StopMotion();
                Safe.Need(!preferStill && stage.Visibility == Visibility.Visible && strip.Source == texture, "F6 reuses the local atlas");
                theme.Showcase = false; theme.Left = false; ApplyLook(); ToggleRelay();
                Safe.Need(!preferStill && toggle.Visibility == Visibility.Collapsed && rig.Tracks.Count == 0 &&
                    Get<System.Windows.Shapes.Rectangle>("Sky").Fill != null, "full bleed wallpaper stays static");
                theme.Showcase = true; ApplyLook(); StopMotion();
                Draw("relay-right.png", 1236, 790, () => SeekRelay(3800));
                Navigate(Section.Themes);
                Safe.Need(stage.Visibility == Visibility.Collapsed && rig.Tracks.Count == 0, "leaving hub stops the animation");
                Navigate(Section.Maintenance);
                Console.WriteLine("PASS UI: F6 Chen layers, 16-cel blink, open on interruption, F7, focus, economy, HD restore, right and full-bleed" + (full ? " (full)" : " (reduced mode)"));
            }
            theme = baseline; posterPage = -1; ApplyLook(); StopMotion();
            Draw("motion-home.png", 1236, 790);
        }

        static void SaveFrame(FrameworkElement pane, int width, int height, string path, int i)
        {
            var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            image.Render(pane);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var file = File.Create(Path.Combine(path, i.ToString("D3") + ".png"))) encoder.Save(file);
        }

        // Synthetic pointer path, independent of the physical cursor. No user profiles or device data.
        void CaptureDepth(FrameworkElement pane, bool relay)
        {
            const int fps = 60;
            if (relay)
            {
                EnterChen();
                Safe.Need(depth.Scene != null && depth.Scene.Tracks.Count > 0 &&
                    Get<System.Windows.Shapes.Rectangle>("Terrain").Visibility == Visibility.Collapsed, "capture needs the local layered atlas");
            }
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, (relay ? "relay-" : "depth-") + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(path);
            Console.WriteLine("Frames: " + path);
            var stage = Get<Grid>("Stage");
            var plane = Get<Canvas>("TouchPlane");
            var shift = new TranslateTransform();
            var pointer = new System.Windows.Shapes.Path { Stroke = Brushes.Black, StrokeThickness = 1.8, Fill = Brushes.White,
                Data = Geometry.Parse("M1,1 L1,25 L7,19 L12,30 L17,27 L12,17 L22,17 Z"), RenderTransform = shift };
            plane.Children.Add(pointer);
            var route = new[] { new Point(.5,.5), new Point(.04,.12), new Point(.94,.80), new Point(.07,.83),
                new Point(.42,.12), new Point(1.02,.44) };
            for (int i = 0; i < fps * 6; ++i)
            {
                int segment = i / fps;
                if (segment + 1 < route.Length)
                {
                    double u = .5 - .5 * Math.Cos(Math.PI * (i % fps) / fps);
                    var pos = route[segment] + u * (route[segment + 1] - route[segment]);
                    var point = new Point(pos.X * stage.ActualWidth, pos.Y * stage.ActualHeight);
                    depth.Aim(point, stage.RenderSize);
                    var tip = stage.TranslatePoint(point, plane);
                    shift.X = tip.X; shift.Y = tip.Y;
                }
                else { pointer.Visibility = Visibility.Collapsed; depth.Recenter(); }
                depth.Step(1000.0 / fps);
                if (relay) SeekRelay(i * 1000.0 / fps);
                pane.UpdateLayout();
                SaveFrame(pane, 1236, 790, path, i);
            }
            Safe.Need(!depth.Ticking, "capture ends at rest");
            plane.Children.Remove(pointer);
        }

        void CaptureMotion(FrameworkElement pane)
        {
            const int width = 1236, height = 790, fps = 30;
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "motion-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(path);
            Console.WriteLine("Frames: " + path);
            // Position the vector illustration on the right for this offline demo only.
            theme.Left = false; ApplyLook(); pane.UpdateLayout();
            Button cta = PreviewCTA();
            Action begin = () => { StopMotion(); pane.UpdateLayout(); };
            Button tile = null;
            for (int i = 0, epoch = 0; i < 360; ++i)
            {
                switch (i)
                {
                    case 0: begin(); PageEntrance(); Sweep(true); epoch = i; break;
                    case 28: begin(); cta.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent }); epoch = i; break;
                    case 39: begin(); Hold(cta, cta.TranslatePoint(new Point(cta.ActualWidth - 45, cta.ActualHeight * .5), Get<Canvas>("TouchPlane")), true); epoch = i; break;
                    case 44: ReleasePress(true); begin(); Navigate(Section.Games); epoch = i; break;
                    case 76: begin(); ToggleSwitcher(); epoch = i; break;
                    case 99: begin(); Get<TextBox>("SwitchQuery").Text = "体检"; epoch = i; break;
                    case 113:
                        begin();
                        var target = navigation[(int)Section.Health];
                        Hold(target, target.TranslatePoint(new Point(46, 27), Get<Canvas>("TouchPlane")), true);
                        epoch = i; break;
                    case 117: ReleasePress(true); begin(); ToggleSwitcher(); Navigate(Section.Health); epoch = i; break;
                    case 131: ClearContact(); break;
                    case 143: begin(); theme.Light = false; ApplyLook(); Navigate(Section.Home); Simulated(true); epoch = i; break;
                    case 168: begin(); Navigate(Section.Maintenance); epoch = i; break;
                    case 192:
                        begin(); tile = PreviewTile();
                        tile.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent }); epoch = i; break;
                    case 207:
                        begin(); tile.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent }); epoch = i; break;
                    case 218:
                    case 246:
                        begin();
                        var arrow = Button(i == 218 ? "NextCover" : "PreviousCover");
                        Hold(arrow, arrow.TranslatePoint(new Point(18, 18), Get<Canvas>("TouchPlane")), true);
                        epoch = i; break;
                    case 223:
                    case 251:
                        ReleasePress(true); begin(); StepCover(i == 223 ? 1 : -1); epoch = i; break;
                    case 237:
                    case 265: ClearContact(); break;
                    case 272: case 295: case 314: case 318: case 323: case 329:
                        var tab = Button(i == 272 || i == 318 ? "Palette" : i == 295 || i == 323 ? "MusicRoom" : "Station");
                        Hold(tab, new Point(), true, true); ReleasePress(true); Click(tab); epoch = i; break;
                    case 284: Click(Button("EffectsTab")); epoch = i; break;
                }
                ((Border)pane).Background = View.Background;
                pane.UpdateLayout();
                double ms = (i - epoch) * 1000.0 / fps;
                SeekMotion(ms);
                SeekContact(ms);
                if (i == 58) ClearContact();
                SaveFrame(pane, width, height, path, i);
            }
            StopMotion();
        }
    }
}
