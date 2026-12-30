using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace SwitchPack
{
    // One immutable row per 50 ms, published only after all bins have been written. No desktop audio capture.
    sealed class AudioSpectrum
    {
        internal const int Bands = 36, FramesPerSecond = 20, Window = 2048;
        const int MaxFrames = FramesPerSecond * 60 * 120;
        readonly byte[] bins = new byte[Bands * MaxFrames];
        readonly double[] real = new double[Window], imaginary = new double[Window];
        readonly double[] hann = new double[Window];
        readonly int[] bands = new int[Window / 2];
        int rate, channels, count, untilNext;
        long samples;
        volatile int published;
        internal int Rows { get { return published; } }
        internal bool Full { get { return Rows >= MaxFrames; } }

        internal void Configure(int hz, int channelCount)
        {
            Safe.Need(hz >= 8000 && hz <= 192000 && channelCount >= 1 && channelCount <= 2, "频谱不支持此采样格式。");
            rate = hz;
            channels = channelCount;
            for (int i = 0; i < Window; ++i) hann[i] = .5 - .5 * Math.Cos(2 * Math.PI * i / (Window - 1));
            double top = Math.Min(hz * .5, 16000);
            for (int k = 1; k < bands.Length; ++k)
                bands[k] = Math.Max(0, (int)(Bands * Math.Log((double)k * hz / Window / 48) / Math.Log(top / 48)));
            untilNext = rate / FramesPerSecond;
        }

        internal int Level(double seconds, int band)
        {
            int index = (int)(seconds * FramesPerSecond);
            return index >= 0 && index < published ? bins[index * Bands + band] : 0;
        }

        // PCM16, mono/stereo. Keep the latest time window in a ring across decoder buffer boundaries.
        readonly double[] ring = new double[Window];
        internal void Feed(byte[] pcm, int length, CancellationToken stop)
        {
            Safe.Need(channels != 0 && length <= pcm.Length && length % (channels * 2) == 0, "PCM 数据长度无效。");
            for (int i = 0; i < length && !Full; i += channels * 2)
            {
                double value = BitConverter.ToInt16(pcm, i);
                if (channels == 2) value = (value + BitConverter.ToInt16(pcm, i + 2)) * .5;
                ring[count] = value / 32768.0;
                count = (count + 1) & (Window - 1);
                samples++;
                if (--untilNext != 0) continue;
                stop.ThrowIfCancellationRequested();
                Transform();
                untilNext = (int)(((long)published + 1) * rate / FramesPerSecond - samples);
            }
        }

        void Transform()
        {
            for (int i = 0, reverse = 0; i < Window; ++i)
            {
                real[reverse] = ring[(count + i) & (Window - 1)] * hann[i];
                imaginary[reverse] = 0;
                int bit = Window / 2;
                while ((reverse & bit) != 0) { reverse ^= bit; bit >>= 1; }
                reverse ^= bit;
            }
            for (int size = 2; size <= Window; size *= 2)
            {
                double wr = Math.Cos(-2 * Math.PI / size), wi = Math.Sin(-2 * Math.PI / size);
                for (int block = 0; block < Window; block += size)
                {
                    double r = 1, im = 0;
                    for (int j = block; j < block + size / 2; ++j)
                    {
                        int k = j + size / 2;
                        double a = r * real[k] - im * imaginary[k], b = im * real[k] + r * imaginary[k];
                        real[k] = real[j] - a;
                        imaginary[k] = imaginary[j] - b;
                        real[j] += a;
                        imaginary[j] += b;
                        double next = r * wr - im * wi;
                        im = r * wi + im * wr;
                        r = next;
                    }
                }
            }
            int offset = published * Bands;
            for (int k = 1; k < bands.Length; ++k)
            {
                int band = bands[k];
                if (band >= Bands) break;
                double power = (real[k] * real[k] + imaginary[k] * imaginary[k]) * 16 / (Window * Window);
                if (power < .0000001) continue;
                int level = (int)Math.Min(100, 100 + Math.Log10(power) * 14.28);
                if (level > bins[offset + band]) bins[offset + band] = (byte)level;
            }
            published++;
        }
    }

    // Media Foundation is a Windows component. Only the explicitly selected, validated fixed-disk file is decoded.
    // Unused COM slots are kept in SDK order (IMFMediaType and IMFSample both begin with 30 IMFAttributes methods).
    static class AudioDecoder
    {
        const int Audio = -3;
        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern void MFStartup(int version, int flags);
        [DllImport("mfplat.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int MFShutdown();
        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern void MFCreateMediaType(out IMediaType type);
        [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode, PreserveSig = false), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern void MFCreateSourceReaderFromURL(string path, IntPtr attributes, out IReader reader);

        [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IReader
        {
            void GetStreamSelection(); void SetStreamSelection(); void GetNativeMediaType();
            void GetCurrentMediaType(int stream, out IMediaType format);
            void SetCurrentMediaType(int stream, IntPtr reserved, IMediaType format);
            void SetCurrentPosition();
            void ReadSample(int stream, int options, out int actual, out int flags, out long time, out ISample sample);
        }

        [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMediaType
        {
            void GetItem(); void GetItemType(); void CompareItem(); void Compare();
            void GetUInt32([In] ref Guid key, out int value);
            void GetUInt64(); void GetDouble(); void GetGuid(); void GetStringLength(); void GetString();
            void GetAllocatedString(); void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown();
            void SetItem(); void DeleteItem(); void DeleteAllItems(); void SetUInt32([In] ref Guid key, int value);
            void SetUInt64(); void SetDouble(); void SetGuid([In] ref Guid key, [In] ref Guid value);
        }

        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISample
        {
            void GetItem(); void GetItemType(); void CompareItem(); void Compare(); void GetUInt32(); void GetUInt64();
            void GetDouble(); void GetGuid(); void GetStringLength(); void GetString(); void GetAllocatedString();
            void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown(); void SetItem();
            void DeleteItem(); void DeleteAllItems(); void SetUInt32(); void SetUInt64(); void SetDouble(); void SetGuid();
            void SetString(); void SetBlob(); void SetUnknown(); void LockStore(); void UnlockStore(); void GetCount();
            void GetItemByIndex(); void CopyAllItems(); void GetSampleFlags(); void SetSampleFlags(); void GetSampleTime();
            void SetSampleTime(); void GetSampleDuration(); void SetSampleDuration(); void GetBufferCount(); void GetBufferByIndex();
            void ConvertToContiguousBuffer(out IBuffer buffer);
        }

        [ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IBuffer
        {
            void Lock(out IntPtr address, out int capacity, out int used);
            void Unlock();
        }

        static void Release(object value) { if (value != null) Marshal.ReleaseComObject(value); }

        internal static void Analyze(string path, AudioSpectrum spectrum, CancellationToken stop)
        {
            path = Track.Validate(path);
            stop.ThrowIfCancellationRequested();
            IReader reader = null;
            IMediaType wanted = null, actual = null;
            MFStartup(0x20070, 0);
            try
            {
                MFCreateSourceReaderFromURL(path, IntPtr.Zero, out reader);
                MFCreateMediaType(out wanted);
                var major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
                var audio = new Guid("73647561-0000-0010-8000-00aa00389b71");
                var subtype = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
                var pcm = new Guid("00000001-0000-0010-8000-00aa00389b71");
                var bits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
                var rate = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
                var channels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
                wanted.SetGuid(ref major, ref audio);
                wanted.SetGuid(ref subtype, ref pcm);
                wanted.SetUInt32(ref bits, 16);
                reader.SetCurrentMediaType(Audio, IntPtr.Zero, wanted);
                reader.GetCurrentMediaType(Audio, out actual);
                int hz, channelCount, depth;
                actual.GetUInt32(ref bits, out depth);
                actual.GetUInt32(ref rate, out hz);
                actual.GetUInt32(ref channels, out channelCount);
                Safe.Need(depth == 16, "系统解码格式不可用。");
                spectrum.Configure(hz, channelCount);
                var bytes = new byte[32768];
                int empty = 0;
                while (!spectrum.Full)
                {
                    stop.ThrowIfCancellationRequested();
                    ISample sample = null;
                    IBuffer buffer = null;
                    try
                    {
                        int stream, flags;
                        long timestamp;
                        reader.ReadSample(Audio, 0, out stream, out flags, out timestamp, out sample);
                        if ((flags & 2) != 0) break;
                        Safe.Need((flags & 0x21) == 0 && empty++ < 100, "音频流中断或格式改变。");
                        if (sample == null) continue;
                        sample.ConvertToContiguousBuffer(out buffer);
                        IntPtr address;
                        int capacity, length;
                        buffer.Lock(out address, out capacity, out length);
                        try
                        {
                            Safe.Need(length >= 0 && length <= capacity && length <= 4 * Safe.MiB, "无效的音频数据。");
                            if (bytes.Length < length) bytes = new byte[length];
                            if (length > 0) Marshal.Copy(address, bytes, 0, length);
                        }
                        finally { buffer.Unlock(); }
                        if (length > 0) { empty = 0; spectrum.Feed(bytes, length, stop); }
                    }
                    finally { Release(buffer); Release(sample); }
                }
            }
            finally { Release(actual); Release(wanted); Release(reader); MFShutdown(); }
        }
    }
}
