using System;
using System.IO;
using System.Text;

namespace SwitchPack
{
    // No sound endpoint. One second of nonmusical calibration input in each fixture: tone or noise, then silence.
    sealed class FakeAudio : IAudioOutput
    {
        internal Action Ready, Ended, Failed;
        internal bool Active, Closed;
        public double Volume { get; set; }
        public double Position { get; set; }
        public double Duration { get; set; }
        public void Open(string file, Action ready, Action ended, Action error)
        {
            Ready = ready; Ended = ended; Failed = error; Duration = 45;
        }
        public void Play() { Active = true; }
        public void Pause() { Active = false; }
        public void Dispose() { Closed = true; Active = false; }

        internal static string Signal(string folder, string name, bool noise)
        {
            const int rate = 44100;
            var random = new Random(107);
            var file = Safe.Join(folder, name);
            using (var w = new BinaryWriter(File.Create(file)))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + rate * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2);
                w.Write((short)2); w.Write((short)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(rate * 2);
                for (int i = 0; i < rate; ++i)
                {
                    double value = noise ? random.Next(-18000, 18000) : 18000 * Math.Sin(2 * Math.PI * 1000 * i / rate);
                    w.Write((short)(i < rate / 2 ? value : 0));
                }
            }
            return file;
        }
    }
}
