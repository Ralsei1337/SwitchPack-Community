using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SwitchPack
{
    partial class Shell
    {
        // Short, event-driven strokes. Their base opacity is zero, including on interruption.
        void PassSignal(FrameworkElement ink, double start, double end, int duration)
        {
            if (!Live || Economy) return;
            var shift = ink.RenderTransform as TranslateTransform;
            if (shift == null || shift.IsFrozen) ink.RenderTransform = shift = new TranslateTransform();
            Tween(shift, TranslateTransform.XProperty, start, end, duration, Snap);
            var pulse = new DoubleAnimationUsingKeyFrames();
            pulse.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, At(0)));
            pulse.KeyFrames.Add(new LinearDoubleKeyFrame(1, At(duration * .15)));
            pulse.KeyFrames.Add(new LinearDoubleKeyFrame(.95, At(duration * .77)));
            pulse.KeyFrames.Add(new LinearDoubleKeyFrame(0, At(duration)));
            Play(ink, UIElement.OpacityProperty, pulse);
        }

        void IndexCover(int direction)
        {
            var cover = Get<Grid>("Cover");
            if (!Live || Economy || TargetBlocked || Switching || cover.Visibility != Visibility.Visible) return;
            // Never pan, animate, or rasterize the illustration. Move only the surrounding UI.
            double w = Get<Grid>("Gallery").Width;
            PassSignal(Get<Grid>("CoverIndexPass"), direction > 0 ? -45 : w, direction > 0 ? w : -45, 465);
            var readout = Get<Grid>("FieldReadout");
            if (readout.Visibility == Visibility.Visible)
            {
                Reveal(readout, 21 * direction, 0, 0, 265);
                Reveal(Get<Path>("ReadoutTags"), -24, 0, 96, 275);
            }
            // Mirror only the edge-aligned caption; the scan still follows previous/next.
            int captionDirection = theme.Left ? direction : -direction;
            Reveal(Label("CoverLabel"), 15 * captionDirection, 0, 30, 240);
            Reveal(Label("CoverTitle"), 30 * captionDirection, 0, 69, 310);
            Reveal(Label("CoverDetail"), 20 * captionDirection, 0, 122, 305);
            var ticks = Get<UniformGrid>("CoverTicks");
            int center = catalog.IndexOf(theme.Style);
            if (center < 0 || ticks.Visibility != Visibility.Visible) return;
            for (int i = 0; i < ticks.Children.Count; i++)
            {
                int d = Math.Abs(i - center);
                if (d > 5) continue;
                var tick = (Border)ticks.Children[i];
                var scale = tick.RenderTransform as ScaleTransform;
                if (scale == null || scale.IsFrozen) tick.RenderTransform = scale = new ScaleTransform();
                tick.RenderTransformOrigin = new Point(.5, 1);
                var peak = new DoubleAnimationUsingKeyFrames();
                int lag = d * 31;
                peak.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, At(lag)));
                peak.KeyFrames.Add(new SplineDoubleKeyFrame(4.6 - .61 * d, At(lag + 94), Decel));
                peak.KeyFrames.Add(new SplineDoubleKeyFrame(1, At(lag + 312), Snap));
                Play(scale, ScaleTransform.ScaleYProperty, peak);
            }
        }

        // Pointer and keyboard share one latch: focusing a hovered action must not replay its sweep.
        void WireStationHover(Button button, Action<bool> paint)
        {
            bool active = false;
            Action<bool> update = over => {
                if (section != Section.Maintenance) return; // Ignore focus loss from the outgoing page.
                bool hot = over && button.IsEnabled && Live && !Economy && !Switching &&
                    !TargetBlocked && (card == null || !card.OffersWarning);
                if (hot == active) return;
                active = hot;
                paint(hot);
            };
            button.MouseEnter += (s,e) => update(true);
            button.MouseLeave += (s,e) => update(button.IsKeyboardFocused);
            button.IsKeyboardFocusedChanged += (s,e) => update(button.IsMouseOver || button.IsKeyboardFocused);
            button.IsEnabledChanged += (s,e) => update(button.IsMouseOver || button.IsKeyboardFocused);

            // One page-owned reset, including when a click detaches the tile before MouseLeave.
            stationFocus += visible => update(visible && (button.IsMouseOver || button.IsKeyboardFocused));
        }

        void WireTile(Button tile, Grid face, TextBlock icon, StackPanel words, TextBlock number)
        {
            var badge = new Grid { Opacity = 0, IsHitTestVisible = false, Name = "TileLock" };
            var pin = new Path { Data = Geometry.Parse("M0 0 H25 V25 Z"), Fill = ColorOf("Signal"),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            badge.Children.Add(pin);
            badge.Children.Add(new Path { Data = Geometry.Parse("M2 2 H8 V8 M8 2 L2 8"), Stroke = ColorOf("SignalInk"),
                StrokeThickness = 1.5, Width = 11, Height = 11, Margin = new Thickness(0,3,3,0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top });
            var rail = new Border { Background = ColorOf("Signal"), Width = 3, HorizontalAlignment = HorizontalAlignment.Left,
                RenderTransformOrigin = new Point(.5, 1), RenderTransform = new ScaleTransform(1,0) };
            badge.Children.Add(rail);
            face.Children.Add(badge);
            var slide = new TranslateTransform();
            words.RenderTransform = slide;
            var zoom = new ScaleTransform();
            icon.RenderTransformOrigin = new Point(.5, .5);
            icon.RenderTransform = zoom;
            var index = new TranslateTransform();
            number.RenderTransform = index;
            var pad = icon.Background;
            var ink = icon.Foreground;
            var quiet = number.Foreground;
            var paper = ColorOf("Card");
            WireStationHover(tile, hot => {
                icon.Background = hot ? ink : pad;
                icon.Foreground = hot ? paper : ink;
                number.Foreground = hot ? ink : quiet;
                MoveTo(badge, UIElement.OpacityProperty, hot ? 1 : 0, 135, Snap);
                MoveTo(rail.RenderTransform, ScaleTransform.ScaleYProperty, hot ? 1 : 0, 205, Decel);
                MoveTo(slide, TranslateTransform.XProperty, hot ? 3 : 0, 188, Decel);
                MoveTo(zoom, ScaleTransform.ScaleXProperty, hot ? 1.06 : 1, 185, Decel);
                MoveTo(zoom, ScaleTransform.ScaleYProperty, hot ? 1.06 : 1, 185, Decel);
                MoveTo(index, TranslateTransform.YProperty, hot ? -3 : 0, number.Visibility == Visibility.Visible ? 195 : 0, Decel);
            });
        }

        void WireSearch(TextBox field, TextBlock glyph, Grid input)
        {
            var line = new Border { Height = 3, VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false, Background = ColorOf("Primary"), RenderTransform = new ScaleTransform(0,1) };
            input.Children.Add(line);
            var dial = new RotateTransform();
            glyph.HorizontalAlignment = HorizontalAlignment.Left;
            glyph.RenderTransformOrigin = new Point(.5,.5);
            glyph.RenderTransform = dial;
            field.IsKeyboardFocusedChanged += (s,e) => {
                bool hot = field.IsKeyboardFocused;
                MoveTo(line.RenderTransform, ScaleTransform.ScaleXProperty, hot ? 1 : 0, 252, Decel);
                if (hot && Live && !Economy) Tween(dial, RotateTransform.AngleProperty, -63, 0, 246, Decel);
            };
        }
    }
}
