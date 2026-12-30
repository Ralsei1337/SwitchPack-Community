using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SwitchPack
{
    // Wallpaper images, text, buttons and hit regions do not belong to these planes.
    // Input only sets the destination. Subscribe to the compositor while converging, not while idle.
    sealed class MouseDepth
    {
        internal const double Bleed = 48;
        internal readonly Rectangle Atlas;
        readonly Rectangle light, lens, rim, prism;
        readonly TranslateTransform rimShift = new TranslateTransform(), prismShift = new TranslateTransform();
        readonly TranslateTransform mapShift = new TranslateTransform(), lightShift = new TranslateTransform(),
            gaugeShift = new TranslateTransform(), lensShift = new TranslateTransform();
        internal RelayScene Scene { get; private set; }
        readonly TranslateTransform drift = new TranslateTransform();
        int driftTempo;
        Vector target;
        TimeSpan lastFrame;
        double speed = 1, amplitude;
        bool day;
        Size size;
        Color accent;
        internal bool Following { get; private set; }
        internal bool Ticking { get; private set; }

        internal MouseDepth(Rectangle atlas, Rectangle light, FrameworkElement gauges, Rectangle lens, FrameworkElement particles,
            Rectangle edgeLight, Rectangle edgePrism)
        {
            Atlas = atlas; this.light = light; this.lens = lens;
            rim = edgeLight; prism = edgePrism;
            rim.RenderTransform = rimShift;
            prism.RenderTransform = prismShift;
            Atlas.Margin = light.Margin = lens.Margin = new Thickness(-Bleed);
            Atlas.RenderTransform = mapShift;
            ((Grid)Atlas.Parent).RenderTransform = drift;
            light.RenderTransform = lightShift;
            gauges.RenderTransform = gaugeShift;
            lens.RenderTransform = particles.RenderTransform = lensShift;
        }

        internal static Brush Plate(DrawingGroup drawing, Rect area)
        {
            var brush = new DrawingBrush(drawing) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = area, Stretch = Stretch.Fill };
            brush.Freeze();
            return brush;
        }

        // Gradients give peripheral lights a soft edge without a live full-window BlurEffect.
        static void Bloom(DrawingContext dc, Point at, double radius, Color color, double opacity, bool rim)
        {
            var clear = Color.FromArgb(0, color.R, color.G, color.B);
            var glow = new RadialGradientBrush { Opacity = opacity };
            glow.GradientStops.Add(new GradientStop(rim ? clear : color, 0));
            if (rim) glow.GradientStops.Add(new GradientStop(clear, .46));
            glow.GradientStops.Add(new GradientStop(color, rim ? .72 : .16));
            glow.GradientStops.Add(new GradientStop(clear, 1));
            dc.DrawEllipse(glow, null, at, radius, radius);
        }

        // Two narrow optical strips. The local coordinate system starts at the outer
        // edge; neither strip contains a copy of the wallpaper or crosses its centre.
        static Brush EdgeLight(Color tint, bool daylight, bool near)
        {
            var drawing = new DrawingGroup();
            var frost = ThemeDesign.Mix(tint, Colors.White, daylight ? .68 : .42);
            var clear = Color.FromArgb(0, tint.R, tint.G, tint.B);
            using (var dc = drawing.Open())
            {
                if (near) dc.PushTransform(new MatrixTransform(-1, 0, 0, 1, 150, 0));
                dc.PushTransform(new ScaleTransform(1, 1.85));
                Bloom(dc, new Point(8, near ? 168 : 90), 132, tint, daylight ? .76 : .52, false);
                Bloom(dc, new Point(12, near ? 133 : 111), 74, frost, .77, false);
                dc.Pop();
                // Feathered diagonal light and an offset pair of hairlines, never a full-screen blur.
                var beam = new LinearGradientBrush { StartPoint = new Point(0,0), EndPoint = new Point(0,1) };
                beam.GradientStops.Add(new GradientStop(clear, 0));
                beam.GradientStops.Add(new GradientStop(frost, .42));
                beam.GradientStops.Add(new GradientStop(clear, 1));
                dc.PushTransform(new MatrixTransform(1, 0, -.31, 1, 101, near ? 136 : 42));
                dc.PushOpacity(daylight ? .34 : .22);
                dc.DrawRectangle(beam, null, new Rect(0,0,20,306));
                dc.Pop();
                dc.DrawRectangle(beam, null, new Rect(-5,0,1,306));
                dc.DrawRectangle(beam, null, new Rect(26,27,2,244));
                dc.Pop();
                if (near) dc.Pop();
            }
            return Plate(drawing, new Rect(0,0,150,512));
        }

        internal void Arrange(double w, double h, bool daylight, Color tint)
        {
            if (size.Width == w && size.Height == h && day == daylight && accent == tint) return;
            bool recolor = rim.Fill == null || day != daylight || accent != tint;
            size = new Size(w, h); day = daylight; accent = tint;
            if (w < 1 || h < 1) { light.Fill = lens.Fill = rim.Fill = prism.Fill = null; return; }
            rim.Width = prism.Width = Math.Min(168, w * .25 + 16);
            if (recolor)
            {
                rim.Fill = EdgeLight(tint, daylight, false);
                prism.Fill = EdgeLight(tint, daylight, true);
            }
            amplitude = Math.Min(1, Math.Min(w / 440, h / 490));
            var box = Rect.Inflate(new Rect(size), Bleed, Bleed);
            // These translucent layers are vector drawings, not copies of the underlying image.
            var middle = new DrawingGroup();
            var front = new DrawingGroup();
            var ice = ThemeDesign.Mix(tint, Colors.White, .56);
            var ink = daylight ? ThemeDesign.Hex("172531") : ice;
            double k = Math.Min(1.25, Math.Min(w / 476, h / 528));
            using (var dc = middle.Open())
            {
                // A diffuse luminous band and a broken range scale on opposite sides of the subject.
                Bloom(dc, new Point(w * .02, h * .45), k * 193, tint, day ? .23 : .19, false);
                Bloom(dc, new Point(w * .93, h * .21), k * 146, ice, .29, false);
                var scale = new Pen(ThemeDesign.Tint(ink, day ? .46 : .58), 1.1);
                var hair = new Pen(ThemeDesign.Tint(ink, .22), .85);
                var center = new Point(w * .45, h * .46);
                double r = w * .44;
                for (int i = -18; i <= 18; ++i)
                {
                    double a = i * .026;
                    var ray = new Vector(Math.Cos(a), Math.Sin(a));
                    var pt = center + ray * r;
                    dc.DrawLine(i % 6 == 0 ? scale : hair, pt, pt + ray * (i % 6 == 0 ? 14 : 5) * k);
                }
                var axis = center + new Vector(r, 0);
                dc.DrawEllipse(ThemeDesign.Tint(ThemeDesign.Hex("FFFA00"), .96), scale, axis, 4 * k, 4 * k);
            }
            using (var dc = front.Open())
            {
                // Keep defocused highlights out of the face and caption zones, even at maximum travel.
                Bloom(dc, new Point(4, h * .64), 79 * k, ice, .55, false);
                Bloom(dc, new Point(w * .08, h * .60), 26 * k, Colors.White, .49, true);
                Bloom(dc, new Point(w * .965, h * .56), 53 * k, tint, .28, true);
                Bloom(dc, new Point(w * .86, h * .28), 13 * k, Colors.White, .68, false);
                var yellow = ThemeDesign.Tint(ThemeDesign.Hex("FFFA00"), .94);
                var shade = ThemeDesign.Tint(ThemeDesign.Hex("191919"), .69);
                dc.PushTransform(new TranslateTransform(w * .085, h * .52));
                dc.PushTransform(new MatrixTransform(k, 0, -.28 * k, k, 0, 0));
                dc.DrawRectangle(shade, null, new Rect(-2, -1, 25, 17));
                for (int j = 0; j < 3; ++j) dc.DrawRectangle(yellow, null, new Rect(j * 8, 0, 5, 15));
                dc.Pop(); dc.Pop();
            }
            light.Fill = Plate(middle, box); lens.Fill = Plate(front, box);
        }

        internal void Policy(bool show, bool active, int tempo)
        {
            speed = tempo / 100.0;
            light.Visibility = lens.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            // Cache only the intricate contour map and only when it can move. No image or text cache.
            if (show && Atlas.Fill != null)
            {
                var dpi = VisualTreeHelper.GetDpi(Atlas);
                double pixels = Math.Max((size.Width + 2 * Bleed) * dpi.DpiScaleX, (size.Height + 2 * Bleed) * dpi.DpiScaleY);
                double raster = Math.Min(1, 1350 / Math.Max(1, pixels));
                var cache = Atlas.CacheMode as BitmapCache;
                if (cache == null || Math.Abs(cache.RenderAtScale - raster) > .01) Atlas.CacheMode = new BitmapCache(raster);
            }
            else Atlas.CacheMode = null;
            Following = show && active && size.Width > 0 && size.Height > 0;
            if (Following) return;
            target = new Vector();
            Apply(1, 1, 1, 1);
            Stop();
        }

        bool checkedScene;
        internal bool LoadScene(Canvas stage)
        {
            if (!checkedScene)
            {
                checkedScene = true;
                Scene = RelayScene.Open(stage);
            }
            return Scene != null;
        }

        internal void Animate(bool run, bool scene, int tempo)
        {
            if (Scene != null)
            {
                Scene.Policy(run && scene, tempo);
                if (run && scene) Scene.Look(mapShift.X, mapShift.Y);
            }
            // The slow drift is on the map's parent, not the input-driven or wallpaper planes.
            int next = run && Following && Atlas.Fill != null ? tempo : 0;
            if (next == driftTempo) return;
            driftTempo = next;
            // Follow the existing cover clock policy, including F7 and loss of focus.
            rim.Visibility = prism.Visibility = next == 0 ? Visibility.Collapsed : Visibility.Visible;
            rim.BeginAnimation(UIElement.OpacityProperty, next == 0 ? null : RelayScene.Cycle(.61, .15, 11.6 * 100 / next));
            prism.BeginAnimation(UIElement.OpacityProperty, next == 0 ? null : RelayScene.Cycle(.56, -.14, 8.4 * 100 / next));
            drift.BeginAnimation(TranslateTransform.XProperty, next == 0 ? null : RelayScene.Cycle(0, 11, 12.8 * 100 / next));
            drift.BeginAnimation(TranslateTransform.YProperty, next == 0 ? null : RelayScene.Cycle(0, -5, 9.2 * 100 / next));
        }

        internal void Aim(Point pointer, Size bounds)
        {
            if (!Following || bounds.Width < 1 || bounds.Height < 1) return;
            SetTarget(new Vector(Math.Max(-1, Math.Min(1, pointer.X * 2 / bounds.Width - 1)),
                Math.Max(-1, Math.Min(1, pointer.Y * 2 / bounds.Height - 1))) * amplitude);
        }

        internal void Recenter() { SetTarget(new Vector()); }

        void SetTarget(Vector next)
        {
            if (next == target) return;
            target = next;
            if (Ticking) return;
            Ticking = true;
            lastFrame = TimeSpan.MinValue;
            CompositionTarget.Rendering += Frame;
        }

        void Stop()
        {
            if (!Ticking) return;
            CompositionTarget.Rendering -= Frame;
            Ticking = false;
        }

        void Frame(object sender, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (now == lastFrame) return;
            double ms = lastFrame == TimeSpan.MinValue ? 1000.0 / 60 : (now - lastFrame).TotalMilliseconds;
            lastFrame = now;
            Step(ms);
        }

        internal void Step(double ms)
        {
            if (!Ticking) return;
            // Time rather than frame count determines damping on 60/120/144 Hz screens.
            double dt = -Math.Min(64, Math.Max(0, ms)) * speed;
            if (!Apply(1 - Math.Exp(dt / 128), 1 - Math.Exp(dt / 95), 1 - Math.Exp(dt / 76), 1 - Math.Exp(dt / 58))) Stop();
        }

        bool Apply(double far, double mid, double gauge, double near)
        {
            // Non-short-circuit OR: all planes advance on the same compositor tick.
            bool moving = Move(mapShift, 14, 10, far) | Move(lightShift, 28, 19, mid) |
                Move(gaugeShift, -11, -8, gauge) | Move(lensShift, -42, -29, near);
            if (driftTempo != 0 || far >= 1)
                moving |= Move(rimShift, 9, 22, far) | Move(prismShift, -13, -26, near);
            if (Scene != null && Scene.Tracks.Count != 0) Scene.Look(mapShift.X, mapShift.Y);
            return moving;
        }

        bool Move(TranslateTransform plane, double x, double y, double gain)
        {
            x *= target.X; y *= target.Y;
            double dx = x - plane.X, dy = y - plane.Y;
            bool arrived = gain >= 1 || dx * dx + dy * dy < .0009;
            plane.X = arrived ? x : plane.X + dx * gain;
            plane.Y = arrived ? y : plane.Y + dy * gain;
            return !arrived;
        }
    }

    partial class Shell
    {
        MouseDepth depth;

        void InitDepth()
        {
            var stage = Get<Grid>("Stage");
            depth = new MouseDepth(Get<Rectangle>("DepthAtlas"), Get<Rectangle>("DepthLight"), Get<Grid>("DepthGauges"),
                Get<Rectangle>("DepthLens"), Get<Grid>("DepthParticles"), Get<Rectangle>("DepthRim"), Get<Rectangle>("DepthPrism"));
            View.PreviewMouseMove += (s, e) => {
                if (depth.Following && !modal && e.LeftButton == MouseButtonState.Released)
                    depth.Aim(e.GetPosition(stage), stage.RenderSize);
            };
            View.PreviewMouseLeftButtonUp += (s, e) => {
                if (depth.Following && View.IsMouseOver && !modal) depth.Aim(e.GetPosition(stage), stage.RenderSize);
            };
            View.MouseLeave += (s, e) => depth.Recenter();
            View.DpiChanged += (s, e) => UpdateAmbient();
            Get<ToggleButton>("DepthSwitch").Click += (s, e) => UpdateAmbient();
        }

        void ToggleDepth()
        {
            var toggle = Get<ToggleButton>("DepthSwitch");
            if (!CanAnimate || Economy || TargetBlocked || Busy) return;
            toggle.IsChecked = toggle.IsChecked != true;
            UpdateAmbient();
        }

        void SyncDepth(bool eligible)
        {
            var toggle = Get<ToggleButton>("DepthSwitch");
            toggle.IsEnabled = CanAnimate && !Economy && !Busy && !TargetBlocked;
            bool show = toggle.IsChecked == true && toggle.IsEnabled && section != Section.Games &&
                (section == Section.Maintenance || Decorated);
            depth.Policy(show, eligible, theme.Speed);
            // Activation, layout and page changes need not generate a new MouseMove.
            if (depth.Following && View.IsActive && View.IsMouseOver && Mouse.LeftButton == MouseButtonState.Released)
            {
                var stage = Get<Grid>("Stage");
                depth.Aim(Mouse.GetPosition(stage), stage.RenderSize);
            }
        }
    }
}
