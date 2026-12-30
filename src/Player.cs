using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Automation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SwitchPack
{
    partial class Shell
    {
        MusicDeck deck;
        readonly DispatcherTimer playClock = new DispatcherTimer(DispatcherPriority.Background);
        readonly Border[] bars = new Border[AudioSpectrum.Bands];
        readonly TranslateTransform[] peaks = new TranslateTransform[AudioSpectrum.Bands];
        readonly RotateTransform discRotation = new RotateTransform();
        Ellipse discProgress, buddyPulse;
        Border deckLight;
        Color lightColor;
        double energy, lastPosition = -1;
        const double DiscArc = 166.51;
        Track displayed, analyzed;
        int displayedIndex = -1;
        AudioSpectrum spectrum;
        CancellationTokenSource analysis;
        bool updatingSeek, analysisFailed, playerClosed;
        int lastVolume = 35;
        const string QueueInfo = "仅本次使用 · 最多 100 首 · 移除不会删除文件";

        void InitMusic(Func<IAudioOutput> output)
        {
            deck = new MusicDeck(output ?? (() => new LocalAudioOutput()));
            deck.Changed = RefreshPlayer;
            On("AddMusic", PickMusic);
            On("PlayTrack", deck.Toggle);
            On("MiniPlay", deck.Toggle);
            On("PrevTrack", () => deck.Move(-1));
            On("NextTrack", () => deck.Move(1));
            On("ClearMusic", () => { deck.Clear(); Text("QueueHint", QueueInfo); });
            var mode = Get<ComboBox>("PlayMode");
            mode.ItemsSource = new[] { "顺序播放", "单曲循环", "随机播放" };
            mode.SelectionChanged += (s, e) =>
            {
                if (!restoringBuddy && mode.SelectedIndex >= 0) companion.Mode = deck.Mode = mode.SelectedIndex;
            };
            var volume = Get<Slider>("Volume");
            volume.ValueChanged += (s, e) =>
            {
                if (restoringBuddy) return;
                deck.Volume = companion.Volume = (int)Math.Round(volume.Value);
                SetVolumeLabel();
            };
            On("MuteTrack", () => volume.Value = deck.Volume == 0 ? lastVolume : 0);
            var seek = Get<Slider>("Seek");
            seek.ValueChanged += (s, e) =>
            {
                if (updatingSeek || !seek.IsEnabled) return;
                deck.Seek(seek.Value);
                // The timer is stopped on pause. Keep both progress indicators in sync while scrubbing.
                Text("Elapsed", TimeLabel(seek.Value));
                discProgress.StrokeDashOffset = DiscArc * (1 - seek.Value / seek.Maximum);
            };
            BuddySwitch("PauseHidden", active => companion.PauseMinimized = active);
            BuddySwitch("SpectrumOn", active => { companion.ShowSpectrum = active; UpdateAnalysis(); });
            Text("QueueHint", QueueInfo);
            deckLight = Get<Border>("DeckLight");
            buddyPulse = Get<Ellipse>("BuddyPulse");
            discProgress = Get<Ellipse>("DiscProgress");
            Get<Path>("DiscReflection").RenderTransform = discRotation;
            var grid = Get<UniformGrid>("SpectrumBars");
            for (int i = 0; i < bars.Length; ++i)
            {
                var brush = ThemeDesign.Tint(ThemeDesign.Mix(ThemeDesign.Hex("FFFA00"), Colors.White, i / (double)bars.Length), .92);
                var column = new Grid { Margin = new Thickness(1, 0, 1, 0) };
                bars[i] = new Border { Background = brush, VerticalAlignment = VerticalAlignment.Bottom,
                    Height = 32, RenderTransformOrigin = new Point(.5, 1), RenderTransform = new ScaleTransform(1, 2.0 / 32) };
                peaks[i] = new TranslateTransform(0, 2);
                column.Children.Add(bars[i]);
                column.Children.Add(new Border { Background = Brushes.White, Height = 1, Opacity = .74,
                    VerticalAlignment = VerticalAlignment.Bottom, RenderTransform = peaks[i] });
                grid.Children.Add(column);
            }
            playClock.Tick += (s, e) => PlayerFrame();
            // Activation and system animation policy are handled together by MotionPolicy.
            View.StateChanged += (s, e) =>
            {
                if (companion.PauseMinimized && View.WindowState == WindowState.Minimized) deck.Pause();
            };
            View.Closed += (s, e) =>
            {
                playerClosed = true;
                playClock.Stop();
                StopAnalysis();
                deck.Dispose();
            };
        }

        void PickMusic()
        {
            if (Busy) return;
            var picker = new OpenFileDialog { Title = "添加电脑上的音频", Multiselect = true, Filter = "本地音频|*.mp3;*.wav" };
            modal = true;
            try { if (picker.ShowDialog(View) == true) AddMusic(picker.FileNames); }
            finally { modal = false; }
        }

        void AddMusic(string[] files)
        {
            if (Busy) return;
            int added = deck.Add(files);
            Text("QueueHint", added == files.Length && added > 0 ? QueueInfo :
                "加入 " + added + " 首 · 跳过重复、无效或超限文件（固定盘，≤256 MiB）");
        }

        static string TimeLabel(double seconds)
        {
            return TimeSpan.FromSeconds(seconds).ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"mm\:ss");
        }

        void SetVolumeLabel()
        {
            if (deck.Volume > 0) lastVolume = deck.Volume;
            Button("MuteTrack").Content = deck.Volume == 0 ? "\uE74F" : "\uE767";
            Button("MuteTrack").ToolTip = deck.Volume == 0 ? "恢复音量" : "静音";
            Get<Slider>("Volume").ToolTip = "音量 " + deck.Volume + "%";
        }

        void RefreshPlayer()
        {
            var track = deck.Current;
            bool active = deck.Playing || deck.Opening;
            bool changed = track != displayed;
            int previous = displayedIndex;
            displayed = track;
            displayedIndex = deck.Index;
            foreach (var id in new[] { "PrevTrack", "NextTrack", "PlayTrack", "ClearMusic" }) Button(id).IsEnabled = track != null;
            foreach (var id in new[] { "MiniPlay", "PlayTrack" })
            {
                Button(id).Content = active ? "\uE769" : "\uE768";
                Button(id).ToolTip = active ? "暂停" : "播放";
            }
            Button("MiniPlay").Visibility = track == null ? Visibility.Collapsed : Visibility.Visible;
            Text("TrackTitle", track == null ? "选择一首喜欢的音乐" : track.Title);
            Text("TrackType", track == null ? "MP3 / WAV" : track.Format);
            Text("PlaybackState", deck.Error != null ? "不可播放" : deck.Opening ? "正在打开" : deck.Playing ? "正在播放" :
                deck.Duration > 0 ? "已暂停" : track == null ? "未添加" : "待播放");
            Text("TrackNumber", track == null ? "–" : (deck.Index + 1).ToString("00"));
            Get<Ellipse>("DiscLabel").Fill = track == null ? Brushes.LightGray : ColorOf("Signal");
            Get<Border>("PlayLight").Background = deck.Error != null ? Brushes.Salmon : active ? ColorOf("Signal") : Brushes.Gray;
            Text("QueueCount", deck.Count.ToString("00") + "  /  " + MusicDeck.Limit);
            if (changed)
            {
                // Opening and MediaOpened are separate callbacks for the same track.
                // Only a new identity gets an entrance. Never move the transport controls.
                discRotation.Angle = 0;
                lastPosition = -1;
                var title = Label("TrackTitle");
                var number = Label("TrackNumber");
                bool interrupt = title.HasAnimatedProperties;
                SettleReveal(title);
                SettleReveal(number);
                if (!interrupt && track != null && Live && !Economy && !Switching && section == Section.Companion)
                {
                    int direction = deck.Index < previous ? -1 : 1;
                    Reveal(title, 13 * direction, 0, 0, 225);
                    Reveal(number, 0, 7 * direction, 18, 190);
                }
            }
            Get<StackPanel>("QueueEmpty").Visibility = track == null ? Visibility.Visible : Visibility.Collapsed;
            SetVolumeLabel();
            DrawQueue(previous);
            UpdateAnalysis();
        }

        // Queue edits always change Count. Preserve focus, scroll and row controls on play/pause and track changes.
        const int QueueRowHeight = 36;
        sealed class QueueEntry
        {
            internal TextBlock Number, Title, Format;
            internal Button Play;
        }
        readonly QueueEntry[] entries = new QueueEntry[MusicDeck.Limit];

        void DrawQueue(int previous)
        {
            var rows = Get<StackPanel>("TrackRows");
            if (rows.Children.Count != deck.Count)
            {
                rows.Children.Clear();
                Array.Clear(entries, 0, entries.Length);
                for (int n = 0; n < deck.Count; ++n) rows.Children.Add(QueueRow(n));
            }
            if (previous >= 0 && previous < deck.Count && previous != deck.Index) MarkQueue(previous, false);
            if (deck.Index < 0) return;
            MarkQueue(deck.Index, true);
            if (previous == deck.Index) return;
            // Scroll only the nested list. BringIntoView would also move a short window's whole player.
            var scroll = Get<ScrollViewer>("QueueScroller");
            double top = deck.Index * QueueRowHeight;
            if (top < scroll.VerticalOffset) scroll.ScrollToVerticalOffset(top);
            else if (scroll.ViewportHeight > 0 && top + QueueRowHeight > scroll.VerticalOffset + scroll.ViewportHeight)
                scroll.ScrollToVerticalOffset(top + QueueRowHeight - scroll.ViewportHeight);
        }

        DockPanel QueueRow(int index)
        {
            var item = deck[index];
            var row = new DockPanel { Height = QueueRowHeight };
            var style = (Style)View.FindResource("clear");
            var remove = new Button { Content = "×", Style = style, ToolTip = "从列表移除：" + item.Title,
                Width = 32, Padding = new Thickness(0) };
            AutomationProperties.SetName(remove, "移除 " + item.Title);
            remove.Click += (s, e) => { if (!Busy) deck.Remove(index); };
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            var content = new DockPanel();
            var entry = entries[index] = new QueueEntry();
            entry.Format = new TextBlock { Text = item.Format, FontSize = 11, FontFamily = WideFace,
                Margin = new Thickness(10, 0, 0, 0) };
            DockPanel.SetDock(entry.Format, Dock.Right);
            content.Children.Add(entry.Format);
            entry.Number = new TextBlock { Text = (index + 1).ToString("00"), Width = 34,
                FontSize = 12, FontFamily = WideFace, FontWeight = FontWeights.Bold };
            content.Children.Add(entry.Number);
            entry.Title = new TextBlock { Text = item.Title, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13 };
            content.Children.Add(entry.Title);
            entry.Play = new Button { Style = style, Content = content, ToolTip = item.Title,
                HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(entry.Play, (index + 1) + "  " + item.Title);
            entry.Play.Click += (s, e) => { if (!Busy) { if (index == deck.Index) deck.Toggle(); else deck.Start(index); } };
            row.Children.Add(entry.Play);
            MarkQueue(index, false);
            return row;
        }

        void MarkQueue(int index, bool current)
        {
            var entry = entries[index];
            if (current) entry.Play.SetResourceReference(Control.BackgroundProperty, "Rail");
            else entry.Play.ClearValue(Control.BackgroundProperty);
            entry.Number.SetResourceReference(TextBlock.ForegroundProperty, current ? "Signal" : "Sub");
            entry.Title.SetResourceReference(TextBlock.ForegroundProperty, current ? "RailInk" : "Ink");
            entry.Format.SetResourceReference(TextBlock.ForegroundProperty, current ? "RailSub" : "Sub");
            AutomationProperties.SetItemStatus(entry.Play, current ? Label("PlaybackState").Text : "");
        }

        // Analysis is file-only. No timers or decoding when off-page, minimized or busy.
        void UpdateAnalysis()
        {
            if (playerClosed || deck == null) return;
            bool visible = section == Section.Companion && !Busy && View.WindowState != WindowState.Minimized &&
                (!View.IsVisible || View.IsActive);
            bool runningClock = visible && deck.Playing;
            bool enabled = runningClock && companion.ShowSpectrum && CanAnimate;
            if (visible && lightColor != Design.Glow)
            {
                lightColor = Design.Glow;
                var glow = new RadialGradientBrush(lightColor, Color.FromArgb(0, lightColor.R, lightColor.G, lightColor.B));
                glow.Freeze();
                deckLight.Background = glow;
            }
            if (analyzed != deck.Current || !companion.ShowSpectrum || (analysis != null && !enabled) || deck.Duration <= 0)
                StopAnalysis();
            if (enabled && analyzed == null) AnalyzeTrack(deck.Current);
            playClock.Interval = TimeSpan.FromMilliseconds(enabled && !Economy ? 50 : 200);
            playClock.IsEnabled = runningClock;
            if (visible) PlayerFrame();
            else if (lastPosition >= 0 || deckLight.Opacity > 0) PaintLevels(0, false);
        }

        void StopAnalysis()
        {
            if (analysis != null) analysis.Cancel();
            analysis = null;
            spectrum = null;
            analyzed = null;
            analysisFailed = false;
        }

        async void AnalyzeTrack(Track track)
        {
            analyzed = track;
            var data = spectrum = new AudioSpectrum();
            using (var stop = analysis = new CancellationTokenSource())
            {
                try
                {
                    await Task.Run(() => AudioDecoder.Analyze(track.FileName, data, stop.Token));
                    if (stop == analysis) analysisFailed = data.Rows == 0;
                }
                catch (Exception) { if (stop == analysis) analysisFailed = true; }
                finally { if (stop == analysis) analysis = null; }
            }
        }

        void PlayerFrame()
        {
            var seek = Get<Slider>("Seek");
            double length = deck.Duration, position = deck.Position;
            updatingSeek = true;
            try
            {
                seek.IsEnabled = length > 0;
                seek.Maximum = length > 0 ? length : 1;
                if (!seek.IsMouseCaptureWithin) seek.Value = position;
            }
            finally { updatingSeek = false; }
            Text("Elapsed", TimeLabel(seek.Value));
            Text("TotalTime", TimeLabel(length));
            discProgress.StrokeDashOffset = length > 0 ? DiscArc * (1 - seek.Value / length) : DiscArc;
            bool show = deck.Playing && spectrum != null && !analysisFailed && CanAnimate;
            bool ready = show && (int)(position * AudioSpectrum.FramesPerSecond) < spectrum.Rows;
            Text("SpectrumHint", deck.Error ?? (deck.Current == null ? "从电脑添加音乐，或直接拖入音频文件" :
                !companion.ShowSpectrum ? "频谱已关闭" : !CanAnimate ? "动效已暂停 · 仍可正常播放" :
                analysisFailed ? "系统无法分析此音频 · 不影响播放" : !deck.Playing ? "播放后显示当前曲目的频谱" :
                ready ? "实时频谱  ·  36 频段" : analysis == null ? "此位置没有频谱数据" : "正在分析本地音频…"));
            PaintLevels(position, ready && !Switching);
        }

        // Use the existing file-analysis clock. Transform-only drawing, no per-frame shapes or secondary timers.
        void PaintLevels(double position, bool ready)
        {
            bool detail = ready && !Economy;
            bool reset = !detail || lastPosition < 0 || position < lastPosition || position - lastPosition > .25;
            double sum = 0;
            for (int i = 0; i < bars.Length; ++i)
            {
                var scale = (ScaleTransform)bars[i].RenderTransform;
                double level = ready ? spectrum.Level(position, i) * .01 : 0;
                double target = 2 + 28 * Math.Sqrt(level);
                double height = scale.ScaleY * bars[i].Height;
                // Fast attack, softer release. Never carry old peaks across a seek, pause or track boundary.
                height = reset ? target : height + (target - height) * (target > height ? .84 : .29);
                scale.ScaleY = height / bars[i].Height;
                double peak = Math.Max(height + 3, reset ? 0 : -peaks[i].Y - 1.35);
                peaks[i].Y = detail && peak > 5.5 ? -peak : 2;
                sum += level;
            }
            double mean = sum / bars.Length;
            energy = reset ? mean : energy + (mean - energy) * (mean > energy ? .56 : .19);
            deckLight.Opacity = detail ? Math.Min(.69, .16 + energy) : 0;
            buddyPulse.Opacity = detail && companion.Enabled ? Math.Min(.86, 1.45 * energy) : 0;
            if (detail) discRotation.Angle = (position % 12) * 30;
            lastPosition = ready ? position : -1;
        }
    }
}
