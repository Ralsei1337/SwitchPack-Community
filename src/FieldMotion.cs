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
            Reveal(Label("CoverLabel"), 15 * direction, 0, 30, 240);
            Reveal(Label("CoverTitle"), 30 * direction, 0, 69, 310);
            Reveal(Label("CoverDetail"), 20 * direction, 0, 122, 305);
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

        // Keyboard focus gets the same targeting feedback as pointer hover.
        void WireTile(Button tile, DockPanel content, TextBlock icon, StackPanel words)
        {
            var badge = new Grid { Opacity = 0, IsHitTestVisible = false, Name = "TileLock" };
            var pin = new Path { Data = Geometry.Parse("M0 0 H27 V27 Z"), Fill = ColorOf("Signal"),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            badge.Children.Add(pin);
            badge.Children.Add(new Path { Data = Geometry.Parse("M3 2 H10 V9 M10 2 L2 10"), Stroke = ColorOf("SignalInk"),
                StrokeThickness = 1.5, Width = 13, Height = 13, Margin = new Thickness(0,3,3,0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top });
            var rail = new Border { Background = ColorOf("Signal"), Width = 5, HorizontalAlignment = HorizontalAlignment.Left,
                RenderTransformOrigin = new Point(.5, 1), RenderTransform = new ScaleTransform(1,0) };
            badge.Children.Add(rail);
            var slide = new TranslateTransform();
            words.RenderTransform = slide;
            var zoom = new ScaleTransform();
            icon.RenderTransformOrigin = new Point(.35, .5);
            icon.RenderTransform = zoom;
            tile.Content = null;
            tile.Content = new Grid { Children = { content, badge } };
            Action<bool> update = active => {
                bool hot = tile.IsEnabled && active && Live && !Economy;
                MoveTo(badge, UIElement.OpacityProperty, hot ? 1 : 0, 135, Snap);
                MoveTo(rail.RenderTransform, ScaleTransform.ScaleYProperty, hot ? 1 : 0, 205, Decel);
                MoveTo(slide, TranslateTransform.XProperty, hot ? 5 : 0, 188, Decel);
                MoveTo(zoom, ScaleTransform.ScaleXProperty, hot ? 1.15 : 1, 195, Decel);
                MoveTo(zoom, ScaleTransform.ScaleYProperty, hot ? 1.15 : 1, 195, Decel);
            };
            tile.MouseEnter += (s,e) => update(true);
            tile.MouseLeave += (s,e) => update(tile.IsKeyboardFocused);
            tile.IsKeyboardFocusedChanged += (s,e) => update(tile.IsMouseOver || tile.IsKeyboardFocused);
            tile.IsEnabledChanged += (s,e) => update(tile.IsMouseOver || tile.IsKeyboardFocused);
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
