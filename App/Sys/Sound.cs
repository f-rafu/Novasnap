using System;
using System.IO;
using System.Media;
using System.Threading.Tasks;
using System.Windows.Media;
using Novasnap.Model;

namespace Novasnap.Sys
{
    /// <summary>
    /// 撮影の効果音。内蔵の音はその場で波形を作る（音声ファイルは持たない）。
    /// 撮影を止めないように、鳴り終わりを待たない。失敗は記録するだけ
    /// </summary>
    public static class Sound
    {
        private const int Rate = 44100;

        private static readonly object Gate = new();
        /// <summary>鳴り終わる前に回収されないように持つ</summary>
        private static SoundPlayer? _player;
        /// <summary>自分の音声ファイル用。画面のスレッドで使う</summary>
        private static MediaPlayer? _media;
        private static int _mediaVolume;

        /// <summary>設定どおりに鳴らす</summary>
        public static void Play(AppSettings s) => Play(s.CaptureSound, s.CaptureSoundFile, s.CaptureSoundVolume);

        private static void Play(string id, string file, int volume)
        {
            if (App.SnapshotMode || id == Sounds.None || volume <= 0) return;
            try
            {
                if (id == Sounds.Custom)
                {
                    if (File.Exists(file))
                    {
                        PlayFile(file, volume);
                        return;
                    }
                    id = Sounds.Shutter;
                }
                PlayBuiltIn(id, volume);
            }
            catch (Exception e) { App.Log(e); }
        }

        private static void PlayFile(string file, int volume)
        {
            if (_media == null)
            {
                _media = new MediaPlayer();
                // 開けないファイルは、ここに来る
                _media.MediaFailed += (_, e) =>
                {
                    App.Log(e.ErrorException);
                    PlayBuiltIn(Sounds.Shutter, _mediaVolume);
                };
            }
            _mediaVolume = volume;
            _media.Close();
            _media.Open(new Uri(Path.GetFullPath(file)));
            _media.Volume = volume / 100.0;
            _media.Play();
        }

        private static void PlayBuiltIn(string id, int volume) => Task.Run(() =>
        {
            try
            {
                var player = new SoundPlayer(new MemoryStream(Wave(id, volume)));
                lock (Gate)
                {
                    _player = player;
                    player.Play();
                }
            }
            catch (Exception e) { App.Log(e); }
        });

        // =====================================================================
        // 内蔵の音（16bit PCM / モノラルの WAV）
        // =====================================================================

        internal static byte[] Wave(string id, int volume)
        {
            var samples = id switch
            {
                Sounds.Click => Click(),
                Sounds.Pop => Pop(),
                Sounds.Beep => Beep(),
                Sounds.Chime => Chime(),
                _ => Shutter(),
            };
            double gain = Math.Clamp(volume, 0, 100) / 100.0;
            var stream = new MemoryStream(44 + samples.Length * 2);
            using (var w = new BinaryWriter(stream))
            {
                int size = samples.Length * 2;
                w.Write("RIFF"u8);
                w.Write(36 + size);
                w.Write("WAVE"u8);
                w.Write("fmt "u8);
                w.Write(16);
                w.Write((short)1);      // PCM
                w.Write((short)1);      // モノラル
                w.Write(Rate);
                w.Write(Rate * 2);      // 1 秒のバイト数
                w.Write((short)2);      // 1 標本のバイト数
                w.Write((short)16);
                w.Write("data"u8);
                w.Write(size);
                foreach (var v in samples) w.Write((short)Math.Round(Math.Clamp(v * gain, -1, 1) * short.MaxValue));
            }
            return stream.ToArray();
        }

        private static double[] Silence(double seconds) => new double[(int)(seconds * Rate)];

        /// <summary>start 秒の所から length 秒ぶん、wave(経過秒) を足す。頭と尻はなめらかにする（プツッと鳴らないように）</summary>
        private static void Add(double[] to, double start, double length, Func<double, double> wave)
        {
            int from = (int)(start * Rate), count = (int)(length * Rate);
            for (int i = 0; i < count && from + i < to.Length; i++)
            {
                double t = (double)i / Rate;
                double edge = Math.Min(1, Math.Min(t / 0.001, (length - t) / 0.004));
                to[from + i] += wave(t) * Math.Max(0, edge);
            }
        }

        /// <summary>カメラのシャッター: 短いノイズ 2 発（開く・閉じる）</summary>
        private static double[] Shutter()
        {
            var s = Silence(0.15);
            var random = new Random(1);
            void Burst(double start, double length, double level, double decay)
            {
                double low = 0;
                Add(s, start, length, t =>
                {
                    double noise = random.NextDouble() * 2 - 1;
                    low += (noise - low) * 0.45;   // 高すぎる成分を少し丸める
                    return low * level * Math.Exp(-t / decay);
                });
            }
            Burst(0, 0.045, 0.95, 0.010);
            Burst(0.075, 0.065, 0.75, 0.016);
            return s;
        }

        private static double[] Click()
        {
            var s = Silence(0.04);
            var random = new Random(2);
            Add(s, 0, 0.035, t => (Math.Sin(2 * Math.PI * 2100 * t) * 0.6 + (random.NextDouble() * 2 - 1) * 0.25) * Math.Exp(-t / 0.005));
            return s;
        }

        /// <summary>音程が下がる短い音</summary>
        private static double[] Pop()
        {
            const double length = 0.1;
            var s = Silence(length);
            // 900Hz から 250Hz へ。位相は周波数を積み上げる
            double phase = 0;
            Add(s, 0, length, t =>
            {
                phase += 2 * Math.PI * (900 - 650 * t / length) / Rate;
                return Math.Sin(phase) * 0.8 * Math.Exp(-t / 0.04);
            });
            return s;
        }

        private static double[] Beep()
        {
            var s = Silence(0.2);
            Add(s, 0, 0.07, t => Math.Sin(2 * Math.PI * 880 * t) * 0.45);
            Add(s, 0.1, 0.09, t => Math.Sin(2 * Math.PI * 1175 * t) * 0.45);
            return s;
        }

        /// <summary>やわらかい鈴: 倍音を重ねてゆっくり消える</summary>
        private static double[] Chime()
        {
            const double length = 0.7;
            var s = Silence(length);
            foreach (var (frequency, level, decay) in new[] { (1046.5, 0.45, 0.22), (2093.0, 0.18, 0.14), (2889.0, 0.10, 0.08) })
                Add(s, 0, length, t => Math.Sin(2 * Math.PI * frequency * t) * level * Math.Min(1, t / 0.006) * Math.Exp(-t / decay));
            return s;
        }
    }
}
