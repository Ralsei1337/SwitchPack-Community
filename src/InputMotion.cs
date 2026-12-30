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
        ScaleTransform heldScale;
        double pressedX, pressedY;
        bool pressedInShell;
        AnimationClock contactZoom, contactSpin, contactAlpha;
        AnimationClock echoSize, echoAlpha;
        readonly ScaleTransform echoScale = new ScaleTransform();
        readonly ScaleTransform contactSize = new ScaleTransform();
        readonly TranslateTransform contactPosition = new TranslateTransform();
        readonly RotateTransform contactTurn = new RotateTransform();

        void BindInputMotion(Window window)
        {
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
                Hold(button, window == View ? button.TranslatePoint(center, Get<Canvas>("TouchPlane")) : center, window == View);
                if (e.Key == Key.Enter) ReleasePress(true);
            };
            window.PreviewKeyUp += (s,e) => { if (e.Key == Key.Space) ReleasePress(true); };
            window.LostKeyboardFocus += (s,e) => { if (heldButton != null && e.OldFocus == heldButton) ReleasePress(false); };
            window.Deactivated += (s,e) => ReleasePress(false);
        }

        void Hold(Button button, Point point, bool shell)
        {
            ReleasePress(false);
            if (button == null || !button.IsEnabled || button.Template == null || Busy || !CanAnimate || (shell && !Live)) return;
            var poster = button.Content as PosterFace;
            var face = poster == null ? button.Template.FindName("chrome", button) as Grid : poster.Labels;
            if (face == null) return;
            heldButton = button;
            pressedInShell = shell;
            pressedX = button.ActualWidth > 220 ? .981 : .953;
            pressedY = button.ActualHeight > 85 ? .962 : .927;
            heldScale = new ScaleTransform(pressedX, pressedY);
            face.RenderTransform = heldScale;
            Tween(heldScale, ScaleTransform.ScaleXProperty, 1, pressedX, 86, Decel);
            Tween(heldScale, ScaleTransform.ScaleYProperty, 1, pressedY, 86, Decel);
            if (!shell || Economy) return;
            contactPosition.X = point.X - 40;
            contactPosition.Y = point.Y - 40;
            Contact(.26, .57, 137, true);
        }

        void ReleasePress(bool clicked)
        {
            if (heldButton == null) return;
            var scale = heldScale;
            heldButton = null;
            heldScale = null;
            scale.ScaleX = scale.ScaleY = 1;
            if (CanAnimate && !Busy)
            {
                Tween(scale, ScaleTransform.ScaleXProperty, pressedX, 1, 226, Hero);
                Tween(scale, ScaleTransform.ScaleYProperty, pressedY, 1, 226, Hero);
            }
            if (pressedInShell)
            {
                if (clicked && Live && !Economy) Contact(.49, 1.12, 315, false);
                else ClearContact();
            }
        }

        void InitContact()
        {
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
            contactSpin = new DoubleAnimation(down ? -20 : 0, down ? 0 : 32, At(duration).TimeSpan) { FillBehavior = FillBehavior.Stop }.CreateClock();
            contactTurn.ApplyAnimationClock(RotateTransform.AngleProperty, contactSpin);
            var alpha = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            alpha.KeyFrames.Add(new DiscreteDoubleKeyFrame(.96, At(0)));
            alpha.KeyFrames.Add(new LinearDoubleKeyFrame(.88, At(duration * .31)));
            alpha.KeyFrames.Add(new LinearDoubleKeyFrame(down ? .74 : 0, At(duration)));
            contactAlpha = alpha.CreateClock();
            ink.ApplyAnimationClock(UIElement.OpacityProperty, contactAlpha);

            // Corner gauges lock inward on press, then peel away behind the rotating ring.
            var corners = Get<Grid>("ContactEcho");
            double final = down ? .64 : 1.49;
            echoScale.ScaleX = echoScale.ScaleY = final;
            corners.Opacity = down ? .9 : 0;
            var extent = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            extent.KeyFrames.Add(new DiscreteDoubleKeyFrame(down ? 1.23 : .64, At(0)));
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
