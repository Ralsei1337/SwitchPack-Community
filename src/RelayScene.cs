using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace SwitchPack
{
    // The optional, local Chen atlas is a separate 1208 x 1080 composition. The static
    // catalog, custom wallpapers and the editor never supply pixels to these tracks.
    sealed class RelayScene
    {
        const int Width = 1208, Height = 1080;
        readonly Dictionary<AnimationClock, Action> tracks = new Dictionary<AnimationClock, Action>();
        internal ICollection<AnimationClock> Tracks { get { return tracks.Keys; } }
        readonly TranslateTransform city = new TranslateTransform(), water = new TranslateTransform(), wave = new TranslateTransform();
        readonly TranslateTransform background = new TranslateTransform(), actor = new TranslateTransform();
        readonly ScaleTransform breath = new ScaleTransform(1, 1, 666, 638);
        readonly RotateTransform tilt = new RotateTransform(0, 661, 629), head = new RotateTransform(0, 673, 414),
            left = new RotateTransform(0, 552, 510), right = new RotateTransform(0, 740, 552), arc = new RotateTransform(0, 602, 182);
        readonly MatrixTransform frame = new MatrixTransform();
        readonly Canvas root;
        // Frame zero is transparent, leaving the original eyes untouched at rest.
        const int EyeWidth = 76, EyeHeight = 48, EyeStep = 84, Closed = 15;
        readonly TranslateTransform lids = new TranslateTransform();
        readonly FrameworkElement glint;
        readonly Canvas ripples;
        readonly TranslateTransform shine = new TranslateTransform();
        readonly WallpaperEdit filter = new WallpaperEdit();
        readonly BitmapSource atlas;
        readonly List<Action<BitmapSource>> tiles = new List<Action<BitmapSource>>();
        BitmapSource current;
        int tempo;

        internal static RelayScene Open(Canvas stage)
        {
            try
            {
                var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "themes", "operators", "chen-live.png");
                if (!File.Exists(path)) return null;
                using (var stream = File.OpenRead(Safe.FixedPath(path)))
                {
                    // Reject mismatched layouts, including valid PNGs with a different arrangement of cels.
                    if (stream.Length != 1745620) return null;
                    byte[] bytes = Safe.Read(stream, (int)stream.Length);
                    if (Safe.Hash(bytes) != "e1ea344fe9e528c3bb72c5da0c7b3a0795971c146b4eaa497f6dfaf654559150") return null;
                    using (var buffer = new MemoryStream(bytes, false))
                    {
                        var texture = WallpaperImage.Read(buffer, false).Source;
                        if (texture.PixelWidth != 2048 || texture.PixelHeight != 1456) return null;
                        var scene = new RelayScene(texture);
                        stage.Children.Add(scene.root);
                        return scene;
                    }
                }
            }
            catch (Exception) { return null; } // Optional artwork must not block the maintenance hub.
        }

        static Canvas Plane(Canvas parent, params Transform[] transforms)
        {
            var group = new TransformGroup();
            foreach (var transform in transforms) group.Children.Add(transform);
            var plane = new Canvas { Width = Width, Height = Height, RenderTransform = group, UseLayoutRounding = false };
            if (parent != null) parent.Children.Add(plane);
            return plane;
        }

        Image Tile(Canvas parent, int x, int y, int u, int v, int w, int h)
        {
            var image = new Image { Width = w, Height = h, Stretch = Stretch.Fill };
            Canvas.SetLeft(image, x); Canvas.SetTop(image, y);
            parent.Children.Add(image);
            tiles.Add(source => {
                var crop = new CroppedBitmap(source, new Int32Rect(u, v, w, h));
                crop.Freeze();
                image.Source = crop;
            });
            return image;
        }

        RelayScene(BitmapSource texture)
        {
            atlas = texture;
            root = Plane(null, frame);
            // All layers share source coordinates, including the moving lids and the tilted face.
            var horizon = Plane(root, background);
            var dragon = Plane(horizon, arc, water);
            Tile(dragon, 400, 0, 0, 1088, 560, 360);
            // Local highlights stay attached to the flowing water, not to the screen.
            ripples = Plane(dragon);
            ripples.Opacity = .5;
            var halo = new RadialGradientBrush(Color.FromRgb(236, 255, 255), Color.FromArgb(0, 20, 196, 255));
            halo.GradientStops.Add(new GradientStop(Color.FromArgb(162, 90, 234, 255), .34));
            halo.Freeze();
            foreach (Point pt in new[] { new Point(488, 257), new Point(520, 258) })
            {
                var shineSpot = new System.Windows.Shapes.Ellipse { Width = 41, Height = 39, Fill = halo };
                Canvas.SetLeft(shineSpot, pt.X - 20); Canvas.SetTop(shineSpot, pt.Y - 19);
                ripples.Children.Add(shineSpot);
            }
            Tile(Plane(horizon, city), 0, 0, 0, 0, Width, Height);
            Tile(Plane(horizon, wave), 300, 300, 1540, 1088, 330, 190);
            var figure = Plane(root, breath, tilt, actor);
            Tile(Plane(figure, left), 390, 340, 800, 1088, 200, 230);
            Tile(Plane(figure, right), 660, 415, 1010, 1088, 280, 215);
            Tile(figure, 320, 220, 1220, 0, 640, 860);
            var face = Plane(figure, head);
            Tile(face, 560, 250, 570, 1088, 220, 200);
            // Show one cached cel at a time, never crossfade competing iris / lash images.
            var eyes = new Canvas { Width = EyeWidth, Height = EyeHeight, ClipToBounds = true };
            Canvas.SetLeft(eyes, 628); Canvas.SetTop(eyes, 350);
            face.Children.Add(eyes);
            Tile(eyes, 0, 0, 580, 1384, Closed * EyeStep + EyeWidth, EyeHeight).RenderTransform = lids;
            // A short highlight slides along the blade, entirely behind the face.
            var sparkle = new System.Windows.Shapes.Path { Fill = Brushes.White, Stretch = Stretch.None,
                Data = Geometry.Parse("M0 14 L28 12.6 L30 0 L31.6 12.6 L60 14 L31.6 15.3 L30 28 L28 15.3 Z"),
                Width = 60, Height = 28, Opacity = 0, RenderTransform = new RotateTransform(-28, 30, 14) };
            var blade = Plane(figure, shine);
            Panel.SetZIndex(face, 1);
            Canvas.SetLeft(sparkle, 709); Canvas.SetTop(sparkle, 312);
            blade.Children.Add(sparkle); glint = sparkle;
        }

        internal void Arrange(ThemeDesign design, ThemeProfile theme, double w, double h)
        {
            var texture = filter.Filter(atlas, theme.Brightness, theme.Saturation);
            if (current != texture)
            {
                foreach (var set in tiles) set(texture);
                current = texture;
            }
            Vector ignored;
            var area = design.OperatorFrame(new Size(w, h), Width, Height, theme, w * .495, w, true, out ignored);
            frame.Matrix = new Matrix(area.Width / Width, 0, 0, area.Height / Height, area.Left, area.Top);
            root.Opacity = theme.Opacity / 100.0;
        }

        internal void Look(double x, double y)
        {
            background.X = x * .46; background.Y = y * .44;
            actor.X = x * -.51; actor.Y = y * -.43;
        }

        // Quarter phases start and end at neutral with continuous velocity across the seam.
        internal static DoubleAnimationUsingKeyFrames Cycle(double rest, double amount, double seconds)
        {
            var track = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
            track.KeyFrames.Add(new LinearDoubleKeyFrame(rest, TimeSpan.Zero));
            track.KeyFrames.Add(new EasingDoubleKeyFrame(rest + amount, TimeSpan.FromSeconds(seconds / 4), new SineEase { EasingMode = EasingMode.EaseOut }));
            track.KeyFrames.Add(new EasingDoubleKeyFrame(rest - amount, TimeSpan.FromSeconds(seconds * .75), new SineEase { EasingMode = EasingMode.EaseInOut }));
            track.KeyFrames.Add(new EasingDoubleKeyFrame(rest, TimeSpan.FromSeconds(seconds), new SineEase { EasingMode = EasingMode.EaseIn }));
            return track;
        }

        void Attach(IAnimatable part, DependencyProperty property, DoubleAnimationUsingKeyFrames curve)
        {
            curve.SpeedRatio = tempo / 100.0;
            curve.Freeze();
            var clock = curve.CreateClock();
            part.ApplyAnimationClock(property, clock);
            tracks.Add(clock, () => part.ApplyAnimationClock(property, null));
        }

        void Blink()
        {
            var track = new DoubleAnimationUsingKeyFrames {
                RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromSeconds(23.8)
            };
            // Variable spacing, fast downstroke, brief contact, gentler opening. Compensate
            // for SpeedRatio within each blink so the tempo slider only changes the gaps.
            int[] down = { 0, 10, 17, 22, 26, 30, 34, 38, 42, 46, 50, 54, 58, 62, 67, 74 };
            int[] up = { 212, 193, 181, 171, 162, 154, 147, 141, 135, 129, 124, 119, 114, 109, 104 };
            foreach (int start in new[] { 1460, 5440, 11080, 14560, 19270 })
            {
                for (int i = 0; i <= Closed; i++)
                    track.KeyFrames.Add(new DiscreteDoubleKeyFrame(-i * EyeStep, TimeSpan.FromMilliseconds(start + down[i] * tempo / 100.0)));
                for (int i = Closed - 1; i >= 0; i--)
                    track.KeyFrames.Add(new DiscreteDoubleKeyFrame(-i * EyeStep, TimeSpan.FromMilliseconds(start + up[i] * tempo / 100.0)));
            }
            Attach(lids, TranslateTransform.XProperty, track);
        }

        void Shine(IAnimatable part, DependencyProperty property, double peak, double end)
        {
            var track = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromSeconds(4.28) };
            track.KeyFrames.Add(new LinearDoubleKeyFrame(0, TimeSpan.FromMilliseconds(815)));
            track.KeyFrames.Add(new LinearDoubleKeyFrame(peak, TimeSpan.FromMilliseconds(1170)));
            track.KeyFrames.Add(new LinearDoubleKeyFrame(end, TimeSpan.FromMilliseconds(1525)));
            Attach(part, property, track);
        }

        internal void Policy(bool run, int speed)
        {
            if (tempo == (run ? speed : 0)) return;
            foreach (var track in tracks)
            {
                track.Value();
                track.Key.Controller.Remove();
            }
            tracks.Clear();
            tempo = run ? speed : 0;
            if (!run) { Look(0, 0); return; }
            Attach(city, TranslateTransform.XProperty, Cycle(0, -5, 10.6));
            Attach(city, TranslateTransform.YProperty, Cycle(0, 2.8, 9.4));
            Attach(arc, RotateTransform.AngleProperty, Cycle(0, 2.5, 6.3));
            Attach(water, TranslateTransform.YProperty, Cycle(0, 6.5, 4.6));
            Attach(ripples, UIElement.OpacityProperty, Cycle(.5, .49, 2.85));
            Attach(wave, TranslateTransform.XProperty, Cycle(0, 11, 5.7));
            Attach(wave, TranslateTransform.YProperty, Cycle(0, -6.5, 3.55));
            Attach(breath, ScaleTransform.ScaleYProperty, Cycle(1, .018, 3.65));
            Attach(tilt, RotateTransform.AngleProperty, Cycle(0, 1.04, 6.4));
            Attach(head, RotateTransform.AngleProperty, Cycle(0, -2.8, 5.1));
            Attach(left, RotateTransform.AngleProperty, Cycle(0, -4.6, 3.95));
            Attach(right, RotateTransform.AngleProperty, Cycle(0, 5.4, 4.37));
            Blink();
            Shine(glint, UIElement.OpacityProperty, .97, 0);
            Shine(shine, TranslateTransform.XProperty, 70, 140);
            Shine(shine, TranslateTransform.YProperty, -36, -72);
        }
    }

    partial class Shell
    {
        bool preferStill;
        void ToggleRelay()
        {
            if (section != Section.Maintenance || Busy || TargetBlocked || Switching || modal ||
                Button("RelayToggle").Visibility != Visibility.Visible) return;
            preferStill = !preferStill;
            DrawScenery();
            IndexCover(preferStill ? -1 : 1);
        }

        void DrawRelay(bool framed, double w, double h)
        {
            var stage = Get<Canvas>("RelayStage");
            var toggle = Button("RelayToggle");
            bool available = framed && theme.Picture == null && Design.Id == "chen" && Original != null && depth.LoadScene(stage);
            bool show = available && !preferStill;
            stage.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            Get<System.Windows.Shapes.Rectangle>("Terrain").Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            toggle.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
            toggle.Content = show ? "切换静图   F6" : "开启动态   F6";
            toggle.ToolTip = show ? "切回高清静态原画，仅本次运行" : "显示陈千语分层图，轻量或减少动效时显示静帧";
            toggle.Margin = new Thickness(0, 23, w < 400 ? 23 : 86, 0);
            Get<Grid>("BearingDial").Visibility = available && w < 400 ? Visibility.Collapsed : Visibility.Visible;
            if (show) depth.Scene.Arrange(Design, theme, w, h);
        }
    }
}
