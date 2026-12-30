using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SwitchPack
{
    partial class Shell
    {
        TextBlock Paragraph(string text, bool strong = false)
        {
            return new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                Foreground = ColorOf(strong ? "Ink" : "Sub"),
                FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
                FontSize = strong ? 15 : 14,
                LineHeight = 23
            };
        }

        Button ActionButton(string title, bool primary)
        {
            var style = (Style)View.Resources[typeof(Button)];
            if (primary)
            {
                style = new Style(typeof(Button), style);
                style.Setters.Add(new Setter(Control.BackgroundProperty, ColorOf("Signal")));
                style.Setters.Add(new Setter(Control.ForegroundProperty, ColorOf("SignalInk")));
                style.Setters.Add(new Setter(Control.BorderBrushProperty, ColorOf("SignalInk")));
                style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
                var locked = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
                locked.Setters.Add(new Setter(Control.BackgroundProperty, ColorOf("Soft")));
                locked.Setters.Add(new Setter(Control.ForegroundProperty, ColorOf("Sub")));
                locked.Setters.Add(new Setter(Control.BorderBrushProperty, ColorOf("Line")));
                style.Triggers.Add(locked);
            }
            var button = new Button { Content = title, Style = style, MinWidth = 96, Margin = new Thickness(9, 0, 0, 0) };
            if (primary) button.Tag = "pill";
            else
            {
                button.Background = ColorOf("Soft");
                button.Foreground = ColorOf("Ink");
                button.BorderBrush = ColorOf("Line");
            }
            return button;
        }

        CheckBox Check(string label, bool initial)
        {
            var text = Paragraph(label);
            text.Foreground = ColorOf("Ink");
            var check = new CheckBox
            {
                Content = text,
                IsChecked = initial,
                Padding = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                VerticalContentAlignment = VerticalAlignment.Center,
                MinHeight = 28,
                Margin = new Thickness(0, 3, 0, 3)
            };
            if (!SystemParameters.HighContrast)
            {
                check.Template = DialogCheckTemplate();
                check.Checked += (s, e) => DrawDialogTick(check);
            }
            AutomationProperties.SetName(check, label);
            return check;
        }

        void DrawDialogTick(CheckBox check)
        {
            if (!DialogActive(check) || check.Template == null) return;
            var tick = check.Template.FindName("tick", check) as UIElement;
            if (tick == null) return;
            // Both strokes travel right. Reveal the fixed path without remeasuring its pen
            // or animating the box, focus border or consent text. The trigger still hides it instantly.
            var clip = tick.Clip as RectangleGeometry;
            if (clip == null)
                tick.Clip = clip = new RectangleGeometry(new Rect(0, 0, 13, 11)) { Transform = new ScaleTransform() };
            Tween(clip.Transform, ScaleTransform.ScaleXProperty, .16, 1, 155, Snap);
        }

        ControlTemplate DialogCheckTemplate()
        {
            var tick = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path), "tick");
            tick.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 1,5 L 4,8 L 11,1"));
            tick.SetValue(System.Windows.Shapes.Shape.StrokeProperty, ColorOf("Card"));
            tick.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 1.8);
            tick.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            tick.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            tick.SetValue(UIElement.VisibilityProperty, Visibility.Hidden);
            var box = new FrameworkElementFactory(typeof(Border), "box");
            box.SetValue(FrameworkElement.WidthProperty, 17.0);
            box.SetValue(FrameworkElement.HeightProperty, 17.0);
            box.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 9, 0));
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            box.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            box.SetValue(Border.BorderBrushProperty, ColorOf("Sub"));
            box.SetValue(Border.BackgroundProperty, ColorOf("Inner"));
            box.AppendChild(tick);
            var line = new FrameworkElementFactory(typeof(DockPanel));
            line.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            line.AppendChild(box);
            var text = new FrameworkElementFactory(typeof(ContentPresenter));
            text.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ContentControl.ContentProperty));
            text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            line.AppendChild(text);
            var template = new ControlTemplate(typeof(CheckBox)) { VisualTree = line };
            var selected = new Trigger { Property = CheckBox.IsCheckedProperty, Value = true };
            selected.Setters.Add(new Setter(Border.BackgroundProperty, ColorOf("Ink"), "box"));
            selected.Setters.Add(new Setter(Border.BorderBrushProperty, ColorOf("Ink"), "box"));
            selected.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "tick"));
            template.Triggers.Add(selected);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, ColorOf("Blue"), "box"));
            template.Triggers.Add(focus);
            return template;
        }

        Style DialogFieldStyle(Type target, Style basis = null)
        {
            var style = new Style(target, basis);
            style.Setters.Add(new Setter(Control.BorderBrushProperty, ColorOf("Line")));
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
            focus.Setters.Add(new Setter(Control.BorderBrushProperty, ColorOf("Ink")));
            style.Triggers.Add(focus);
            return style;
        }

        TextBox Field()
        {
            return new TextBox
            {
                Style = DialogFieldStyle(typeof(TextBox)),
                Background = ColorOf("Inner"),
                Foreground = ColorOf("Ink"),
                CaretBrush = ColorOf("Ink"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                FontSize = 14
            };
        }

        ComboBox DialogPicker(string label)
        {
            var picker = new ComboBox { Style = DialogFieldStyle(typeof(ComboBox), (Style)View.Resources["toolFilter"]),
                MinHeight = 34, FontSize = 14, VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(picker, label);
            return picker;
        }

        Border DialogWarning(string label, string text)
        {
            var panel = new StackPanel();
            var heading = Paragraph(label, true);
            heading.Foreground = ColorOf("Red");
            var detail = Paragraph(text);
            detail.Foreground = ColorOf("Ink");
            detail.LineHeight = 21;
            panel.Children.Add(heading);
            panel.Children.Add(detail);
            return RiskFrame(panel);
        }

        Border RiskFrame(UIElement child)
        {
            return new Border { Background = ColorOf("RedBg"), BorderBrush = ColorOf("Red"),
                BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(12, 7, 12, 8),
                Margin = new Thickness(0, 8, 0, 6), Child = child };
        }

        static void Top(DockPanel root, UIElement element)
        {
            DockPanel.SetDock(element, Dock.Top);
            root.Children.Add(element);
        }

        Button DialogDecision(string title)
        {
            var button = ActionButton(title, true);
            button.MinWidth = 152;
            button.MaxWidth = 248;
            button.Height = 46;
            button.Margin = new Thickness(14, 0, 0, 0);
            if (!SystemParameters.HighContrast)
            {
                button.Template = (ControlTemplate)View.Resources["decision"];
                button.Loaded += (s, e) => LightDecision(button, button.IsMouseOver, initial: true);
                button.MouseEnter += (s, e) => LightDecision(button, true);
                button.MouseLeave += (s, e) => LightDecision(button, false);
                button.IsKeyboardFocusedChanged += (s, e) => LightDecision(button, button.IsMouseOver);
                button.IsEnabledChanged += (s, e) => LightDecision(button, button.IsMouseOver, unlock: button.IsEnabled);
            }
            return button;
        }

        void LightDecision(Button button, bool over, bool initial = false, bool unlock = false)
        {
            if (!button.IsVisible || button.Template == null) return;
            bool active = button.IsEnabled && (over || button.IsKeyboardFocused);
            bool animate = !initial && button.IsEnabled && DialogActive(button);
            var rim = button.Template.FindName("rim", button) as Border;
            if (rim != null) DecisionAccent(rim, UIElement.OpacityProperty, active ? 1 : .68, animate, unlock);

            // The guide is the short line beside the dot, not the label or the press-owned chrome.
            var core = button.Template.FindName("core", button) as Border;
            var row = core == null ? null : core.Child as StackPanel;
            var guide = row == null ? null : row.Children.OfType<Grid>().FirstOrDefault();
            var wire = guide == null ? null : guide.Children.OfType<Border>().FirstOrDefault();
            if (wire == null) return;
            var length = wire.RenderTransform as ScaleTransform;
            if (length == null || length.IsFrozen) wire.RenderTransform = length = new ScaleTransform();
            DecisionAccent(length, ScaleTransform.ScaleXProperty, active ? 1 : .54, animate, unlock);
        }

        void DecisionAccent(DependencyObject part, DependencyProperty property, double to, bool animate, bool unlock)
        {
            double from = (double)part.GetValue(property);
            // These two unbound values must survive removal of a running hover/unlock clock.
            part.SetValue(property, to);
            if (!animate || (from == to && !unlock))
            {
                ((IAnimatable)part).BeginAnimation(property, null);
                return;
            }
            // Announce a newly available action once, without moving focus or deferring input.
            if (unlock && to < 1)
            {
                var pulse = new DoubleAnimationUsingKeyFrames();
                pulse.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, At(0)));
                pulse.KeyFrames.Add(new SplineDoubleKeyFrame(1, At(110), Decel));
                pulse.KeyFrames.Add(new SplineDoubleKeyFrame(to, At(245), Snap));
                Play(part, property, pulse);
            }
            else Tween(part, property, from, to, 175, Decel);
        }

        Button DialogCaption(string glyph, string hint, Action click)
        {
            var button = new Button { Style = (Style)View.Resources["caption"], Content = glyph, ToolTip = hint,
                Foreground = ColorOf("RailInk"), Padding = new Thickness(0),
                Focusable = false, IsTabStop = false, Width = 36, Height = 36 };
            button.Tag = "pill";
            AutomationProperties.SetName(button, hint);
            button.Click += (s, e) => click();
            return button;
        }

        bool DialogMotion { get { return CanAnimate && !Economy && !Busy; } }

        bool DialogActive(FrameworkElement item)
        {
            // ShowDialog deactivates the owner; check the actual window, not the shell's Live flag.
            if (!DialogMotion || !item.IsVisible) return false;
            var window = item as Window ?? Window.GetWindow(item);
            return window != null && window.IsActive && window.WindowState != WindowState.Minimized;
        }

        void DialogIntro(Window window, Action play, params FrameworkElement[] parts)
        {
            RoutedEventHandler enter = null;
            enter = (s, e) =>
            {
                window.Loaded -= enter;
                if (!DialogActive(window)) return;
                play();
                // Settle only this window's decoration, never the owner's clocks or live controls.
                EventHandler settle = (sender, args) =>
                {
                    foreach (var key in motions.Keys.Where(k => parts.Any(p => k.Item1 == p || k.Item1 == p.RenderTransform)).ToArray())
                        ClearMotion(key);
                };
                window.Deactivated += settle;
                window.Closed += settle;
            };
            window.Loaded += enter;
        }

        void RevealDialogPart(FrameworkElement item, int delay)
        {
            if (!DialogActive(item)) return;
            var shift = item.RenderTransform as TranslateTransform;
            if (shift == null || shift.IsFrozen) item.RenderTransform = shift = new TranslateTransform();
            Tween(shift, TranslateTransform.XProperty, -8, 0, 260, Decel, delay);
            Tween(item, UIElement.OpacityProperty, .25, 1, 210, Decel, delay);
        }

        Border DialogHeader(Window window, string label)
        {
            var row = new DockPanel();
            if (!SystemParameters.HighContrast)
            {
                window.WindowStyle = WindowStyle.None;
                WindowChrome.SetWindowChrome(window, new WindowChrome { CaptionHeight = 69, ResizeBorderThickness = new Thickness(5),
                    GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
                var commands = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                WindowChrome.SetIsHitTestVisibleInChrome(commands, true);
                DockPanel.SetDock(commands, Dock.Right);
                row.Children.Add(commands);
                commands.Children.Add(DialogCaption("\uE921", "最小化", () => SystemCommands.MinimizeWindow(window)));
                var zoom = DialogCaption("\uE922", "最大化", () =>
                {
                    if (window.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(window);
                    else SystemCommands.MaximizeWindow(window);
                });
                window.StateChanged += (s, e) =>
                {
                    bool maximized = window.WindowState == WindowState.Maximized;
                    zoom.Content = maximized ? "\uE923" : "\uE922";
                    zoom.ToolTip = maximized ? "还原" : "最大化";
                    AutomationProperties.SetName(zoom, (string)zoom.ToolTip);
                };
                commands.Children.Add(zoom);
                commands.Children.Add(DialogCaption("\uE8BB", "关闭", () => SystemCommands.CloseWindow(window)));
            }

            var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 10, 0) };
            var marker = new DockPanel { IsHitTestVisible = false };
            // Small print registration, never a status or a progress indicator.
            foreach (string code in new[] { "FF00F0", "FFFA00", "00FFA2" })
                marker.Children.Add(new Border { Background = new SolidColorBrush(ThemeDesign.Hex(code)),
                    Width = code == "00FFA2" ? 24 : 6, Height = 3, VerticalAlignment = VerticalAlignment.Center });
            marker.Children.Add(new TextBlock { Text = "SWITCHPACK   /   " + label, FontFamily = WideFace,
                FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = ColorOf("RailSub"), Margin = new Thickness(10, 0, 0, 0) });
            titles.Children.Add(marker);
            var heading = new DockPanel { Margin = new Thickness(0, 1, 0, 0) };
            if (!SystemParameters.HighContrast)
                heading.Children.Add(new Border { Width = 4, Height = 22, Background = ColorOf("Signal"), Margin = new Thickness(0, 0, 10, 0), IsHitTestVisible = false });
            heading.Children.Add(new TextBlock { Text = window.Title, ToolTip = window.Title, TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = ColorOf("RailInk"), FontSize = 24, FontWeight = FontWeights.Bold });
            // The title takes priority; only unused width gets the same hatch as the tool switcher.
            var hatch = new Border { Height = 10, Background = ColorOf("Etch"), Margin = new Thickness(14, 0, 6, 0), IsHitTestVisible = false };
            if (!SystemParameters.HighContrast) heading.Children.Add(hatch);
            titles.Children.Add(heading);
            row.Children.Add(titles);
            if (DialogMotion)
            {
                // Retract the cover, not the stripes: keep their pitch constant at every DPI.
                var cover = new Border { Background = ColorOf("Rail"), RenderTransformOrigin = new Point(1, .5), RenderTransform = new ScaleTransform(0, 1) };
                hatch.Child = cover;
                DialogIntro(window, () =>
                {
                    RevealDialogPart(marker, 0);
                    if (hatch.ActualWidth > 0) Tween(cover.RenderTransform, ScaleTransform.ScaleXProperty, 1, 0, 235, Decel, 25);
                }, marker, cover);
            }
            return new Border { Height = 74, Background = ColorOf("Rail"), Padding = new Thickness(0, 0, 9, 0), Child = row };
        }

        bool Dialog(string title, FrameworkElement main, string action = null, int width = 590, int height = 420,
            Action<Button> init = null, string label = null, bool deviceBound = false)
        {
            return PresentDialog(BuildDialog(title, main, action, width, height, init, label, deviceBound));
        }

        Window BuildDialog(string title, FrameworkElement main, string action = null, int width = 590, int height = 420,
            Action<Button> init = null, string label = null, bool deviceBound = false)
        {
            var area = SystemParameters.WorkArea;
            var d = new Window
            {
                Title = title,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
                Background = ColorOf("Card"),
                Foreground = ColorOf("Ink"),
                FontFamily = View.FontFamily,
                UseLayoutRounding = true,
                SnapsToDevicePixels = true,
                Width = Math.Min(width, area.Width - 8),
                Height = Math.Min(height, area.Height - 8),
                MinWidth = Math.Min(Math.Min(450, width), area.Width - 8),
                MinHeight = Math.Min(main is TextBlock ? 236 : main is DockPanel ? 442 : 330, area.Height - 8)
            };
            BindInputMotion(d);
            TextOptions.SetTextFormattingMode(d, TextFormattingMode.Display);
            // An owned Window has its own resource scope. Supply the palette for the shared control templates only.
            foreach (object key in View.Resources.Keys)
                if (key is string && (View.Resources[key] is Brush || View.Resources[key] is FontFamily))
                    d.Resources[key] = View.Resources[key];
            if (!SystemParameters.HighContrast)
                d.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = View.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)];

            var body = new DockPanel();
            var frame = new Border { Background = ColorOf("Card"), BorderBrush = ColorOf("Line"), BorderThickness = new Thickness(1), Child = body };
            d.Content = frame;
            Top(body, DialogHeader(d, label ?? (action == null ? "INFORMATION" : "CONFIRM")));

            // Cancel stays first in the tab sequence. Apply is never the default button.
            var bar = new DockPanel();
            var footer = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(footer, Dock.Right);
            bar.Children.Add(footer);
            var close = action == null ? DialogDecision("关闭") : ActionButton("取消", false);
            if (action != null) close.MinWidth = 84;
            close.IsCancel = true;
            footer.Children.Add(close);
            Button apply = null;
            if (action != null)
            {
                apply = DialogDecision(action);
                footer.Children.Add(apply);
                apply.Click += (s, e) => { if (apply.IsEnabled && (!deviceBound || !stale)) d.DialogResult = true; };
                if (init != null)
                    init(apply);
            }

            var shortcut = new DockPanel { VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            shortcut.Children.Add(new Border { CornerRadius = new CornerRadius(2), BorderBrush = ColorOf("Sub"),
                Background = ColorOf("Card"), BorderThickness = new Thickness(1, 1, 1, 2),
                Padding = new Thickness(6, 1, 6, 2), Child = new TextBlock { Text = "Esc", FontFamily = new FontFamily("Consolas"),
                    FontSize = 12, Foreground = ColorOf("Sub") } });
            shortcut.Children.Add(new TextBlock { Text = "关闭", Foreground = ColorOf("Sub"), FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
            var guide = new Border { Height = 1, Background = ColorOf("Line"), Margin = new Thickness(14, 0, 6, 0) };
            shortcut.Children.Add(guide);
            bar.Children.Add(shortcut);
            bar.SizeChanged += (s, e) => shortcut.Visibility = e.NewSize.Width >= footer.DesiredSize.Width + 92 ? Visibility.Visible : Visibility.Collapsed;
            var bottom = new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = ColorOf("Line"),
                Background = ColorOf("Inner"), Padding = new Thickness(22, 10, 22, 12), Child = bar };
            DockPanel.SetDock(bottom, Dock.Bottom);
            body.Children.Add(bottom);

            var content = new Border { Padding = new Thickness(22, 16, 22, 16) };
            bool form = main is StackPanel || main is TextBlock;
            if (form)
            {
                var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
                scroll.PreviewMouseWheel += WheelInput;
                if (main is TextBlock && action != null)
                {
                    // Single-paragraph prompts cover irreversible edits and sharing a whole wallpaper.
                    ((TextBlock)main).Foreground = ColorOf("Ink");
                    scroll.Content = RiskFrame(main);
                    scroll.Focusable = scroll.IsTabStop = false;
                }
                else
                    scroll.Content = main;
                content.Child = scroll;
            }
            else
                content.Child = main;
            body.Children.Add(DialogSurface(d, content, guide));
            if (form && !SystemParameters.HighContrast)
            {
                // Use the requested height as an initial cap, not a permanent constraint on resizing.
                frame.Measure(new Size(d.Width, d.Height));
                d.Height = Math.Max(d.MinHeight, Math.Min(d.Height, Math.Ceiling(frame.DesiredSize.Height) + 4));
            }
            FocusManager.SetFocusedElement(d, close);
            if (deviceBound)
            {
                Action invalidate = () =>
                {
                    if (apply != null) apply.IsEnabled = false;
                    content.Child = DialogWarning("设备状态已变", "这份信息已失效。请关闭窗口，重新检测并核对目标。");
                    close.Focus();
                };
                d.Loaded += (s, e) =>
                {
                    TargetInvalidated += invalidate;
                    if (stale) invalidate();
                };
                d.Closed += (s, e) => TargetInvalidated -= invalidate;
            }
            return d;
        }

        // Capture only the frame bounds while both HWNDs still exist. Closing is
        // never deferred and the result is not held for an animation callback.
        Rect DialogBounds(Window dialog)
        {
            var stage = Get<Grid>("Stage");
            if (!DialogMotion || !stage.IsVisible || !dialog.IsVisible || dialog.WindowState == WindowState.Minimized ||
                PresentationSource.FromVisual(dialog) == null || PresentationSource.FromVisual(stage) == null) return Rect.Empty;
            try
            {
                var a = stage.PointFromScreen(dialog.PointToScreen(new Point()));
                var b = stage.PointFromScreen(dialog.PointToScreen(new Point(dialog.ActualWidth, dialog.ActualHeight)));
                return Rect.Intersect(new Rect(a,b), new Rect(stage.RenderSize));
            }
            // A detached window or disappearing display must never prevent dismissal.
            catch (InvalidOperationException) { return Rect.Empty; }
            catch (System.ComponentModel.Win32Exception) { return Rect.Empty; }
        }

        Border FrameCorner(bool right, bool bottom)
        {
            return new Border { Width = 17, Height = 10, BorderBrush = ColorOf("Ink"), IsHitTestVisible = false,
                HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                VerticalAlignment = bottom ? VerticalAlignment.Bottom : VerticalAlignment.Top,
                BorderThickness = new Thickness(right ? 0 : 2, bottom ? 0 : 2, right ? 2 : 0, bottom ? 2 : 0) };
        }

        void RetractDialog(Rect bounds)
        {
            if (bounds.Width < 90 || bounds.Height < 64 || !Live || Economy || TargetBlocked || Switching) return;
            var echo = Get<Grid>("DialogReturn");
            if (echo.Children.Count == 0)
                for (int i = 0; i < 4; i++) echo.Children.Add(FrameCorner(i % 2 != 0, i >= 2));
            foreach (Border corner in echo.Children) corner.BorderBrush = ColorOf("Ink");
            Canvas.SetLeft(echo, bounds.X);
            Canvas.SetTop(echo, bounds.Y);
            echo.Width = bounds.Width;
            echo.Height = bounds.Height;
            var scale = new ScaleTransform();
            echo.RenderTransform = scale;
            // Only four non-interactive corners retract on the owner, never a snapshot of the dialog.
            Tween(scale, ScaleTransform.ScaleXProperty, 1, 1 - 24 / bounds.Width, 175, Decel);
            Tween(scale, ScaleTransform.ScaleYProperty, 1, 1 - 20 / bounds.Height, 175, Decel);
            Tween(echo, UIElement.OpacityProperty, .52, 0, 175, Wipe);
        }

        bool PresentDialog(Window d)
        {
            d.Owner = View;
            var page = section;
            Rect bounds = Rect.Empty;
            d.Closing += (sender, e) => bounds = DialogBounds(d);
            bool result;
            modal = true;
            try
            {
                result = d.ShowDialog() == true;
            }
            finally
            {
                modal = false;
            }
            if (section == page && View.IsActive && !bounds.IsEmpty) RetractDialog(bounds);
            return result;
        }

        FrameworkElement DialogSurface(Window window, Border content, FrameworkElement guide)
        {
            if (!DialogMotion) return content;
            // Scale the plate behind the form, never the chrome, warnings or live hit targets.
            var layers = new Grid { Background = ColorOf("Line") };
            var plate = new Border { Background = ColorOf("Card"), IsHitTestVisible = false };
            layers.Children.Add(plate);
            layers.Children.Add(content);
            // The matching registration marks sit entirely inside the content padding.
            var first = FrameCorner(false, false);
            var last = FrameCorner(true, true);
            first.Margin = last.Margin = new Thickness(7, 5, 7, 5);
            first.Opacity = last.Opacity = .42;
            layers.Children.Add(first);
            layers.Children.Add(last);
            DialogIntro(window, () =>
            {
                PopSurface(plate, 235);
                first.RenderTransform = new TranslateTransform();
                last.RenderTransform = new TranslateTransform();
                Tween(first.RenderTransform, TranslateTransform.XProperty, 11, 0, 185, Decel, 24);
                Tween(last.RenderTransform, TranslateTransform.XProperty, -11, 0, 185, Decel, 56);
                if (!guide.IsVisible || guide.ActualWidth <= 0) return;
                guide.RenderTransform = new ScaleTransform();
                Tween(guide.RenderTransform, ScaleTransform.ScaleXProperty, 0, 1, 205, Decel, 55);
            }, plate, guide, first, last);
            return layers;
        }

        void Message(string title, string text)
        {
            var detail = Paragraph(text);
            detail.Foreground = ColorOf("Ink");
            Dialog(title, detail, null, 560, 420, label: "NOTICE");
        }

        void Help()
        {
            PresentDialog(GuideDialog());
        }

        Window GuideDialog()
        {
            var root = new DockPanel();
            var tools = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var search = Field();
            AutomationProperties.SetName(search, "查找指南章节");
            var clear = ActionButton("清空", false);
            clear.MinWidth = 68;
            clear.Click += (s, e) => { search.Clear(); search.Focus(); };
            DockPanel.SetDock(clear, Dock.Right);
            tools.Children.Add(clear);
            tools.Children.Add(SearchPrompt(search, "查找章节，例如：回退、备份、快捷键"));
            Top(root, tools);
            var count = ToolText("", "RailInk", 13, true);
            Top(root, DialogBand("SwitchPack Community  /  3.0.0-rc.6", count));
            var articles = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = articles };
            root.Children.Add(scroll);
            var topics = new Dictionary<StackPanel, string>();
            Action<string, string> add = (name, text) =>
            {
                var topic = new StackPanel { Margin = new Thickness(0, 4, 0, 3) };
                topic.Children.Add(DialogSection((topics.Count + 1).ToString("00"), name));
                topic.Children.Add(Paragraph(text));
                articles.Children.Add(topic);
                topics.Add(topic, name + " " + text);
            };
            add("初次使用与快捷键", "无需接卡。拖入两套整合包进行比较，或在环境体检中选择电脑副本。工具完全离线，不提供固件、密钥、联网下载或授权绕过功能。\nCtrl+K 切换工具，Esc 返回，F1 打开指南，F5 重新检测设备，F8 查看界面帧间隔。点顶栏「维护中枢」回到首页。");
            add("游戏排障与报错查询", "在首页输入 2xxx-xxxx、0x 开头的 Result 或关键词，回车查询。游戏排障可导入本地 .log / .txt 或扫描所选副本，按 16 位 Title ID 对照报告和附加项。结果只是线索，仍需在主机复测。文件校验仅比对本地 SHA-256。");
            add("连接与保护", "先备份重要资料。关机取卡后使用读卡器，或用 Hekate 的 USB Tools → SD Card。不要选 eMMC。DBI MTP 不支持盘符切换。只支持已有运行环境的 FAT32 / exFAT 可移动卡。卷告警默认只读。仅 Dirty 或 Full Repair Needed 可在「环境体检」或「换包工作台」选择忽略本卡告警，复核后允许读写。刷新、换卡或断开即失效，不清除标记。读错或掉盘请停止。");
            add("导入与预览", "请自备可信的现代 Atmosphère 整合包。用 Ctrl+O 或拖放导入含 atmosphere/package3 和 stratosphere.romfs 的文件夹、ZIP 或系统 tar 支持的未加密 7Z。多套包请先分开。副本对比只读，用 F5 返回设备。离线候选不代表将新增的文件。");
            add("保留规则与变更明细", "Hekate 组件和第三方自启模块默认跳过。旧启动菜单、芯片引导、虚拟系统、存档路径不参与更新。规则按文件生效，不清空目录。点明细上方的操作数字筛选，用 Ctrl+F 查找路径或原因。筛选不缩小写入范围。");
            add("核对与回退", "电脑演练复核源文件，不写入 SD 卡。确认前核对全部明细，换包后安全弹出。SwitchPack.Rollback 只保存变动文件，不是独立备份；恢复只针对最近一笔操作。断线时不要启动主机或删除回退记录。旧文件或记录不符时请先保护数据。");
            add("备份与存档边界", "请先在主机上导出游戏存档。「备份到电脑」只复制可识别的导出目录和所选应用文件，不能读取系统内部存档。备份可能含个人数据，请勿公开。备份中心能重新校验本版备份，并把所选文件另存为新 ZIP，不写回卡。");
            add("插件、双包对比与反馈", "插件排查显示标志，不代表运行状态。暂停单项需单独确认，且会成为最近一次可回退操作。双包对比只比较可识别文件，不生成写入计划。配置差异仅本地显示。操作记录只在本次会话保留，诊断摘要可预览后再保存。");
            add("主题工坊", "拖入 PNG/JPG 自动取色，在「构图调色」中拖动或缩放。「我的主题」支持收藏与导入导出 .sptheme，包含壁纸时会保留整张图片。打开「界面动效」体验按钮按压和切页动画，轻量模式减少特效。「保存主题」只记住本机外观和启动方式，不改变主机主题。");
            add("陪伴空间", "可以关闭助手、更换头像、编辑本地对白。此页可用 Ctrl+O 或拖入 MP3 / WAV 添加音乐，点击才播放，关闭程序后清空列表。「保存偏好」与主题分开。");
            var empty = Paragraph("没有匹配章节。请换一个关键词，或清空搜索。");
            empty.Margin = new Thickness(0, 18, 0, 0);
            articles.Children.Add(empty);
            Action filter = () =>
            {
                string term = search.Text.Trim();
                int visible = 0;
                foreach (var topic in topics)
                {
                    bool match = topic.Value.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
                    topic.Key.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                    if (match) visible++;
                }
                count.Text = visible + " / " + topics.Count + " 章";
                empty.Visibility = visible == 0 ? Visibility.Visible : Visibility.Collapsed;
                scroll.ScrollToHome();
            };
            search.TextChanged += (s, e) => filter();
            filter();
            var dialog = BuildDialog("使用指南", root, null, 726, 664, label: "USER GUIDE");
            EnableFind(dialog, search);
            return dialog;
        }

        Border DialogBand(string title, TextBlock meta)
        {
            var line = new DockPanel();
            meta.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(meta, Dock.Right);
            line.Children.Add(meta);
            var name = Paragraph(title, true);
            name.Foreground = ColorOf("RailInk");
            line.Children.Add(name);
            line.Children.Add(new Border { Height = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 14, 0),
                Background = ColorOf("Etch") });
            return new Border { Background = ColorOf("Rail"), Padding = new Thickness(12, 6, 12, 6), Child = line };
        }

        bool Confirm(string title, string message, string drive)
        {
            return PresentDialog(WriteDialog(title, message, drive));
        }

        async void Devices()
        {
            if (card == null || Busy || stale) return;
            var select = DialogPicker("目标设备");
            if (PresentDialog(DeviceDialog(select)) && !stale && select.SelectedItem != null)
            {
                if (select.SelectedItem == card && !card.IsCopy && !card.Writable) return;
                if (select.SelectedItem != card) card.RevokeWarning();
                card = (Medium)select.SelectedItem;
                await Inspect();
            }
        }

        async void Settings()
        {
            if (Busy) return;
            var picks = new Dictionary<Group, ComboBox>();
            if (!PresentDialog(PolicyDialog(picks))) return;
            var opt = new Options();
            foreach (var pair in picks)
                opt.Rules[pair.Key] = (Policy)pair.Value.SelectedIndex;
            strategy = "Custom";
            rules = opt;
            await Replan();
        }

        Window PolicyDialog(Dictionary<Group, ComboBox> picks)
        {
            var page = new StackPanel();
            var head = new DockPanel();
            var reset = ActionButton("恢复默认规则", false);
            reset.ToolTip = "只修改此窗口中的草稿，选择“更新预览”才会应用";
            DockPanel.SetDock(reset, Dock.Right);
            head.Children.Add(reset);
            head.Children.Add(Paragraph("保留同名文件并补齐缺失项，或按包更新并保留回退副本。完全跳过的类别不作修改。"));
            page.Children.Add(head);
            var count = ToolText("", "RailInk", 13, true);
            var header = DialogBand("文件类别  /  保留策略", count);
            header.Margin = new Thickness(0, 12, 0, 0);
            page.Children.Add(header);
            Action update = () =>
            {
                int edits = picks.Count(p => p.Value.SelectedIndex != (int)rules.For(p.Key));
                count.Text = "已调整  " + edits + " / " + picks.Count + " 类";
            };
            foreach (var group in rules.Rules.Keys.OrderBy(n => (int)n))
            {
                string name = Layout.Names[(int)group];
                var combo = DialogPicker(name);
                combo.Width = 174;
                combo.FontSize = 13;
                combo.ItemsSource = group == Group.Module ? new[] { "完全跳过", "只补缺少的组件", "随包调整旧自启" } :
                    new[] { "完全跳过", "优先保留", "按包更新" };
                combo.SelectedIndex = (int)rules.For(group);
                picks[group] = combo;
                var row = new DockPanel { Margin = new Thickness(12, 4, 4, 4) };
                DockPanel.SetDock(combo, Dock.Right);
                row.Children.Add(combo);
                var item = Paragraph(name, true);
                item.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(item);
                var strip = new Border { BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = ColorOf("Line"), Child = row };
                page.Children.Add(strip);
                combo.SelectionChanged += (s, e) =>
                {
                    strip.Background = combo.SelectedIndex == (int)rules.For(group) ? null : ColorOf("BlueBg");
                    update();
                };
            }
            reset.Click += (s, e) =>
            {
                var defaults = new Options();
                foreach (var pick in picks) pick.Value.SelectedIndex = (int)defaults.For(pick.Key);
            };
            update();
            var limits = Paragraph("启动菜单、存档、游戏、账号与密钥路径不开放替换。选择“随包调整旧自启”会暂存新包未包含的受支持 boot2.flag，不删除模块目录。脚本和第三方系统补丁不在自动部署范围内。");
            limits.Margin = new Thickness(0, 10, 0, 0);
            page.Children.Add(limits);
            if (rules.Quiet) page.Children.Add(DialogWarning("将切换为自定义策略", "更新预览后不再自动暂停全部受支持的模块自启。"));
            return BuildDialog("自定义保留规则", page, "更新预览", 640, 734, label: "FILE POLICIES");
        }

        static readonly string[] Labels =
        {
            "新增",
            "替换",
            "保留",
            "跳过",
            "暂存"
        };
        sealed class Row
        {
            public ActionKind Mode;
            public bool Changes;
            public string Action { get; set; }
            public string Name { get; set; }
            public string Type { get; set; }
            public string Reason { get; set; }
            public string Length { get; set; }
        }

        void Details(Plan selected)
        {
            if (selected != null)
                Review(selected, false);
        }

        Style ReviewHeader()
        {
            // Retain the native header template (column resizing and reordering).
            var style = new Style(typeof(GridViewColumnHeader));
            style.Setters.Add(new Setter(Control.BackgroundProperty, ColorOf("Rail")));
            style.Setters.Add(new Setter(Control.ForegroundProperty, ColorOf("RailInk")));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, TintOf("RailInk", .16)));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 1, 0)));
            style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Left));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 0, 6, 0)));
            style.Setters.Add(new Setter(FrameworkElement.HeightProperty, 34.0));
            return style;
        }

        Style ReviewItem()
        {
            // Keep GridView's presenter and column collection, not the OS theme's hard-coded selection fills.
            var row = new FrameworkElementFactory(typeof(GridViewRowPresenter), "reviewFields");
            row.SetValue(GridViewRowPresenter.ContentProperty, new TemplateBindingExtension(ContentControl.ContentProperty));
            row.SetValue(GridViewRowPresenter.ColumnsProperty, new TemplateBindingExtension(GridView.ColumnCollectionProperty));
            row.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            var line = new FrameworkElementFactory(typeof(Border));
            line.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            line.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            line.SetValue(Border.BorderThicknessProperty, new Thickness(0, 0, 0, 1));
            line.AppendChild(row);
            var style = new Style(typeof(ListViewItem));
            style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(ListViewItem)) { VisualTree = line }));
            style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 34.0));
            style.Setters.Add(new Setter(Control.BackgroundProperty, ColorOf("Card")));
            style.Setters.Add(new Setter(Control.ForegroundProperty, ColorOf("Ink")));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, ColorOf("Line")));
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, ColorOf("Soft")));
            style.Triggers.Add(hover);
            var active = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            active.Setters.Add(new Setter(Control.BackgroundProperty, ColorOf("BlueBg")));
            active.Setters.Add(new Setter(Control.BorderBrushProperty, ColorOf("Blue")));
            style.Triggers.Add(active);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Control.BorderBrushProperty, ColorOf("Ink")));
            style.Triggers.Add(focus);
            return style;
        }

        DataTemplate ReviewCell(string property)
        {
            var cell = new FrameworkElementFactory(typeof(TextBlock), "cell");
            cell.SetBinding(TextBlock.TextProperty, new Binding(property));
            cell.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            cell.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 0, 6, 0));
            if (property == "Length")
            {
                cell.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Right);
                cell.SetValue(TextBlock.FontFamilyProperty, WideFace);
                cell.SetValue(System.Windows.Documents.Typography.NumeralAlignmentProperty, FontNumeralAlignment.Tabular);
            }
            // All bindings, including tooltips, are to the display Row, never the underlying plan item.
            if (property == "Name" || property == "Type" || property == "Reason")
                cell.SetBinding(FrameworkElement.ToolTipProperty, new Binding(property));
            var template = new DataTemplate { VisualTree = cell };
            if (property == "Action")
            {
                cell.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
                foreach (var name in Labels)
                {
                    string color = name == "新增" ? "Green" : name == "替换" || name == "暂存" ? "Red" : "Sub";
                    var cue = new DataTrigger { Binding = new Binding(property), Value = name };
                    cue.Setters.Add(new Setter(TextBlock.ForegroundProperty, ColorOf(color), "cell"));
                    template.Triggers.Add(cue);
                }
            }
            return template;
        }

        static void ResetReviewFields(object sender, DependencyPropertyChangedEventArgs e)
        {
            // A recycled presenter must not pass a delayed reveal on to the next file.
            var fields = (GridViewRowPresenter)sender;
            fields.DataContextChanged -= ResetReviewFields;
            fields.BeginAnimation(UIElement.OpacityProperty, null);
            var shift = fields.RenderTransform as TranslateTransform;
            if (shift != null && !shift.IsFrozen) shift.BeginAnimation(TranslateTransform.XProperty, null);
        }

        void RevealReviewRows(ListView list, ScrollViewer viewport)
        {
            if (!DialogMotion || !list.IsVisible || viewport == null || !viewport.CanContentScroll ||
                VirtualizingPanel.GetScrollUnit(list) != ScrollUnit.Item) return;

            // Logical scrolling: skip cached containers outside the viewport, even after a deep scroll.
            int first = (int)viewport.VerticalOffset;
            int visible = Math.Min(6, (int)Math.Ceiling(viewport.ViewportHeight));
            for (int i = 0; i < visible && first + i < list.Items.Count; i++)
            {
                var item = list.ItemContainerGenerator.ContainerFromIndex(first + i) as ListViewItem;
                if (item == null || !item.IsVisible || item.Template == null) continue;
                var fields = item.Template.FindName("reviewFields", item) as GridViewRowPresenter;
                if (fields == null) continue;
                // Leave selection, focus and the full row hit area stationary.
                fields.DataContextChanged -= ResetReviewFields;
                fields.DataContextChanged += ResetReviewFields;
                RevealDialogPart(fields, i * 45);
            }
        }

        bool Review(Plan selected, bool restoring, string title = null)
        {
            return PresentDialog(ReviewDialog(selected, restoring, title));
        }

        Window ReviewDialog(Plan selected, bool restoring, string title = null)
        {
            var root = new DockPanel();
            bool offline = selected.Target == null;
            var heading = new DockPanel();
            string scope = offline ? "包内候选 · 尚未与目标比对" : selected.Target.IsCopy ? "电脑副本 · 只读对比" :
                "SD 卡  " + selected.Target.Root.Substring(0, 2) + "  /  " + selected.Target.Format;
            heading.Children.Add(Paragraph(scope, true));
            var count = ToolText("", "Ink", 14, true);
            count.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(count, Dock.Right);
            heading.Children.Add(count);
            heading.Children.Add(new Border { Height = 1, Background = ColorOf("Line"), Margin = new Thickness(14, 0, 14, 0) });
            Top(root, heading);

            // An offline Add is only a candidate. Do not imply a comparison, even with a zero.
            var modes = offline ? new[] { ActionKind.Add, ActionKind.Ignore } : (ActionKind[])Enum.GetValues(typeof(ActionKind));
            var options = offline ? new[] { "全部文件", "候选", "跳过" } : new[] { "全部文件", "只看变更" }.Concat(Labels).ToArray();
            var filter = DialogPicker("按操作筛选");
            filter.ItemsSource = options;
            filter.SelectedIndex = 0;
            filter.Width = 124;
            filter.Margin = new Thickness(0, 0, 10, 0);
            int firstMode = options.Length - modes.Length;
            var stats = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(-3, 10, -3, 6) };
            // The leading total is a shortcut, not an additional operation category.
            for (int i = 0; i < modes.Length + 1; i++)
            {
                int index = firstMode + i - 1;
                bool total = i == 0;
                string caption = total && !offline ? "变更合计" : options[index];
                int amount = total ? (offline ? selected.Items.Count : selected.Changes) : selected.Count(modes[i - 1]);
                var tab = new Button { Style = (Style)View.Resources[typeof(Button)], Tag = "tile", Height = 68,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(3, 0, 3, 0),
                    Padding = new Thickness(0), ToolTip = index == 0 ? "查看全部操作" : "按此操作筛选，再点一次查看全部" };
                AutomationProperties.SetName(tab, caption + "：" + amount.ToString("N0"));
                tab.Click += (s, e) => filter.SelectedIndex = filter.SelectedIndex == index ? 0 : index;
                string tone = total ? "Signal" : amount == 0 ? "Sub" : caption == "新增" ? "Green" :
                    caption == "替换" || caption == "暂存" ? "Red" : "Ink";
                var tile = Readout(caption, amount, tone);
                if (total) ((TextBlock)tile.Children[1]).Foreground = ColorOf("RailInk");
                tab.Content = tile;
                stats.Children.Add(tab);
            }
            Top(root, stats);
            // The same filters remain reachable from the picker in a short window.
            root.SizeChanged += (s, e) => stats.Visibility = e.NewSize.Height < 345 ? Visibility.Collapsed : Visibility.Visible;
            var controls = new DockPanel { Margin = new Thickness(0, 5, 0, 10) };
            Top(root, controls);
            controls.Children.Add(filter);
            var clear = ActionButton("重置", false);
            clear.MinWidth = 64;
            DockPanel.SetDock(clear, Dock.Right);
            controls.Children.Add(clear);
            var search = Field();
            search.ToolTip = "按路径、类别或原因筛选（Ctrl+F）";
            AutomationProperties.SetName(search, "按路径、类别或原因筛选");
            controls.Children.Add(SearchPrompt(search, "路径、类别或原因"));
            clear.Click += (s, e) => { filter.SelectedIndex = 0; search.Clear(); search.Focus(); };
            var note = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            if (restoring)
                note.Children.Add(ToolText("筛选只影响显示。继续确认将核对全部 " + selected.Changes.ToString("N0") + " 项变更。", "Gold", 13, true));
            if (selected.Input != null && !String.IsNullOrEmpty(selected.Input.Signature))
            {
                string hash = selected.Input.Signature;
                var fingerprint = ToolText("清单指纹   /   " + (hash.Length > 20 ? hash.Substring(0, 20) + "…" : hash) + "    仅含可识别文件，不是官方签名。");
                fingerprint.ToolTip = hash;
                note.Children.Add(fingerprint);
            }
            DockPanel.SetDock(note, Dock.Bottom);
            root.Children.Add(note);
            var view = new GridView { ColumnHeaderContainerStyle = ReviewHeader() };
            var list = new ListView { View = view, Background = ColorOf("Card"), Foreground = ColorOf("Ink"),
                BorderBrush = ColorOf("Line"), BorderThickness = new Thickness(1), Padding = new Thickness(0),
                FontSize = 13, ItemContainerStyle = ReviewItem() };
            AutomationProperties.SetName(list, "文件明细");
            var results = new Grid();
            results.Children.Add(list);
            var none = Paragraph("没有匹配项，请更改筛选条件或重置。");
            none.HorizontalAlignment = HorizontalAlignment.Center;
            none.VerticalAlignment = VerticalAlignment.Center;
            none.Margin = new Thickness(0, 34, 0, 0);
            none.IsHitTestVisible = false;
            results.Children.Add(none);
            root.Children.Add(results);
            VirtualizingStackPanel.SetIsVirtualizing(list, true);
            VirtualizingStackPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
            ScrollViewer viewport = null;
            if (DialogMotion)
                list.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) =>
                {
                    // GridView also has a separate scroll viewer for its column headers.
                    var viewer = e.OriginalSource as ScrollViewer;
                    if (viewer != null && viewer.TemplatedParent == list) viewport = viewer;
                }), true);
            var names = new[] { "操作", "相对路径", "类别", selected.Input != null ? "包内大小" : "还原大小", "说明" };
            var props = new[] { "Action", "Name", "Type", "Length", "Reason" };
            double[] widths = { 68, 318, 157, 102, 231 };
            for (int i = 0; i < names.Length; i++)
                view.Columns.Add(new GridViewColumn { Header = names[i], Width = widths[i], CellTemplate = ReviewCell(props[i]) });
            // Let the list breathe when expanded, without fighting a manual column resize.
            var pathColumn = view.Columns[1];
            double lastWidth = pathColumn.Width;
            list.SizeChanged += (s, e) =>
            {
                if (pathColumn.Width != lastWidth) return;
                lastWidth = Math.Max(182, Math.Floor(e.NewSize.Width) - (widths.Sum() - widths[1]) - 26);
                pathColumn.Width = lastWidth;
            };
            var rows = selected.Items.OrderByDescending(i => i.Changes).Select(i => new Row {
                Mode = i.Mode, Changes = i.Changes, Action = offline && i.Mode == ActionKind.Add ? "候选" : Labels[(int)i.Mode],
                Name = i.Kind == Group.Protected ? "（排除项 · 不展示文件名）" : i.Path, Type = Layout.Names[(int)i.Kind],
                Length = i.Mode == ActionKind.Park || i.Kind == Group.Protected ? "—" : Safe.Size(i.Length),
                Reason = !offline && selected.Target.IsCopy && i.Mode == ActionKind.Update ? "与副本内容不同（只读）" : i.Why
            }).ToList();
            bool revealPending = false;
            int lastFilter = -1;
            string lastQuery = null;
            Action update = () =>
            {
                var q = search.Text.Trim();
                int f = filter.SelectedIndex;
                if (f == lastFilter && string.Equals(q, lastQuery, StringComparison.OrdinalIgnoreCase)) return;
                bool switched = lastFilter >= 0 && f != lastFilter;
                lastFilter = f;
                lastQuery = q;
                for (int j = 0; j < stats.Children.Count; ++j)
                {
                    var tab = (Button)stats.Children[j];
                    bool on = f == firstMode + j - 1;
                    tab.Background = ColorOf(j == 0 ? "Rail" : on ? "BlueBg" : "Inner");
                    tab.BorderBrush = ColorOf(on ? (j == 0 ? "Signal" : "Ink") : "Line");
                    tab.BorderThickness = new Thickness(1, 1, 1, on ? 3 : 1);
                    if (switched && on) SettleReadout((StackPanel)tab.Content);
                }
                list.ItemsSource = f == 0 && q.Length == 0 ? rows : rows.Where(r =>
                    (f == 0 || (f < firstMode ? r.Changes : r.Mode == modes[f - firstMode])) &&
                    (q.Length == 0 || (r.Name + " " + r.Type + " " + r.Reason).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                count.Text = "显示  " + list.Items.Count.ToString("N0") + " / " + rows.Count.ToString("N0") + " 项";
                none.Visibility = list.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                // Coalesce changes until WPF has arranged the latest set of recycled containers.
                if (revealPending || !list.IsVisible || list.Items.Count == 0 || !DialogMotion) return;
                revealPending = true;
                list.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                {
                    revealPending = false;
                    RevealReviewRows(list, viewport);
                }));
            };
            search.TextChanged += (s, e) => update();
            filter.SelectionChanged += (s, e) => update();
            update();
            var dialog = BuildDialog(title ?? (restoring ? "回退明细" : offline ? "包内文件明细" : "变更明细"), root,
                restoring ? "继续确认" : null, 956, 664, label: "CHANGE REVIEW", deviceBound: !offline);
            dialog.MinWidth = Math.Min(dialog.Width, 660);
            EnableFind(dialog, search);
            return dialog;
        }

        Window BackupDialog(Medium target, CheckBox saves, CheckBox apps, CheckBox settings, CheckBox risk)
        {
            var page = new StackPanel();
            var categories = new[] { saves, apps, settings };
            var count = ToolText("", "RailInk", 13, true);
            page.Children.Add(Paragraph("将可识别的文件复制到电脑上的新 ZIP。不写回 SD 卡，也不能直接读取系统或虚拟系统内部的存档。"));
            var contents = DialogBand("备份范围", count);
            contents.Margin = new Thickness(0, 12, 0, 4);
            page.Children.Add(contents);
            foreach (var field in categories)
                page.Children.Add(new Border { BorderBrush = ColorOf("Line"), BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(10, 4, 8, 4), Child = field });
            bool warning = !target.Writable || target.IgnoringWarning;
            page.Children.Add(DialogWarning(warning ? "读取风险与隐私" : "隐私提示",
                "导出文件未经加密，可能包含个人信息，请勿上传。异常中断的 .partial 不能当作完整备份。" +
                (warning ? "\n当前卡存在告警。如遇读错、掉盘，请不要继续。大量读取也有风险，建议仅导出最重要的资料。" : "")));
            if (warning) page.Children.Add(risk);
            return BuildDialog("备份到电脑 · " + target.Root.Substring(0, 2), page, "选择保存位置", 620, 616, apply =>
            {
                Action update = () =>
                {
                    int amount = categories.Count(c => c.IsChecked == true);
                    count.Text = "已选  " + amount + " / " + categories.Length + " 类";
                    apply.IsEnabled = amount > 0 && !stale && (!warning || risk.IsChecked == true);
                };
                foreach (var c in categories.Concat(new[] { risk }))
                {
                    c.Checked += (o, e) => update();
                    c.Unchecked += (o, e) => update();
                }
                update();
            }, "BACKUP", true);
        }

        async void Export()
        {
            if (Busy)
                return;
            if (card == null || stale || (card.Writable && history == null))
            {
                Message("未识别到 SD 卡", "请连接有盘符的可移动卡，点击刷新。");
                return;
            }

            if (card.IsCopy || !card.Exportable)
            {
                Message("不可导出", "仅支持从已识别的 Switch 可移动卡导出；本地对比模式不复制文件。");
                return;
            }

            var target = card;
            var saves = Check("已导出的存档目录：JKSV、Checkpoint、EdiZon、DBI 等", true);
            var apps = Check("自制软件主程序与悬浮菜单（不含大型游戏资源）", false);
            var settings = Check("可识别的个人设置、超频参数、帧率配置和金手指文本", false);
            var risk = Check("了解读取风险，仅从卡读取所选资料到电脑", false);
            if (!PresentDialog(BackupDialog(target, saves, apps, settings, risk)) || stale || target != card) return;
            var save = new SaveFileDialog
            {
                Title = "另存为新的本地 ZIP",
                Filter = "备份 (*.zip)|*.zip",
                FileName = "SwitchPack-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip",
                OverwritePrompt = false
            };
            if (save.ShowDialog(View) != true || stale || target != card)
                return;
            string title = save.FileName, answer = null;
            bool doSaves = saves.IsChecked == true, doApps = apps.IsChecked == true, doConfig = settings.IsChecked == true, agreed = risk.IsChecked == true;
            BackupAudit result = null;
            if (await Work(Operation.Backup, "准备本地副本…", false, (log, ct) => answer = Backup.Export(target, title, doSaves, doApps, doConfig, log, ct, agreed, a => result = a)))
            {
                audit = result;
                if (section == Section.Backups) RenderSection();
                Message("已完成本地备份", answer + "\n可在备份中心查看这份清单。");
            }
        }
    }
}
