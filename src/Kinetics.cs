using System;
using System.Collections.Generic;
using System.Linq;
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
                if (motions.TryGetValue(key, out current) && current == clock) ClearMotion(key);
            };
            owner.ApplyAnimationClock(property, clock, HandoffBehavior.SnapshotAndReplace);
        }

        void ClearMotion(Tuple<DependencyObject, DependencyProperty> key)
        {
            AnimationClock clock;
            if (!motions.TryGetValue(key, out clock)) return;
            motions.Remove(key);
            ((IAnimatable)key.Item1).ApplyAnimationClock(key.Item2, null);
            clock.Controller.Remove();
        }

        void StopMotion(bool leavingPage = false)
        {
            StopWheel();
            foreach (var key in motions.Keys.ToArray())
            {
                // These belong to the permanent chrome. Retarget from the rendered state,
                // not the previous page's destination, even on successive fast clicks.
                if (leavingPage && (key.Item1 == mainRail.Shift || key.Item1 == mainRail.Span || key.Item1 == navPress)) continue;
                ClearMotion(key);
            }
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

        // Only for our own unbound transforms/geometry and local visual properties.
        // SetCurrentValue is a transient coercion: a WPF clock can expose the OLD base
        // when FillBehavior.Stop takes effect. Commit the destination before animating.
        void MoveTo(DependencyObject target, DependencyProperty property, double to, int ms, KeySpline curve, bool dialog = false)
        {
            double from = (double)target.GetValue(property);
            target.SetValue(property, to);
            if ((Live || (dialog && CanAnimate && !Busy)) && ms > 0 && Math.Abs(from - to) > .0001)
                Tween(target, property, from, to, ms, curve);
            else ClearMotion(Tuple.Create(target, property));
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

        // A filter result or hidden tab must not resume an old stagger on re-entry.
        void SettleReveal(FrameworkElement item)
        {
            ClearMotion(Tuple.Create((DependencyObject)item, UIElement.OpacityProperty));
            var offset = item.RenderTransform as TranslateTransform;
            if (offset == null) return;
            ClearMotion(Tuple.Create((DependencyObject)offset, TranslateTransform.XProperty));
            ClearMotion(Tuple.Create((DependencyObject)offset, TranslateTransform.YProperty));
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
            pulse.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, At(0)));
            pulse.KeyFrames.Add(new SplineDoubleKeyFrame(.35, At(68), Snap));
            pulse.KeyFrames.Add(new SplineDoubleKeyFrame(1, At(280), Decel));
            Play(Get<Border>("Pilot"), UIElement.OpacityProperty, pulse);
        }

        // Width is set once per destination. Only the two render transforms move;
        // neither fragment participates in hit testing or per-frame layout.
        sealed class TabRail
        {
            internal readonly Panel Track;
            internal readonly Border Mark;
            internal readonly ScaleTransform Span = new ScaleTransform();
            internal readonly TranslateTransform Shift = new TranslateTransform();

            internal TabRail(Panel track, Border mark)
            {
                Track = track;
                Mark = mark;
                mark.RenderTransform = new TransformGroup { Children = { Span, Shift } };
            }
        }
        TabRail mainRail, studioRail;
        static readonly KeySpline RailStart = Curve(.35, 0, .67, .48), RailStop = Curve(.23, .50, .35, 1);

        void RailStroke(DependencyObject target, DependencyProperty property, double from, double middle, double to, int ms)
        {
            var path = new DoubleAnimationUsingKeyFrames();
            path.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, At(0)));
            path.KeyFrames.Add(new SplineDoubleKeyFrame(middle, At(ms * .46), RailStart));
            path.KeyFrames.Add(new SplineDoubleKeyFrame(to, At(ms), RailStop));
            Play(target, property, path);
        }

        void Glide(TabRail rail, Button tab, bool animate)
        {
            double width = tab.ActualWidth;
            if (width <= 0 || rail.Track.ActualWidth <= 0) return;
            double x = tab.TranslatePoint(new Point(), rail.Track).X;
            double oldWidth = rail.Mark.Width;
            double destination = (double)rail.Shift.GetAnimationBaseValue(TranslateTransform.XProperty);
            if (animate && Math.Abs(destination - x) < .01 && Math.Abs(oldWidth - width) < .01) return;
            double start = rail.Shift.X, extent = oldWidth * rail.Span.ScaleX;
            rail.Mark.Width = width;
            rail.Shift.X = x;
            rail.Span.ScaleX = 1;
            if (!animate || !Live || Economy || oldWidth <= 0 || (Math.Abs(start - x) < .01 && Math.Abs(extent - width) < .01))
            {
                ClearMotion(Tuple.Create((DependencyObject)rail.Shift, TranslateTransform.XProperty));
                ClearMotion(Tuple.Create((DependencyObject)rail.Span, ScaleTransform.ScaleXProperty));
                return;
            }
            // Give the leading edge a short head start, keeping both edges inside
            // the travel interval. On reversal use the current stretched length.
            double left = start + (x - start) * .55 - Math.Min(12, Math.Abs(x - start) * .10);
            double right = start + extent, delta = x + width - right;
            right += delta * .55 + Math.Min(12, Math.Abs(delta) * .10);
            int duration = rail == mainRail ? 250 : 220;
            RailStroke(rail.Shift, TranslateTransform.XProperty, start, left, x, duration);
            RailStroke(rail.Span, ScaleTransform.ScaleXProperty, extent / width, (right - left) / width, 1, duration);
        }

        string TopTab { get { return section == Section.Themes ? "Palette" : section == Section.Companion ? "MusicRoom" : "Station"; } }
        void AlignStudio(bool animate)
        {
            if (section == Section.Themes) Glide(studioRail, Button(studio + "Tab"), animate);
        }

        void Sweep(bool first)
        {
            if (!Live || Economy || Switching || TargetBlocked) return;
            var bar = Get<Border>(first ? "Curtain" : "ChapterLine");
            var scale = bar.RenderTransform as ScaleTransform;
            if (scale == null || scale.IsFrozen) bar.RenderTransform = scale = new ScaleTransform(0, 1);
            if (!first)
            {
                Tween(scale, ScaleTransform.ScaleXProperty, 1, 0, 265, Wipe);
                return;
            }
            if (Get<Grid>("Cover").Visibility != Visibility.Visible || (card != null && card.OffersWarning)) return;
            // Open from the tool side outwards. The brand mark stays undistorted
            // while the moving edge and the clipped cover reveal share one curve.
            const int hold = 126, duration = 415;
            double width = Get<Grid>("Gallery").Width;
            if (!(width > 0)) return;
            bar.RenderTransformOrigin = new Point(theme.Left ? 0 : 1, 0);
            Tween(scale, ScaleTransform.ScaleXProperty, 1, 0, duration, Boot, hold);
            var edge = Get<Border>("BootEdge");
            var slide = new TranslateTransform();
            edge.RenderTransform = slide;
            Tween(slide, TranslateTransform.XProperty, (theme.Left ? width : 0) - 5,
                (theme.Left ? 0 : width) - 5, duration, Boot, hold);
            Tween(edge, UIElement.OpacityProperty, .95, 0, 105, Decel, 436);
            var badge = Get<StackPanel>("BootBadge");
            Tween(badge, UIElement.OpacityProperty, 1, 0, 104, Decel, 182);
            var rule = new ScaleTransform();
            Get<Border>("BootRule").RenderTransform = rule;
            Tween(rule, ScaleTransform.ScaleXProperty, 0, 1, 166, Decel, 28);
            Reveal(Get<Path>("BootForward"), -21, 0, 0, 163);
            Reveal(Get<Path>("BootBack"), 21, 0, 20, 163);
            Reveal(Get<StackPanel>("CoverInfo"), theme.Left ? -18 : 18, 0, 367, 230);
        }

        void SkipBoot()
        {
            // Input always wins, including a first click before initial detection completes.
            bootPending = false;
            var curtain = Get<Border>("Curtain");
            if (!curtain.RenderTransform.HasAnimatedProperties) return;
            ClearMotion(Tuple.Create((DependencyObject)curtain.RenderTransform, ScaleTransform.ScaleXProperty));
            ClearMotion(Tuple.Create((DependencyObject)Get<Border>("BootRule").RenderTransform, ScaleTransform.ScaleXProperty));
            SettleReveal(Get<Border>("BootEdge"));
            SettleReveal(Get<StackPanel>("BootBadge"));
            SettleReveal(Get<Path>("BootForward"));
            SettleReveal(Get<Path>("BootBack"));
            SettleReveal(Get<StackPanel>("CoverInfo"));
        }

        void TryBoot()
        {
            if (!bootPending || Busy || !View.IsActive) return;
            bootPending = false;
            if (section != Section.Maintenance || Switching || modal || TargetBlocked || (card != null && card.OffersWarning)) return;
            PageEntrance(theme.Left ? -1 : 1, true);
        }

        void PageEntrance(int direction = 1, bool startup = false)
        {
            if (!Live || Switching) return;
            bool opening = startup && Get<Grid>("Cover").Visibility == Visibility.Visible;
            Get<Border>("ChapterLine").RenderTransformOrigin = new Point(direction > 0 ? 1 : 0, 0);
            Sweep(opening);
            bool warning = TargetBlocked || (card != null && card.OffersWarning);
            // On first paint the cover already carries the motion; don't replay the page transition underneath.
            if (!opening && !Economy && !TargetBlocked)
            {
                var head = Get<Grid>("TransitHead");
                double end = Get<Grid>("Stage").ActualWidth;
                PassSignal(head, direction > 0 ? -130 : end, direction > 0 ? end : -130, 360);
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
                            Reveal(tile, 0, 13, 83 + n++ * 23, 240);
                    }
                    else if (i != 1 || !warning) Reveal(part, theme.Left ? 18 : -18, 0, i * 26, 280);
                    ++i;
                }
                if (!opening && Get<Grid>("Cover").Visibility == Visibility.Visible && !TargetBlocked)
                    Reveal(Get<StackPanel>("CoverInfo"), theme.Left ? -18 : 18, 0, 65, 295);
            }
            else if (section == Section.Home)
            {
                int i = 0;
                foreach (var id in new[] { "DrivePanel", "PackagePanel", "PolicyPanel", "SummaryPanel" })
                    if (id != "DrivePanel" || !warning) Reveal(Get<Border>(id), 0, 13, i++ * 36, 275);
            }
            else if (section == Section.Companion || section == Section.Themes)
            {
                bool studioPage = section == Section.Themes;
                // Lead with the near column. Both travel in the direction of navigation.
                Reveal(Get<Border>(studioPage ? "StudioMain" : "BuddyPanel"), direction * 18, 0, direction > 0 ? 0 : 42, 270);
                Reveal(Get<Border>(studioPage ? "StudioDetails" : "PlayerCard"), direction * 18, 0, direction > 0 ? 42 : 0, 270);
                if (!studioPage) Reveal(Get<Border>("QueueCard"), 0, 10, 72, 245);
            }
            else if (section != Section.Games && !TargetBlocked)
            {
                // Keep scope notices and warnings at full opacity. Only the header and
                // final work surface enter; do not fade the entire scrolling document.
                var page = Get<ContentControl>("ToolsBody").Content as DockPanel;
                if (page == null || page.Children.Count < 2) return;
                Reveal(page.Children[0] as FrameworkElement, direction * 14, 0, 0, 235);
                var surface = page.Children[page.Children.Count - 1] as FrameworkElement;
                if (surface is DataGrid || surface is ListView) Reveal(surface, 0, 9, 64, 255);
            }
        }

        void InitKinetics()
        {
            View.Activated += (s,e) => { motionSurface = true; MotionPolicy(); TryBoot(); };
            View.Deactivated += (s,e) => { motionSurface = false; MotionPolicy(); };
            View.StateChanged += (s,e) => MotionPolicy();
            View.PreviewMouseDown += (s,e) => SkipBoot();
            View.PreviewKeyDown += (s,e) => SkipBoot();
            Get<Grid>("Cover").SizeChanged += (s,e) => {
                if (e.PreviousSize.Width > 0 && Get<Border>("Curtain").RenderTransform.HasAnimatedProperties) SkipBoot();
            };
            mainRail = new TabRail(Get<StackPanel>("TopNav"), Get<Border>("NavMark"));
            studioRail = new TabRail(Get<UniformGrid>("StudioTabs"), Get<Border>("StudioMark"));
            View.ContentRendered += (s,e) => { Glide(mainRail, Button(TopTab), false); AlignStudio(false); TryBoot(); };
            mainRail.Track.SizeChanged += (s,e) => Glide(mainRail, Button(TopTab), false);
            studioRail.Track.SizeChanged += (s,e) => AlignStudio(false);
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
            if (section == Section.Maintenance && stationFocus != null) stationFocus(Live && !Economy);
            if (!Live || Economy) { ReleasePress(false); ClearContact(); ChangeHover(null); StopMotion(); }
            if (!motionSurface || Busy) StopMeter();
            MotionLabel(); UpdateAmbient(); UpdateParticles();
            if (section == Section.Companion) UpdateAnalysis();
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
            // The template has already snapped the base alignment to the new end.
            // Add the live offset from the previous click instead of replaying 16 px.
            var move = dot.RenderTransform as TranslateTransform;
            if (move == null || move.IsFrozen) dot.RenderTransform = move = new TranslateTransform();
            double from = move.X + (toggle.IsChecked == true ? -16 : 16);
            Tween(move, TranslateTransform.XProperty, from, 0, Economy ? 105 : 182, Decel);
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
            if (hovered != null && hovered.IsMouseOver && hovered.IsEnabled) return;
            ChangeHover(SourceButton(e.OriginalSource));
        }
        void ChangeHover(Button next)
        {
            if (next != null && (!next.IsEnabled || !Live || Economy)) next = null;
            if (hovered == next) return;
            if (hovered != null)
            {
                hovered.IsEnabledChanged -= ResetHover;
                hovered.IsVisibleChanged -= ResetHover;
                hovered.MouseLeave -= LeaveHover;
                HoverChrome(hovered, false);
            }
            hovered = next;
            if (next == null) return;
            next.IsEnabledChanged += ResetHover;
            next.IsVisibleChanged += ResetHover;
            next.MouseLeave += LeaveHover;
            HoverChrome(next, true);
        }
        void ResetHover(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender == hovered && !(bool)e.NewValue) ChangeHover(null);
        }
        void LeaveHover(object sender, MouseEventArgs e)
        {
            if (sender == hovered) ChangeHover(null);
        }
        void HoverChrome(Button button, bool over)
        {
            if (button.Template == null || button.Parent == mainRail.Track || button.Parent == studioRail.Track) return;
            var edge = button.Template.FindName("trace", button) as Border;
            if (edge != null &&
                button.ActualWidth > 56 && button.Tag as string != "pill" && button.Tag as string != "cta")
            {
                var stroke = (ScaleTransform)edge.RenderTransform;
                if (stroke.IsFrozen) edge.RenderTransform = stroke = stroke.Clone();
                // Anchor the stroke at the nearest edge until its entire reversal is over.
                if (over && !stroke.HasAnimatedProperties && stroke.ScaleX == 0)
                    edge.RenderTransformOrigin = new Point(button.IsMouseOver && Mouse.GetPosition(button).X > button.ActualWidth * .5 ? 1 : 0, .5);
                MoveTo(stroke, ScaleTransform.ScaleXProperty, over ? 1 : 0, over ? 180 : 125, Decel);
            }
            var shine = button.Template.FindName("glow", button) as Border;
            if (shine != null && Live && !Economy)
            {
                // The template owns the resting hover/press states. An in-flight exit
                // can be reversed without jumping back to its original intensity.
                double from = shine.HasAnimatedProperties ? shine.Opacity : over ? 0 : .08;
                Tween(shine, UIElement.OpacityProperty, from, over ? .08 : 0, over ? 105 : 155, Decel);
            }
            if (over && (!Live || Economy)) return;
            var icon = button.Template.FindName("outer", button) as Border;
            if (icon == null) return;
            if (button.Tag as string == "tile" || button.Tag as string == "pill")
            {
                var lift = icon.RenderTransform as TranslateTransform;
                if (lift == null) icon.RenderTransform = lift = new TranslateTransform();
                MoveTo(lift, TranslateTransform.YProperty, over ? (button.ActualHeight >= 52 ? -2 : -1) : 0, over ? 155 : 205, Decel);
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
