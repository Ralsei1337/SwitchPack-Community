using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SwitchPack
{
    partial class Shell
    {
        static readonly string[] EffectNames = { "无", "星光", "落樱", "飘雪", "流星", "雨丝", "气泡", "萤火" };
        static readonly int[] ParticleCounts = { 0, 36, 22, 36, 7, 46, 20, 24 };
        Size lastStage;

        void MotionLabel()
        {
            Text("MotionHint", theme.Motion && !CanAnimate ? "系统已限制动画，当前暂停播放。" :
                theme.Motion ? TierText + (Economy ? "  /  轻量 · F8" : "  /  帧间隔 F8") : "已关闭界面动效与粒子。");
            Text("SampleEffectLabel", !Decorated ? "纯色模式不显示粒子" : !CanAnimate ? "动画已暂停" :
                theme.Particles == 0 ? "右侧选择一种粒子效果" : EffectNames[theme.Particles] + "   /   " + theme.Density + "%");
        }

        void UpdateMotion()
        {
            var selector = Get<ComboBox>("ParticleKind");
            selector.IsEnabled = theme.Motion && Decorated;
            selector.Opacity = selector.IsEnabled ? 1 : .45;
            Get<StackPanel>("Tempo").IsEnabled = theme.Motion;
            Get<StackPanel>("Tempo").Opacity = theme.Motion ? 1 : .46;
            var controls = Get<StackPanel>("EffectControls");
            controls.IsEnabled = selector.IsEnabled && theme.Particles > 0;
            controls.Opacity = controls.IsEnabled ? 1 : .45;
            MotionPolicy();
        }

        Size lastSample;
        int lastEffect, lastDensity, lastColor, lastSpeed;
        bool lastEconomy;
        void UpdateParticles(bool restart = false)
        {
            var layer = Get<Canvas>("Sparks");
            var size = Get<Grid>("Stage").RenderSize;
            bool show = Decorated && section != Section.Games && theme.Particles > 0 && Live && !Switching && size.Width > 0;
            // A wallpaper, palette or tab change is not a new particle field.
            if (show && (theme.Particles != lastEffect || theme.Density != lastDensity || theme.ParticleColor != lastColor ||
                theme.Speed != lastSpeed || Economy != lastEconomy))
            {
                lastEffect = theme.Particles;
                lastDensity = theme.Density;
                lastColor = theme.ParticleColor;
                lastSpeed = theme.Speed;
                lastEconomy = Economy;
                restart = true;
            }
            // While sizing, rescale the existing particle field instead of allocating
            // dozens of shapes and clocks on every intermediate WM_SIZE.
            if (show && !restart && layer.Children.Count != 0 && lastStage.Width > 0 && lastStage.Height > 0)
            {
                var ratio = layer.RenderTransform as ScaleTransform;
                if (ratio == null) layer.RenderTransform = ratio = new ScaleTransform();
                ratio.ScaleX = size.Width / lastStage.Width;
                ratio.ScaleY = size.Height / lastStage.Height;
            }
            else if (restart || show != (layer.Children.Count != 0))
            {
                lastStage = size;
                layer.RenderTransform = Transform.Identity;
                ClearParticles(layer);
                if (show) PopulateParticles(layer, size);
            }
            var sample = Get<Canvas>("SampleSparks");
            bool preview = show && section == Section.Themes && studio == Studio.Effects && sample.ActualWidth > 0;
            if (restart || preview != (sample.Children.Count != 0) || (preview && lastSample != sample.RenderSize))
            {
                lastSample = sample.RenderSize;
                ClearParticles(sample);
                if (preview) PopulateParticles(sample, sample.RenderSize);
            }
        }

        static void ClearParticles(Canvas layer)
        {
            foreach (Shape point in layer.Children)
            {
                point.BeginAnimation(UIElement.OpacityProperty, null);
                point.RenderTransform.BeginAnimation(TranslateTransform.YProperty, null);
                point.RenderTransform.BeginAnimation(TranslateTransform.XProperty, null);
            }
            layer.Children.Clear();
        }

        static DoubleAnimation Loop(double from, double to, double seconds, double phase, bool reverse)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds)) {
                BeginTime = TimeSpan.FromSeconds(-phase * seconds), AutoReverse = reverse,
                EasingFunction = reverse ? new SineEase { EasingMode = EasingMode.EaseInOut } : null,
                RepeatBehavior = RepeatBehavior.Forever };
        }

        void PopulateParticles(Canvas layer, Size size)
        {
            var random = new Random(230);
            int effect = theme.Particles;
            var leaf = Geometry.Parse("M0,4 Q1,0 8,1 Q7,8 0,4Z");
            leaf.Freeze();
            var color = theme.ParticleColor > 0 ? designs[theme.ParticleColor].Accent :
                effect == 2 ? Colors.LightPink : effect == 7 ? Colors.Khaki : effect == 6 ? Colors.LightCyan : Colors.White;
            var ink = ThemeDesign.Tint(color, 1);
            var clear = Color.FromArgb(0, color.R, color.G, color.B);
            var trail = new LinearGradientBrush(color, clear, new Point(0, 1), new Point(1, 0));
            var halo = new RadialGradientBrush(color, clear);
            trail.Freeze(); halo.Freeze();
            int count = ParticleCounts[effect] * theme.Density / 100;
            if (Economy) count = Math.Min(10, count);
            for (int i = 0; i < count; ++i)
            {
                double d = 1.8 + random.NextDouble() * 3;
                double rate = 100.0 / theme.Speed;
                double period = (2 + random.NextDouble() * 3) * rate, phase = random.NextDouble();
                var offset = new TranslateTransform();
                Shape point;
                if (effect == 2)
                    point = new Path { Data = leaf, Stretch = Stretch.Fill, Width = d * 2.6, Height = d * 1.55,
                        Fill = ink, LayoutTransform = new RotateTransform(i * 31) };
                else if (effect == 4 || effect == 5)
                {
                    bool meteor = effect == 4;
                    point = new Line { X1 = meteor ? d * 23 : 4, Y1 = 0, X2 = 0, Y2 = meteor ? d * 14 : d * 5,
                        Stroke = trail, StrokeThickness = meteor ? 1.7 : .9 };
                }
                else if (effect == 6)
                    point = new Ellipse { Width = d * 4, Height = d * 4, Stroke = ink, StrokeThickness = 1, Fill = ThemeDesign.Tint(color, .12) };
                else if (effect == 7)
                    point = new Ellipse { Width = d * 3, Height = d * 3, Fill = halo };
                else point = new Ellipse { Fill = ink, Width = d, Height = d };
                point.RenderTransform = offset;
                point.Opacity = .25;
                layer.Children.Add(point);
                bool floats = effect == 1 || effect == 7;
                double startX = random.NextDouble() * size.Width;
                Canvas.SetTop(point, floats ? random.NextDouble() * size.Height : 0);
                Canvas.SetLeft(point, startX);
                point.BeginAnimation(UIElement.OpacityProperty, Loop(floats ? .06 : .3, effect == 5 ? .54 : .94, period, phase, true));
                if (effect == 4 || effect == 5)
                {
                    double run = size.Height + 220;
                    double shift = effect == 4 ? run * 23 / 14 : run * 4 / (d * 5);
                    double seconds = rate * (effect == 4 ? 3.7 : 1.6) * (1 + random.NextDouble() * .35);
                    offset.BeginAnimation(TranslateTransform.XProperty, Loop(shift * .5, -shift * .5, seconds, phase, false));
                    offset.BeginAnimation(TranslateTransform.YProperty, Loop(-110, size.Height + 110, seconds, phase, false));
                }
                else
                {
                    if (effect != 1) offset.BeginAnimation(TranslateTransform.XProperty, Loop(-12, effect == 3 ? 12 : 44, period, phase, true));
                    offset.BeginAnimation(TranslateTransform.YProperty, floats ? Loop(0, effect == 1 ? -24 : -64, period * 2, phase, true) :
                        Loop(effect == 6 ? size.Height + 20 : -20, effect == 6 ? -20 : size.Height + 20, period * 3, phase, false));
                }
            }
        }
    }
}
