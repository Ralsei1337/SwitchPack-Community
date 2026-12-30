using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SwitchPack
{
    // Only transforms, opacity and small local primitives are animated. Stable properties hold
    // the final state, so losing focus, changing policy or cancelling a transition is safe.
    partial class Shell
    {
        static KeySpline Curve(double x, double y, double x2, double y2)
        {
            var curve = new KeySpline(x, y, x2, y2);
            curve.Freeze();
            return curve;
        }
        static readonly KeySpline Decel = Curve(.22, 1, .36, 1), Snap = Curve(.35, 0, .25, 1),
            Hero = Curve(.16, 1, .30, 1), Wipe = Curve(.78, .14, .15, .86), Boot = Curve(1, 0, .7, 1);
        readonly Dictionary<Tuple<DependencyObject, DependencyProperty>, AnimationClock> motions =
            new Dictionary<Tuple<DependencyObject, DependencyProperty>, AnimationClock>();
        bool motionSurface, bootPending;
        bool Economy { get { return theme.Eco || RenderTier < 2; } }
        bool Live { get { return motionSurface && !Busy && CanAnimate && View.WindowState != WindowState.Minimized; } }
        KeyTime At(double ms) { return KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms * 100 / theme.Speed)); }

        void Play(DependencyObject target, DependencyProperty property, AnimationTimeline timeline)
        {
            var key = Tuple.Create(target, property);
            var owner = (IAnimatable)target;
            AnimationClock old;
            if (motions.TryGetValue(key, out old)) old.Controller.Remove();
            timeline.FillBehavior = FillBehavior.Stop;
            timeline.Freeze();
            var clock = (AnimationClock)timeline.CreateClock(true);
            motions[key] = clock;
            clock.Completed += (s, e) =>
            {
                AnimationClock current;
                if (!motions.TryGetValue(key, out current) || current != clock) return;
                motions.Remove(key);
                owner.ApplyAnimationClock(property, null);
                clock.Controller.Remove();
            };
            owner.ApplyAnimationClock(property, clock, HandoffBehavior.SnapshotAndReplace);
        }

        void StopMotion()
        {
            foreach (var motion in motions)
            {
                ((IAnimatable)motion.Key.Item1).ApplyAnimationClock(motion.Key.Item2, null);
                motion.Value.Controller.Remove();
            }
            motions.Clear();
        }

        void Tween(DependencyObject target, DependencyProperty property, double from, double to, int ms, KeySpline curve, int delay = 0)
        {
            var shift = new DoubleAnimationUsingKeyFrames();
            shift.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, At(0)));
            if (delay > 0) shift.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, At(delay)));
            shift.KeyFrames.Add(new SplineDoubleKeyFrame(to, At(delay + ms), curve));
            Play(target, property, shift);
        }

        void FoldPoint(LineSegment edge, double x)
        {
            var from = edge.Point;
            edge.Point = new Point(x, from.Y);
            if (!Live) return;
            var fold = new PointAnimationUsingKeyFrames();
            fold.KeyFrames.Add(new DiscretePointKeyFrame(from, At(0)));
            fold.KeyFrames.Add(new SplinePointKeyFrame(edge.Point, At(200), Decel));
            Play(edge, LineSegment.PointProperty, fold);
        }

        void MoveTo(DependencyObject target, DependencyProperty property, double to, int ms, KeySpline curve)
        {
            double from = (double)target.GetValue(property);
            target.SetCurrentValue(property, to);
            if (Live && Math.Abs(from - to) > .0001) Tween(target, property, from, to, ms, curve);
        }

        void Reveal(FrameworkElement item, double x, double y, int delay, int duration)
        {
            if (!Live || item == null) return;
            if (Economy) { duration = 145; delay = 0; x *= .38; y *= .38; }
            var offset = item.RenderTransform as TranslateTransform;
            if (offset == null || offset.IsFrozen)
            {
                if (item.RenderTransform != Transform.Identity && !item.RenderTransform.Value.IsIdentity) return;
                item.RenderTransform = offset = new TranslateTransform();
            }
            if (x != 0) Tween(offset, TranslateTransform.XProperty, x, 0, duration, Decel, delay);
            if (y != 0) Tween(offset, TranslateTransform.YProperty, y, 0, duration, Decel, delay);
            if (!Economy) Tween(item, UIElement.OpacityProperty, .08, (double)item.GetAnimationBaseValue(UIElement.OpacityProperty), Math.Min(225, duration), Decel, delay);
        }

        void PopSurface(FrameworkElement item, int duration)
        {
            // Owned dialog windows activate in place of the shell. Their first Loaded event
            // may arrive while the parent is inactive, but they still honor motion settings.
            if (!CanAnimate || Busy || (!motionSurface && !item.IsVisible)) return;
            if (Economy) { Tween(item, UIElement.OpacityProperty, .77, 1, 130, Decel); return; }
            var zoom = new ScaleTransform();
            item.RenderTransformOrigin = new Point(.5, .5);
            item.RenderTransform = zoom;
            Tween(zoom, ScaleTransform.ScaleXProperty, .95, 1, duration, Hero);
            Tween(zoom, ScaleTransform.ScaleYProperty, .95, 1, duration, Hero);
            Tween(item, UIElement.OpacityProperty, .28, 1, 180, Decel);
        }

        void Ignite()
        {
            if (!Live || Economy || TargetBlocked) return;
            // Only the little registration light pulses. Never flash text or a warning.
            var pulse = new DoubleAnimationUsingKeyFrames();
            double[] values = { 0, .55, .05, .65, .12, 1 };
            for (int i = 0; i < values.Length; ++i) pulse.KeyFrames.Add(new LinearDoubleKeyFrame(values[i], At(i * 72)));
            Play(Get<Border>("Pilot"), UIElement.OpacityProperty, pulse);
        }

        void Glide(string panel, string indicator, Button tab, bool animate)
        {
            var track = Get<Panel>(panel);
            var mark = Get<Border>(indicator);
            if (tab.ActualWidth <= 0 || track.ActualWidth <= 0) return;
            var offset = (TranslateTransform)mark.RenderTransform;
            if (offset.IsFrozen) mark.RenderTransform = offset = offset.Clone();
            double x = tab.TranslatePoint(new Point(), track).X;
            if (animate && Live && !Economy && mark.Width > 0) MoveTo(offset, TranslateTransform.XProperty, x, 280, Snap);
            else { offset.BeginAnimation(TranslateTransform.XProperty, null); offset.X = x; }
            mark.Width = tab.ActualWidth;
        }

        string TopTab { get { return section == Section.Themes ? "Palette" : section == Section.Companion ? "MusicRoom" : "Station"; } }
        void PlaceGliders(bool animate)
        {
            Glide("TopNav", "NavMark", Button(TopTab), animate);
            if (section == Section.Themes) Glide("StudioTabs", "StudioMark", Button(studio + "Tab"), animate);
        }

        void Sweep(bool first)
        {
            if (!Live || Economy || Switching) return;
            // Restrict the solid curtain to the noninteractive illustration area.
            var bar = Get<Border>(first ? "Curtain" : "ChapterLine");
            if (first && Get<Grid>("Cover").Visibility != Visibility.Visible) return;
            var scale = new ScaleTransform(0, 1);
            bar.RenderTransform = scale;
            Tween(scale, ScaleTransform.ScaleXProperty, 1, 0, first ? 470 : 350, first ? Boot : Wipe);
            if (first)
            {
                var badge = new DoubleAnimationUsingKeyFrames();
                badge.KeyFrames.Add(new LinearDoubleKeyFrame(1, At(0)));
                badge.KeyFrames.Add(new LinearDoubleKeyFrame(1, At(112)));
                badge.KeyFrames.Add(new LinearDoubleKeyFrame(0, At(211)));
                Play(Get<StackPanel>("BootBadge"), UIElement.OpacityProperty, badge);
                Reveal(Get<StackPanel>("CoverInfo"), -24, 0, 204, 325);
            }
        }

        void TryBoot()
        {
            if (!bootPending || Busy || !View.IsActive) return;
            bootPending = false;
            if (section != Section.Maintenance || Switching || modal) return;
            PageEntrance();
            Sweep(true);
        }

        void PageEntrance(int direction = 1)
        {
            PlaceGliders(true);
            if (!Live) return;
            Get<Border>("ChapterLine").RenderTransformOrigin = new Point(direction > 0 ? 1 : 0, 0);
            Sweep(false);
            if (!Economy && !TargetBlocked)
            {
                var head = Get<Grid>("TransitHead");
                double end = Get<Grid>("Stage").ActualWidth;
                PassSignal(head, direction > 0 ? -130 : end, direction > 0 ? end : -130, 435);
                if (section == Section.Maintenance) IndexCover(direction);
            }
            Ignite();
            if (section == Section.Maintenance)
            {
                var panel = Get<ContentControl>("ToolsBody").Content as DockPanel;
                if (panel == null) return;
                var rows = panel.Children[0] as Grid;
                if (rows == null) return;
                int i = 0;
                foreach (FrameworkElement part in rows.Children)
                {
                    if (part.Tag as string == "matrix")
                    {
                        int n = 0;
                        foreach (Button tile in ((UniformGrid)part).Children)
                            Reveal(tile, 0, 18, 120 + n++ * 36, 252);
                    }
                    else if (i != 1 || !TargetBlocked) Reveal(part, 22, 0, i * 37, 308);
                    ++i;
                }
                Reveal(Get<StackPanel>("CoverInfo"), -22, 0, 86, 324);
            }
            else if (section == Section.Home)
            {
                int i = 0;
                foreach (var id in new[] { "DrivePanel", "PackagePanel", "PolicyPanel", "SummaryPanel" })
                    if (id != "DrivePanel" || !TargetBlocked) Reveal(Get<Border>(id), 0, 18, i++ * 52, 307);
            }
            else if (section == Section.Companion || section == Section.Themes)
            {
                bool studioPage = section == Section.Themes;
                Reveal(Get<Border>(studioPage ? "StudioMain" : "BuddyPanel"), -21, 0, 0, 320);
                Reveal(Get<Border>(studioPage ? "StudioDetails" : "PlayerCard"), 25, 0, 80, 330);
            }
            else if (section != Section.Games && !TargetBlocked) Reveal(Get<ContentControl>("ToolsBody"), direction * 22, 0, 0, 260);
        }

        void InitKinetics()
        {
            View.Activated += (s,e) => { motionSurface = true; MotionPolicy(); TryBoot(); };
            View.Deactivated += (s,e) => { motionSurface = false; MotionPolicy(); };
            View.StateChanged += (s,e) => MotionPolicy();
            View.ContentRendered += (s,e) => { PlaceGliders(false); TryBoot(); };
            Get<StackPanel>("TopNav").SizeChanged += (s,e) => PlaceGliders(false);
            Get<UniformGrid>("StudioTabs").SizeChanged += (s,e) => PlaceGliders(false);
            View.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(SwitchFeedback), true);
            View.MouseLeave += (s,e) => ChangeHover(null);
            View.PreviewMouseMove += HoverButton;
            InitContact();
            InitDepth();
            View.Loaded += (s,e) =>
            {
                SystemParameters.StaticPropertyChanged += SystemPolicyChanged;
                RenderCapability.TierChanged += TierChanged;
                bootPending = true;
                View.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(TryBoot));
            };
            View.Closed += (s,e) =>
            {
                SystemParameters.StaticPropertyChanged -= SystemPolicyChanged;
                RenderCapability.TierChanged -= TierChanged;
                motionSurface = false;
                StopMotion(); StopMeter(); UpdateAmbient(); UpdateParticles();
            };
        }

        void SystemPolicyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "HighContrast" || e.PropertyName == "ClientAreaAnimation") MotionPolicy();
        }
        void TierChanged(object sender, EventArgs e) { UpdateBlur(); MotionPolicy(); }
        void MotionPolicy()
        {
            if (!Live || Economy) { ReleasePress(false); ClearContact(); ChangeHover(null); StopMotion(); }
            if (!motionSurface || Busy) StopMeter();
            MotionLabel(); UpdateAmbient(); UpdateParticles();
        }

        bool ambient;
        void UpdateAmbient()
        {
            bool eligible = Live && !Economy && !Switching && !TargetBlocked;
            SyncDepth(eligible);
            bool run = eligible && section == Section.Maintenance && Get<Grid>("Cover").Visibility == Visibility.Visible;
            bool scene = Get<Canvas>("RelayStage").Visibility == Visibility.Visible;
            depth.Animate(run, scene, theme.Speed);
            Text("UnitType", scene ? (run ? "LIVE   /   2.5D" : "2.5D") : "OPERATOR");
            Button("RelayToggle").IsEnabled = !Busy && !TargetBlocked && !Switching;
            if (run == ambient) return;
            ambient = run;
            var scan = Get<Grid>("ScanHead");
            var laser = (TranslateTransform)scan.RenderTransform;
            if (laser.IsFrozen) scan.RenderTransform = laser = laser.Clone();
            laser.BeginAnimation(TranslateTransform.YProperty, run ? Loop(0, 92, 3.9 * 100 / theme.Speed, 0, true) : null);
            scan.BeginAnimation(UIElement.OpacityProperty, run ? Loop(.38, 1, 1.8 * 100 / theme.Speed, .1, true) : null);
            var bearing = (RotateTransform)Get<Path>("Bearing").RenderTransform;
            if (bearing.IsFrozen) Get<Path>("Bearing").RenderTransform = bearing = bearing.Clone();
            bearing.BeginAnimation(RotateTransform.AngleProperty, run ? Loop(0, 360, 14 * 100 / theme.Speed, 0, false) : null);
        }

        void SwitchFeedback(object sender, RoutedEventArgs e)
        {
            var toggle = e.OriginalSource as ToggleButton;
            if (toggle == null || !Live || toggle.Template == null) return;
            var dot = toggle.Template.FindName("dot", toggle) as Ellipse;
            if (dot == null) return;
            var move = new TranslateTransform();
            dot.RenderTransform = move;
            Tween(move, TranslateTransform.XProperty, toggle.IsChecked == true ? -16 : 16, 0, 209, Snap);
        }

        static Button SourceButton(object source)
        {
            var item = source as Visual;
            while (item != null && !(item is Button)) item = VisualTreeHelper.GetParent(item) as Visual;
            return item as Button;
        }

        Button hovered;
        void HoverButton(object sender, MouseEventArgs e)
        {
            if (hovered != null && hovered.IsMouseOver) return;
            ChangeHover(SourceButton(e.OriginalSource));
        }
        void ChangeHover(Button next)
        {
            if (hovered == next) return;
            if (hovered != null) HoverChrome(hovered, false);
            hovered = next;
            if (next != null && next.IsEnabled) HoverChrome(next, true);
        }
        void HoverChrome(Button button, bool over)
        {
            if (button.Template == null) return;
            var edge = button.Template.FindName("trace", button) as Border;
            if (edge != null && button.ActualWidth > 56 && button.Tag as string != "pill" && button.Tag as string != "cta")
            {
                var stroke = (ScaleTransform)edge.RenderTransform;
                if (stroke.IsFrozen) edge.RenderTransform = stroke = stroke.Clone();
                MoveTo(stroke, ScaleTransform.ScaleXProperty, over ? 1 : 0, 197, Decel);
            }
            var shine = button.Template.FindName("glow", button) as Border;
            if (shine != null && Live) Tween(shine, UIElement.OpacityProperty, over ? 0 : .09, over ? .09 : 0, 165, Snap);
            if (over && (!Live || Economy)) return;
            var icon = button.Template.FindName("outer", button) as Border;
            if (icon == null) return;
            if (button.Tag as string == "tile" || button.Tag as string == "pill")
            {
                var lift = icon.RenderTransform as TranslateTransform;
                if (lift == null) icon.RenderTransform = lift = new TranslateTransform();
                MoveTo(lift, TranslateTransform.YProperty, over ? -2 : 0, 190, Decel);
            }
            if (button == Button("Close") || button == Button("Theme"))
            {
                var rotate = icon.RenderTransform as RotateTransform;
                if (rotate == null) icon.RenderTransform = rotate = new RotateTransform();
                MoveTo(rotate, RotateTransform.AngleProperty, over ? (button == Button("Close") ? 90 : 28) : 0, 193, Decel);
            }
        }
    }
}
