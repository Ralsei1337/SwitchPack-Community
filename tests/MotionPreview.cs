using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
                tile.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
                StopMotion();
                Safe.Need(light.Opacity == 0 && marker.Opacity == 0, "no stuck tile or highlight");
            }
            cta.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseLeaveEvent });
            if (full)
            {
                Hold(cta, new Point(810, 235), true);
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
                theme.Showcase = true; ApplyLook();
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
            Button cta = PreviewCTA();
            Action begin = () => { StopMotion(); pane.UpdateLayout(); };
            Button tile = null;
            for (int i = 0, epoch = 0; i < 282; ++i)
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
                    case 143: begin(); theme.Light = false; ApplyLook(); Navigate(Section.Home); epoch = i; break;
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
