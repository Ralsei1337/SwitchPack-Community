using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;

namespace SwitchPack
{
    sealed class Track
    {
        internal readonly string FileName;
        internal string Title { get { return Path.GetFileNameWithoutExtension(FileName); } }
        internal string Format { get { return Path.GetExtension(FileName).Substring(1).ToUpperInvariant(); } }
        internal Track(string path) { FileName = Validate(path); }

        internal static string Validate(string path)
        {
            var type = Path.GetExtension(path).ToLowerInvariant();
            Safe.Need(type == ".wav" || type == ".mp3", "只支持本地 WAV 或 MP3 文件。");
            string file = Safe.FixedPath(path);
            using (var input = File.OpenRead(file))
            {
                Safe.Need(input.Length >= 44 && input.Length <= 256 * Safe.MiB, "单曲大小应在 44 字节至 256 MiB 之间。");
                var head = Safe.Read(input, 12);
                if (type == ".wav")
                {
                    Safe.Need(BitConverter.ToUInt32(head, 0) == 0x46464952 && BitConverter.ToUInt32(head, 8) == 0x45564157 &&
                        BitConverter.ToUInt32(head, 4) + 8L <= input.Length, "不是有效的 RIFF/WAVE 音频。");
                }
                else
                {
                    // A playlist or URL renamed to .mp3 must never be passed through as media.
                    if (head[0] == 'I' && head[1] == 'D' && head[2] == '3')
                    {
                        int size = 0;
                        for (int i = 6; i < 10; ++i)
                        {
                            Safe.Need(head[i] < 128, "MP3 标签长度无效。");
                            size = (size << 7) + head[i];
                        }
                        input.Position = 10L + size + (head[3] == 4 && (head[5] & 16) != 0 ? 10 : 0);
                        head = Safe.Read(input, 4);
                    }
                    Safe.Need(head[0] == 0xff && (head[1] & 0xe6) == 0xe2 && (head[1] & 0x18) != 8 && (head[2] & 12) != 12 &&
                        (head[2] >> 4) > 0 && (head[2] >> 4) < 15, "未找到 MP3 音频帧。");
                }
            }
            return file;
        }
    }

    interface IAudioOutput : IDisposable
    {
        void Open(string file, Action ready, Action ended, Action error);
        void Play();
        void Pause();
        double Position { get; set; }
        double Duration { get; }
        double Volume { set; }
    }

    sealed class LocalAudioOutput : IAudioOutput
    {
        readonly MediaPlayer player = new MediaPlayer();
        public double Duration { get { return player.NaturalDuration.HasTimeSpan ? player.NaturalDuration.TimeSpan.TotalSeconds : 0; } }
        public double Volume { set { player.Volume = value; } }
        public double Position { get { return player.Position.TotalSeconds; } set { player.Position = TimeSpan.FromSeconds(value); } }
        public void Open(string file, Action ready, Action ended, Action error)
        {
            player.MediaOpened += (s, e) => ready();
            player.MediaEnded += (s, e) => ended();
            player.MediaFailed += (s, e) => error();
            player.Open(new Uri(file, UriKind.Absolute));
        }
        public void Play() { player.Play(); }
        public void Pause() { player.Pause(); }
        public void Dispose() { player.Close(); }
    }

    // One session only: neither paths nor queue contents are part of settings, diagnostics or theme files.
    sealed class MusicDeck : IDisposable
    {
        internal const int Limit = 100;
        readonly List<Track> tracks = new List<Track>();
        readonly Func<IAudioOutput> create;
        readonly Random random = new Random();
        IAudioOutput output;
        internal Action Changed = () => { };
        internal int Index { get; private set; }
        internal int Count { get { return tracks.Count; } }
        internal Track this[int index] { get { return tracks[index]; } }
        internal Track Current { get { return Index < 0 ? null : tracks[Index]; } }
        internal bool Playing { get; private set; }
        internal bool Opening { get; private set; }
        internal string Error { get; private set; }
        internal int Mode { get; set; }
        internal double Duration { get; private set; }
        internal double Position
        {
            get
            {
                if (output == null || Opening) return 0;
                try { return Math.Max(0, Math.Min(Duration, output.Position)); }
                catch (Exception) { return 0; }
            }
        }
        int volume;
        internal int Volume
        {
            get { return volume; }
            set
            {
                volume = Math.Max(0, Math.Min(100, value));
                try { if (output != null) output.Volume = volume / 100.0; }
                catch (Exception) { Fail(); }
            }
        }

        internal MusicDeck(Func<IAudioOutput> factory)
        {
            create = factory;
            Index = -1;
        }

        internal int Add(IEnumerable<string> files)
        {
            int old = Count;
            foreach (string file in files.Take(Limit))
            {
                if (Count == Limit) break;
                try
                {
                    var track = new Track(file);
                    if (!tracks.Any(t => Safe.Ignore.Equals(t.FileName, track.FileName))) tracks.Add(track);
                }
                catch (Exception) { /* A rejected file never enters the session queue. */ }
            }
            if (Index < 0 && Count > 0) Index = 0;
            if (old != Count) Changed();
            return Count - old;
        }

        void CloseTrack()
        {
            var old = output;
            output = null;
            Opening = Playing = false;
            Error = null;
            Duration = 0;
            try { if (old != null) old.Dispose(); }
            catch (Exception) { /* An unavailable sound endpoint must not stop the maintenance workflow. */ }
        }

        void Fail()
        {
            CloseTrack();
            Error = "播放失败，请检查文件和系统音频支持。";
            Changed();
        }

        internal void Start(int index)
        {
            if (index < 0 || index >= Count) return;
            CloseTrack();
            Index = index;
            try
            {
                string path = Track.Validate(Current.FileName);
                var active = create();
                output = active;
                Opening = true;
                active.Volume = volume / 100.0;
                active.Open(path, () =>
                {
                    if (output != active) return;
                    Opening = false;
                    try { Duration = active.Duration; }
                    catch (Exception) { Fail(); return; }
                    if (!(Duration > 0 && Duration <= 7200)) { Fail(); return; }
                    Resume();
                }, () =>
                {
                    if (output != active || !Playing) return;
                    if (Mode == 1 || (Mode == 2 && Count == 1)) { Seek(0); Resume(); }
                    else if (Mode == 0 && Index == Count - 1) { CloseTrack(); Index = 0; Changed(); }
                    else Move(1);
                }, () => { if (output == active) Fail(); });
            }
            catch (Exception) { Fail(); return; }
            Changed();
        }

        void Resume()
        {
            if (output == null) return;
            try { output.Play(); Playing = true; }
            catch (Exception) { Fail(); return; }
            Changed();
        }

        internal void Toggle()
        {
            if (Playing || Opening) Pause();
            else if (output != null) Resume();
            else Start(Index);
        }

        internal void Pause()
        {
            if (Opening) CloseTrack(); // A pending MediaOpened must not resume after a write or minimize.
            else if (Playing)
            {
                try { output.Pause(); Playing = false; }
                catch (Exception) { Fail(); return; }
            }
            else return;
            Changed();
        }

        internal void Move(int direction)
        {
            if (Count == 0) return;
            if (direction > 0 && Mode == 2 && Count > 1) direction = random.Next(1, Count);
            Start((Index + direction + Count) % Count);
        }

        internal void Seek(double seconds)
        {
            if (output == null || Opening || Double.IsNaN(seconds)) return;
            try { output.Position = Math.Max(0, Math.Min(Duration, seconds)); }
            catch (Exception) { Fail(); }
        }

        internal void Remove(int index)
        {
            if (index < 0 || index >= Count) return;
            if (index == Index) CloseTrack();
            tracks.RemoveAt(index);
            if (index < Index || Index >= Count) Index--;
            Changed();
        }

        internal void Clear()
        {
            CloseTrack();
            tracks.Clear();
            Index = -1;
            Changed();
        }

        public void Dispose() { CloseTrack(); }
    }
}
