using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace LightAudio
{
    internal sealed class MixFormat
    {
        internal int Channels, Rate, Bits, BlockAlign;
        internal bool Float;
        internal int OutputChannels { get { return Channels == 1 ? 1 : 2; } }
        internal static MixFormat Read(IntPtr pointer)
        {
            int tag = (ushort)Marshal.ReadInt16(pointer), channels = (ushort)Marshal.ReadInt16(pointer, 2), bits = (ushort)Marshal.ReadInt16(pointer, 14);
            bool floating = tag == 3;
            if (tag == 0xfffe)
            {
                if ((ushort)Marshal.ReadInt16(pointer, 16) < 22) throw new InvalidOperationException("音频设备返回了不完整的格式。");
                Guid sub = (Guid)Marshal.PtrToStructure(IntPtr.Add(pointer, 24), typeof(Guid));
                if (sub == new Guid("00000003-0000-0010-8000-00AA00389B71")) floating = true;
                else if (sub != new Guid("00000001-0000-0010-8000-00AA00389B71")) throw new InvalidOperationException("当前输出设备使用了暂不支持的音频格式。");
            }
            else if (tag != 1 && tag != 3) throw new InvalidOperationException("当前输出设备使用了暂不支持的音频格式。");
            MixFormat format = new MixFormat { Channels = channels, Bits = bits, Rate = Marshal.ReadInt32(pointer, 4), BlockAlign = (ushort)Marshal.ReadInt16(pointer, 12), Float = floating };
            format.Validate(); return format;
        }
        internal void Validate()
        {
            if (Channels < 1 || Channels > 8 || Rate < 8000 || Rate > 384000 || BlockAlign != Channels * (Bits / 8) ||
                (Float ? Bits != 32 && Bits != 64 : Bits != 8 && Bits != 16 && Bits != 24 && Bits != 32))
                throw new InvalidOperationException("当前输出设备的声道数或采样格式暂不支持。");
        }
        internal byte[] ConvertSamples(byte[] input, int frames, bool silent, out float peak)
        {
            int outputChannels = OutputChannels; byte[] output = new byte[checked(frames * outputChannels * 2)]; peak = 0;
            if (silent) return output;
            if (input == null || input.Length < checked(frames * BlockAlign)) throw new ArgumentException("音频数据不完整");
            int bytes = Bits / 8;
            for (int frame = 0; frame < frames; frame++)
            {
                double left = 0, right = 0, weightLeft = 1, weightRight = 1;
                for (int channel = 0; channel < Channels; channel++)
                {
                    double value = Sample(input, frame * BlockAlign + channel * bytes);
                    if (channel == 0) left = value;
                    else if (channel == 1) right = value;
                    else if (channel == 2 || channel == 3) { double weight = channel == 2 ? 0.707 : 0.25; left += value * weight; right += value * weight; weightLeft += weight; weightRight += weight; }
                    else if (channel % 2 == 0) { left += value * 0.707; weightLeft += 0.707; }
                    else { right += value * 0.707; weightRight += 0.707; }
                }
                if (Channels > 2) { left /= weightLeft; right /= weightRight; }
                WriteSample(output, (frame * outputChannels) * 2, left, ref peak);
                if (outputChannels == 2) WriteSample(output, (frame * outputChannels + 1) * 2, right, ref peak);
            }
            return output;
        }
        private double Sample(byte[] input, int at)
        {
            double value;
            if (Float) value = Bits == 32 ? BitConverter.ToSingle(input, at) : BitConverter.ToDouble(input, at);
            else if (Bits == 8) value = (input[at] - 128) / 128.0;
            else if (Bits == 16) value = BitConverter.ToInt16(input, at) / 32768.0;
            else if (Bits == 24) { int sample = input[at] | input[at + 1] << 8 | input[at + 2] << 16; if ((sample & 0x800000) != 0) sample |= unchecked((int)0xff000000); value = sample / 8388608.0; }
            else value = BitConverter.ToInt32(input, at) / 2147483648.0;
            return Double.IsNaN(value) || Double.IsInfinity(value) ? 0 : Math.Max(-1, Math.Min(1, value));
        }
        private static void WriteSample(byte[] output, int at, double value, ref float peak)
        {
            value = Math.Max(-1, Math.Min(1, value)); peak = Math.Max(peak, (float)Math.Abs(value));
            short sample = (short)Math.Round(value < 0 ? value * 32768 : value * 32767); output[at] = (byte)sample; output[at + 1] = (byte)(sample >> 8);
        }
    }
    internal sealed class WaveWriter : IDisposable
    {
        private FileStream stream;
        private readonly int rate, channels;
        private readonly string temporary;
        internal readonly string Destination;
        internal long Frames { get; private set; }
        internal WaveWriter(string destination, int sampleRate, int channelCount)
        {
            if (sampleRate < 8000 || sampleRate > 384000 || channelCount < 1 || channelCount > 2) throw new ArgumentException("无效 WAV 格式");
            Destination = destination; temporary = destination + ".partial"; rate = sampleRate; channels = channelCount;
            stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
            try { Header(stream, 0, rate, channels); } catch { stream.Dispose(); stream = null; throw; }
        }
        internal void Write(byte[] pcm, int offset, int frames)
        {
            if (frames < 0 || offset < 0 || offset % (channels * 2) != 0 || pcm == null || (long)offset + (long)frames * channels * 2 > pcm.Length) throw new ArgumentException("无效 PCM 数据");
            if ((Frames + frames) * channels * 2 > UInt32.MaxValue - 36) throw new IOException("录音已达到 WAV 文件大小上限。");
            stream.Write(pcm, offset, checked(frames * channels * 2)); Frames += frames;
        }
        internal void PadTo(long frames)
        {
            byte[] silence = new byte[8192 * channels * 2];
            while (Frames < frames) { int count = (int)Math.Min(8192, frames - Frames); Write(silence, 0, count); }
        }
        internal void Checkpoint()
        { long position = stream.Position; Header(stream, checked((uint)(Frames * channels * 2)), rate, channels); stream.Position = position; stream.Flush(); }
        internal string Complete()
        {
            if (stream == null) throw new ObjectDisposedException("WaveWriter");
            Checkpoint(); stream.Flush(true); stream.Dispose(); stream = null;
            File.Move(temporary, Destination); return Destination;
        }
        internal static void Header(Stream stream, uint size, int rate, int channels)
        {
            stream.Position = 0;
            using (BinaryWriter writer = new BinaryWriter(stream, Encoding.ASCII, true))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(size + 36); writer.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
                writer.Write((short)1); writer.Write((short)channels); writer.Write(rate); writer.Write(rate * channels * 2); writer.Write((short)(channels * 2)); writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(size);
            }
        }
        public void Dispose() { if (stream != null) { try { Checkpoint(); stream.Flush(true); } finally { stream.Dispose(); stream = null; } } }
    }
    internal sealed class Clip
    {
        internal string Path, Title;
        internal TimeSpan Duration;
        internal long Bytes;
        internal DateTime Time;
    }
    internal sealed class ClipStore
    {
        internal readonly string Root;
        internal ClipStore(string root) { Root = System.IO.Path.GetFullPath(root); Directory.CreateDirectory(Root); }
        internal string NewPath() { return System.IO.Path.Combine(Root, "audio_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".wav"); }
        private void ValidatePath(string file)
        { if (!String.Equals(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(file)), Root, StringComparison.OrdinalIgnoreCase) || !System.IO.Path.GetFileName(file).StartsWith("audio_", StringComparison.Ordinal) || System.IO.Path.GetExtension(file) != ".wav") throw new ArgumentException("请选择录音列表里的片段。"); }
        internal Clip Read(string file)
        {
            ValidatePath(file); int rate, channels; long length;
            using (FileStream stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { ReadHeader(stream, out rate, out channels); length = stream.Length; }
            string sidecar = file + ".title";
            string title = File.Exists(sidecar) ? File.ReadAllText(sidecar).Trim() : "声音片段";
            if (title.Length > 80) title = title.Substring(0, 80);
            return new Clip { Path = file, Title = title, Time = File.GetCreationTime(file), Bytes = length, Duration = TimeSpan.FromSeconds((length - 44) / (double)(rate * channels * 2)) };
        }
        internal Clip[] List()
        {
            List<Clip> clips = new List<Clip>();
            foreach (string file in Directory.GetFiles(Root, "audio_*.wav"))
                try { clips.Add(Read(file)); } catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { }
            return clips.OrderByDescending(clip => clip.Time).ToArray();
        }
        internal void Rename(string file, string title)
        {
            ValidatePath(file); title = (title ?? "").Trim();
            if (title.Length < 1 || title.Length > 80 || title.Any(Char.IsControl)) throw new ArgumentException("名称需要 1–80 个普通字符。");
            File.WriteAllText(file + ".title", title, Encoding.UTF8);
        }
        internal int Recover()
        {
            int recovered = 0;
            foreach (string file in Directory.GetFiles(Root, "audio_*.wav.partial"))
                try
                {
                    int rate, channels;
                    using (FileStream stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        ReadHeader(stream, out rate, out channels); long size = (stream.Length - 44) / (channels * 2) * (channels * 2);
                        if (size > UInt32.MaxValue - 36) continue;
                        stream.SetLength(44 + size); WaveWriter.Header(stream, (uint)size, rate, channels); stream.Flush(true);
                    }
                    string destination = file.Substring(0, file.Length - ".partial".Length);
                    if (File.Exists(destination)) continue;
                    File.Move(file, destination); recovered++;
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { }
            return recovered;
        }
        private static void ReadHeader(Stream stream, out int rate, out int channels)
        {
            if (stream.Length < 44) throw new IOException("录音文件不完整");
            using (BinaryReader reader = new BinaryReader(stream, Encoding.ASCII, true))
            {
                if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "RIFF") throw new IOException("不是录音文件"); reader.ReadUInt32();
                if (Encoding.ASCII.GetString(reader.ReadBytes(8)) != "WAVEfmt " || reader.ReadInt32() != 16 || reader.ReadInt16() != 1) throw new IOException("格式不匹配");
                channels = reader.ReadInt16(); rate = reader.ReadInt32(); reader.ReadInt32(); int alignment = reader.ReadInt16(), bits = reader.ReadInt16();
                if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "data" || channels < 1 || channels > 2 || rate < 8000 || rate > 384000 || bits != 16 || alignment != channels * 2) throw new IOException("录音格式无效");
            }
        }
    }
}
