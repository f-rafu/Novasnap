using System;
using System.Buffers.Binary;
using System.IO;

namespace Novasnap
{
    /// <summary>通知の音にする 16bit PCM の WAV を整える（先頭の無音を切る・長さを抑える・音量を掛ける）</summary>
    public static class Wav
    {
        /// <summary>Samples はチャンネルを交互に並べたもの</summary>
        public sealed record Pcm(int Rate, int Channels, short[] Samples);

        /// <summary>16bit PCM でなければ <see cref="InvalidDataException"/></summary>
        public static Pcm Read(byte[] wav)
        {
            if (wav.Length < 12 || !Tag(wav, 0, "RIFF"u8) || !Tag(wav, 8, "WAVE"u8)) throw new InvalidDataException("not a WAV file");
            int channels = 0, rate = 0;
            for (int at = 12; at + 8 <= wav.Length;)
            {
                int body = at + 8;
                int size = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(at + 4));
                int length = size < 0 || size > wav.Length - body ? wav.Length - body : size;
                if (Tag(wav, at, "fmt "u8) && length >= 16)
                {
                    var f = wav.AsSpan(body);
                    int format = BinaryPrimitives.ReadUInt16LittleEndian(f), bits = BinaryPrimitives.ReadUInt16LittleEndian(f[14..]);
                    if (format is not (1 or 0xFFFE) || bits != 16) throw new InvalidDataException("not 16-bit PCM");
                    channels = BinaryPrimitives.ReadUInt16LittleEndian(f[2..]);
                    rate = BinaryPrimitives.ReadInt32LittleEndian(f[4..]);
                }
                else if (Tag(wav, at, "data"u8))
                {
                    if (channels < 1 || rate < 1) break;
                    var samples = new short[length / 2 / channels * channels];
                    Buffer.BlockCopy(wav, body, samples, 0, samples.Length * 2);
                    return new Pcm(rate, channels, samples);
                }
                at = body + length + (length & 1);
            }
            throw new InvalidDataException("no audio data");
        }

        /// <summary>先頭の無音を切り（鳴り始めが遅れないように）、maxSeconds で打ち切る</summary>
        public static Pcm Trim(Pcm p, int maxSeconds)
        {
            int peak = 0;
            foreach (var v in p.Samples) peak = Math.Max(peak, Math.Abs((int)v));
            int floor = Math.Min(160, peak / 20);
            int first = Math.Max(0, Array.FindIndex(p.Samples, v => Math.Abs((int)v) > floor));
            // 立ち上がりを欠かさないように 2ms 手前から
            int from = Math.Max(0, first / p.Channels - p.Rate / 500) * p.Channels;
            int count = (int)Math.Min(p.Samples.Length - from, (long)p.Rate * maxSeconds * p.Channels);
            var samples = p.Samples.AsSpan(from, count).ToArray();
            if (from + count < p.Samples.Length)
            {
                // 途中で打ち切る時は、プツッと鳴らないように下げる
                int fade = Math.Min(samples.Length / p.Channels, p.Rate / 50);
                for (int i = 0; i < fade * p.Channels; i++)
                    samples[^(i + 1)] = (short)(samples[^(i + 1)] * (i / p.Channels) / fade);
            }
            return p with { Samples = samples };
        }

        /// <summary>音量（0〜100%）を掛けて WAV にする</summary>
        public static byte[] Write(Pcm p, int volume)
        {
            double gain = Math.Clamp(volume, 0, 100) / 100.0;
            int size = p.Samples.Length * 2;
            var stream = new MemoryStream(44 + size);
            using (var w = new BinaryWriter(stream))
            {
                w.Write("RIFF"u8);
                w.Write(36 + size);
                w.Write("WAVE"u8);
                w.Write("fmt "u8);
                w.Write(16);
                w.Write((short)1);      // PCM
                w.Write((short)p.Channels);
                w.Write(p.Rate);
                w.Write(p.Rate * p.Channels * 2);      // 1 秒のバイト数
                w.Write((short)(p.Channels * 2));      // 1 標本のバイト数
                w.Write((short)16);
                w.Write("data"u8);
                w.Write(size);
                foreach (var v in p.Samples) w.Write((short)Math.Round(v * gain));
            }
            return stream.ToArray();
        }

        private static bool Tag(byte[] wav, int at, ReadOnlySpan<byte> tag) => wav.AsSpan(at, 4).SequenceEqual(tag);
    }
}
