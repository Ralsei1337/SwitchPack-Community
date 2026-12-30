using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SwitchPack
{
    partial class Shell
    {
        // Compress the inner skin only: the hit target does not move. One lightweight
        // locator above the shell bridges mouse-up and *synchronous* page changes.
        Button heldButton;
        ScaleTransform heldScale, navPress;
        bool heldDialog, contactActive;
        AnimationClock contactZoom, contactSpin, contactAlpha;
        AnimationClock echoSize, echoAlpha;
        readonly ScaleTransform echoScale = new ScaleTransform();
        readonly ScaleTransform contactSize = new ScaleTransform();
        readonly TranslateTransform contactPosition = new TranslateTransform();
        readonly RotateTransform contactTurn = new RotateTransform();

        void BindInputMotion(Window window)
        {
            window.PreviewMouseDown += (s,e) => StopWheel();
            window.PreviewKeyDown += (s,e) => StopWheel();
            window.Deactivated += (s,e) => StopWheel();
            window.Closed += (s,e) => StopWheel();
            window.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((s, e) =>
                Hold(SourceButton(e.OriginalSource), window == View ? e.GetPosition(Get<Canvas>("TouchPlane")) : new Point(), window == View)), true);
            window.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((s,e) => ReleasePress(heldButton != null && heldButton.IsMouseOver)), true);
            window.AddHandler(Mouse.LostMouseCaptureEvent, new MouseEventHandler((s,e) =>
            {
                if (heldButton != null && e.OriginalSource == heldButton) ReleasePress(false);
            }), true);
            window.PreviewKeyDown += (s,e) =>
            {
                if (e.IsRepeat || (e.Key != Key.Space && e.Key != Key.Enter)) return;
                var button = SourceButton(e.OriginalSource);
                if (button == null) return;
                var center = new Point(button.ActualWidth * .5, button.ActualHeight * .5);
                Hold(button, window == View ? button.TranslatePoint(center, Get<Canvas>("TouchPlane")) : center, window == View, e.Key == Key.Enter);
                if (e.Key == Key.Enter) ReleasePress(true);
            };
            window.PreviewKeyUp += (s,e) => { if (e.Key == Key.Space) ReleasePress(true); };
            window.LostKeyboardFocus += (s,e) => { if (heldButton != null && e.OldFocus == heldButton) ReleasePress(false); };
            window.Deactivated += (s,e) => ReleasePress(false);
        }

        void Hold(Button button, Point point, bool shell, bool instant = false)
        {
            ReleasePress(false);
            if (button == null || !button.IsEnabled || button.Template == null || Busy || !CanAnimate || (shell && !Live)) return;
            var poster = button.Content as PosterFace;
            var face = poster == null ? button.Template.FindName("chrome", button) as Grid : poster.Labels;
            if (face == null) return;
            heldButton = button;
            heldDialog = !shell;
            // Reuse the skin: a second press can arrive before the release has settled.
            heldScale = face.RenderTransform as ScaleTransform;
            if (heldScale == null || heldScale.IsFrozen) face.RenderTransform = heldScale = new ScaleTransform();
            bool tab = button.Parent == mainRail.Track || button.Parent == studioRail.Track;
            if (button.Parent == mainRail.Track) navPress = heldScale;
            double x = tab ? .966 : button.ActualWidth > 220 ? .981 : .953;
            double y = tab ? .953 : button.ActualHeight > 85 ? .962 : .927;
            int ms = instant ? 0 : 80;
            MoveTo(heldScale, ScaleTransform.ScaleXProperty, x, ms, Decel, heldDialog);
            MoveTo(heldScale, ScaleTransform.ScaleYProperty, y, ms, Decel, heldDialog);
            // Navigation has its own position cue. Keep the locator off the yellow
            // underline, tiny controls and settings so it cannot masquerade as a tab.
            string tag = button.Tag as string;
            contactActive = shell && !Economy && !tab && (tag == "cta" || tag == "tile" ||
                (tag == "pill" && button.ActualWidth >= 96) || button == Button("Apply"));
            if (!contactActive)
            {
                if (shell && contactAlpha != null) ClearContact();
                return;
            }
            contactPosition.X = point.X - 40;
            contactPosition.Y = point.Y - 40;
            Contact(.26, .57, 137, true);
        }

        void ReturnSkin(ScaleTransform skin, DependencyProperty axis, bool clicked, bool rebound)
        {
            double current = (double)skin.GetValue(axis);
            if (!clicked || Economy || !(Live || (heldDialog && CanAnimate && !Busy)))
            {
                MoveTo(skin, axis, 1, clicked ? 130 : 105, Hero, heldDialog);
                return;
            }
            // A same-frame tap still reaches the notch. Repressing a moving surface
            // resumes from its actual position; never stretch the button hit box.
            double pressed = (double)skin.GetAnimationBaseValue(axis);
            skin.SetValue(axis, 1.0);
            int notch = current > .999 ? 38 : 0;
            var path = new DoubleAnimationUsingKeyFrames();
            path.KeyFrames.Add(new DiscreteDoubleKeyFrame(current, At(0)));
            if (notch > 0) path.KeyFrames.Add(new SplineDoubleKeyFrame(pressed, At(notch), Decel));
            if (rebound)
            {
                double lift = Math.Min(.008, (1 - (notch > 0 ? pressed : current)) * .13);
                path.KeyFrames.Add(new SplineDoubleKeyFrame(1 + lift, At(notch + 112), Decel));
            }
            path.KeyFrames.Add(new SplineDoubleKeyFrame(1, At(notch + (rebound ? 198 : 167)), Hero));
            Play(skin, axis, path);
        }

        void ReleasePress(bool clicked)
        {
            if (heldButton == null) return;
            var scale = heldScale;
            bool rebound = !heldDialog && heldButton.Parent != mainRail.Track && heldButton.Parent != studioRail.Track &&
                heldButton != Button("Apply") && !TargetBlocked;
            heldButton = null;
            heldScale = null;
            ReturnSkin(scale, ScaleTransform.ScaleXProperty, clicked, rebound);
            ReturnSkin(scale, ScaleTransform.ScaleYProperty, clicked, rebound);
            if (contactActive)
            {
                contactActive = false;
                if (clicked && Live && !Economy) Contact(contactSize.ScaleX, 1.12, 315, false);
                else ClearContact();
            }
        }

        // Only opt-in pixel viewports get damping. Let text editors, nested lists,
        // the wallpaper zoom surface, and precision/modified wheels handle their own input.
        ScrollViewer wheelView;
        double wheelFrom, wheelTarget, wheelSent;
        long wheelStart;

        void WheelInput(object sender, MouseWheelEventArgs e)
        {
            var view = (ScrollViewer)sender;
            var item = e.OriginalSource as Visual;
            var editor = Get<System.Windows.Shapes.Rectangle>("EditorSurface");
            while (item != null && item != view)
            {
                if (item is ScrollViewer || item is System.Windows.Controls.Primitives.TextBoxBase ||
                    item is ComboBox || item is System.Windows.Controls.Primitives.ScrollBar ||
                    item == editor)
                {
                    if (wheelView == view) StopWheel();
                    return;
                }
                item = VisualTreeHelper.GetParent(item) as Visual;
            }
            if (item != view) return;
            int lines = SystemParameters.WheelScrollLines;
            if (e.Handled || e.Delta == 0 || e.Delta % 120 != 0 || lines <= 0 || Keyboard.Modifiers != ModifierKeys.None ||
                Mouse.Captured != null || Economy || Busy || view.CanContentScroll || view.ScrollableHeight <= 0 ||
                !(modal ? DialogActive(view) : Live && !Switching))
            {
                StopWheel();
                return;
            }
            double travel = Math.Min(view.ViewportHeight * .85, 16.0 * lines) * (-e.Delta / 120.0);
            e.Handled = StartWheel(view, travel);
        }

        bool StartWheel(ScrollViewer view, double travel)
        {
            double offset = view.VerticalOffset;
            // Reversing direction discards the untravelled tail immediately.
            double from = wheelView == view && (wheelTarget - offset) * travel > 0 ? wheelTarget : offset;
            double target = Math.Max(0, Math.Min(view.ScrollableHeight, from + travel));
            if (Math.Abs(target - offset) < .01) { StopWheel(); return false; }
            if (wheelView != view)
            {
                StopWheel();
                wheelView = view;
                view.ScrollChanged += CheckWheel;
                CompositionTarget.Rendering += WheelFrame;
            }
            wheelFrom = wheelSent = offset;
            wheelTarget = target;
            wheelStart = System.Diagnostics.Stopwatch.GetTimestamp();
            return true;
        }

        void CheckWheel(object sender, ScrollChangedEventArgs e)
        {
            // Yield immediately to focus, programmatic scrolling, or a changed page layout.
            if (e.OriginalSource == wheelView && (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0 ||
                Math.Abs(e.VerticalOffset - wheelSent) > 1)) StopWheel();
        }

        void WheelFrame(object sender, EventArgs e)
        {
            if (wheelView == null) return;
            if (!wheelView.IsVisible || !wheelView.IsEnabled || Busy || Economy || !CanAnimate) { StopWheel(); return; }
            double seconds = (System.Diagnostics.Stopwatch.GetTimestamp() - wheelStart) / (double)System.Diagnostics.Stopwatch.Frequency;
            StepWheel(seconds / .15 * (theme.Speed / 100.0));
        }

        void StepWheel(double fraction)
        {
            double tail = Math.Max(0, 1 - fraction);
            wheelSent = wheelTarget + (wheelFrom - wheelTarget) * tail * tail * tail;
            if (Math.Abs(wheelSent - wheelTarget) < .25) wheelSent = wheelTarget;
            wheelView.ScrollToVerticalOffset(wheelSent);
            if (wheelSent == wheelTarget) StopWheel();
        }

        void StopWheel()
        {
            if (wheelView == null) return;
            CompositionTarget.Rendering -= WheelFrame;
            wheelView.ScrollChanged -= CheckWheel;
            wheelView = null;
        }

        void InitContact()
        {
            foreach (string name in new[] { "ThemeViewport", "CompanionViewport", "QueueScroller", "ToolViewport", "Viewport" })
                Get<ScrollViewer>(name).PreviewMouseWheel += WheelInput;
            Get<Grid>("Contact").RenderTransform = contactPosition;
            Get<Grid>("ContactEcho").RenderTransform = echoScale;
            var transforms = new TransformGroup();
            transforms.Children.Add(contactSize);
            transforms.Children.Add(contactTurn);
            Get<Grid>("ContactInk").RenderTransform = transforms;
            BindInputMotion(View);
        }
        void Contact(double from, double to, int duration, bool down)
        {
            var ink = Get<Grid>("ContactInk");
            ink.Opacity = down ? .74 : 0;
            contactSize.ScaleX = contactSize.ScaleY = to;
            double turnFrom = contactTurn.Angle;
            contactTurn.Angle = 0;
            // All clocks belong to a single persistent overlay. Replace, don't stack,
            // even during rapid navigation. They never intercept clicks or delay commands.
            var size = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            size.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, At(0)));
            size.KeyFrames.Add(new SplineDoubleKeyFrame(to, At(duration), Decel));
            size.Freeze();
            contactZoom = size.CreateClock();
            contactSize.ApplyAnimationClock(ScaleTransform.ScaleXProperty, contactZoom);
            contactSize.ApplyAnimationClock(ScaleTransform.ScaleYProperty, contactZoom);
            contactSpin = new DoubleAnimation(down ? -20 : turnFrom, down ? 0 : 32, At(duration).TimeSpan) { FillBehavior = FillBehavior.Stop }.CreateClock();
            contactTurn.ApplyAnimationClock(RotateTransform.AngleProperty, contactSpin);
            var alpha = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            alpha.KeyFrames.Add(new DiscreteDoubleKeyFrame(.96, At(0)));
            alpha.KeyFrames.Add(new LinearDoubleKeyFrame(.88, At(duration * .31)));
            alpha.KeyFrames.Add(new LinearDoubleKeyFrame(down ? .74 : 0, At(duration)));
            contactAlpha = alpha.CreateClock();
            ink.ApplyAnimationClock(UIElement.OpacityProperty, contactAlpha);

            // Corner gauges lock inward on press, then peel away behind the rotating ring.
            var corners = Get<Grid>("ContactEcho");
            double start = down ? 1.23 : echoScale.ScaleX, final = down ? .64 : 1.49;
            echoScale.ScaleX = echoScale.ScaleY = final;
            corners.Opacity = down ? .9 : 0;
            var extent = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            extent.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, At(0)));
            extent.KeyFrames.Add(new SplineDoubleKeyFrame(final, At(down ? 163 : 389), down ? Decel : Hero));
            echoSize = extent.CreateClock();
            echoScale.ApplyAnimationClock(ScaleTransform.ScaleXProperty, echoSize);
            echoScale.ApplyAnimationClock(ScaleTransform.ScaleYProperty, echoSize);
            var fade = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(down ? .06 : .9, At(0)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(.94, At(down ? 95 : 104)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(down ? .9 : 0, At(down ? 163 : 389)));
            echoAlpha = fade.CreateClock();
            corners.ApplyAnimationClock(UIElement.OpacityProperty, echoAlpha);
        }
        void ClearContact()
        {
            var ink = Get<Grid>("ContactInk");
            ink.BeginAnimation(UIElement.OpacityProperty, null);
            ink.Opacity = 0;
            contactSize.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            contactSize.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            contactTurn.BeginAnimation(RotateTransform.AngleProperty, null);
            var corners = Get<Grid>("ContactEcho");
            corners.BeginAnimation(UIElement.OpacityProperty, null);
            corners.Opacity = 0;
            echoScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            echoScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            contactZoom = contactSpin = contactAlpha = echoSize = echoAlpha = null;
        }
    }
}
