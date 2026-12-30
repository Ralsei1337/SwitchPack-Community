using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SwitchPack
{
    partial class Shell
    {
        MusicDeck deck;
        readonly DispatcherTimer playClock = new DispatcherTimer(DispatcherPriority.Background);
        readonly Border[] bars = new Border[AudioSpectrum.Bands];
        Track analyzed;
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
                Text("Elapsed", TimeLabel(seek.Value));
            };
            BuddySwitch("PauseHidden", active => companion.PauseMinimized = active);
            BuddySwitch("SpectrumOn", active => { companion.ShowSpectrum = active; UpdateAnalysis(); });
            Text("QueueHint", QueueInfo);
            var grid = Get<UniformGrid>("SpectrumBars");
            for (int i = 0; i < bars.Length; ++i)
            {
                var brush = ThemeDesign.Tint(ThemeDesign.Mix(ThemeDesign.Hex("FFFA00"), Colors.White, i / (double)bars.Length), .92);
                bars[i] = new Border { Background = brush, Margin = new Thickness(1.5, 0, 1.5, 0),
                    VerticalAlignment = VerticalAlignment.Bottom, Height = 72, RenderTransformOrigin = new Point(.5, 1),
                    RenderTransform = new ScaleTransform(1, 2.0 / 72) };
                grid.Children.Add(bars[i]);
            }
            playClock.Tick += (s, e) => PlayerFrame();
            View.Activated += (s, e) => UpdateAnalysis();
            View.Deactivated += (s, e) => UpdateAnalysis();
            View.StateChanged += (s, e) =>
            {
                if (companion.PauseMinimized && View.WindowState == WindowState.Minimized) deck.Pause();
                UpdateAnalysis();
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
            Text("QueueCount", "播放列表  ·  " + deck.Count);
            Get<StackPanel>("QueueEmpty").Visibility = track == null ? Visibility.Visible : Visibility.Collapsed;
            SetVolumeLabel();
            DrawQueue();
            UpdateAnalysis();
        }

        void DrawQueue()
        {
            var rows = Get<StackPanel>("TrackRows");
            rows.Children.Clear();
            for (int n = 0; n < deck.Count; ++n)
            {
                int index = n;
                var item = deck[n];
                bool current = n == deck.Index;
                var row = new DockPanel { Height = 36 };
                var remove = new Button { Content = "×" };
                remove.Click += (s, e) => { if (!Busy) deck.Remove(index); };
                remove.Style = (Style)View.FindResource("clear");
                remove.ToolTip = "从列表移除：" + item.Title;
                remove.Width = 32;
                remove.Height = 32;
                remove.Padding = new Thickness(0);
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);
                var content = new DockPanel();
                var type = new TextBlock { Text = item.Format, FontSize = 11, Margin = new Thickness(10, 0, 0, 0) };
                type.SetResourceReference(TextBlock.ForegroundProperty, "Sub");
                DockPanel.SetDock(type, Dock.Right);
                content.Children.Add(type);
                var name = new TextBlock { Text = (n + 1).ToString("00") + "    " + item.Title,
                    TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13 };
                name.SetResourceReference(TextBlock.ForegroundProperty, current ? "Blue" : "Ink");
                content.Children.Add(name);
                var play = new Button { Style = (Style)View.FindResource("clear"), Content = content, ToolTip = item.Title,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch };
                if (current) play.SetResourceReference(Control.BackgroundProperty, "BlueBg");
                play.Click += (s, e) => { if (!Busy) { if (index == deck.Index) deck.Toggle(); else deck.Start(index); } };
                row.Children.Add(play);
                rows.Children.Add(row);
            }
        }

        // Analysis is file-only. No timers or decoding when off-page, minimized or busy.
        void UpdateAnalysis()
        {
            if (playerClosed) return;
            bool visible = section == Section.Companion && !Busy && View.WindowState != WindowState.Minimized &&
                (!View.IsVisible || View.IsActive);
            bool runningClock = visible && deck.Playing;
            bool enabled = runningClock && companion.ShowSpectrum && CanAnimate;
            if (analyzed != deck.Current || !companion.ShowSpectrum || (analysis != null && !enabled) || deck.Duration <= 0)
                StopAnalysis();
            if (enabled && analyzed == null) AnalyzeTrack(deck.Current);
            playClock.Interval = TimeSpan.FromMilliseconds(enabled && !theme.Eco ? 50 : 200);
            playClock.IsEnabled = runningClock;
            if (visible) PlayerFrame();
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
            bool show = deck.Playing && spectrum != null && !analysisFailed && CanAnimate;
            bool ready = show && (int)(position * AudioSpectrum.FramesPerSecond) < spectrum.Rows;
            Text("SpectrumHint", deck.Error ?? (deck.Current == null ? "从电脑添加音乐，或直接拖入音频文件" :
                !companion.ShowSpectrum ? "频谱已关闭" : !CanAnimate ? "动效已暂停 · 仍可正常播放" :
                analysisFailed ? "系统无法分析此音频 · 不影响播放" : !deck.Playing ? "播放后显示当前曲目的频谱" :
                ready ? "实时频谱  ·  36 频段" : analysis == null ? "此位置没有频谱数据" : "正在分析本地音频…"));
            for (int i = 0; i < bars.Length; ++i)
            {
                var scale = (ScaleTransform)bars[i].RenderTransform;
                double height = 2 + (ready ? .27 * spectrum.Level(position, i) : 0);
                scale.ScaleY = height / bars[i].Height;
            }
        }
    }
}
