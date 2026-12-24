using System;
using System.IO;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Novasnap.Model;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage.Streams;

namespace Novasnap.Sys
{
    /// <summary>
    /// 通知の音。選んだ音は起動時と設定を変えた時に裏で 1 回だけ読んで持っておき、鳴らす時は Play するだけ（遅れないように）。
    /// 失敗は記録するだけ。画面のスレッドから使う
    /// </summary>
    public static class Sound
    {
        private const int MaxSeconds = 10;

        /// <summary>読めなかった理由。Missing はファイルが無い時（Detail は名前）。無くもないのに Detail が null なら、壊れているか対応していない形式</summary>
        public sealed record Failure(bool Missing, string? Detail);

        private static (string Id, string File) _source;
        private static int _volume;
        private static Task<(Wav.Pcm? Pcm, Failure? Failure)>? _decoded;
        private static Task<SoundPlayer?> _player = Task.FromResult<SoundPlayer?>(null);
        /// <summary>鳴り終わる前に回収されないように持つ</summary>
        private static SoundPlayer? _playing;

        /// <summary>今の設定の音が読めなかった理由（読めていれば null）。読めない時は Windows の通知音を鳴らす</summary>
        public static Failure? Error { get; private set; }

        /// <summary>読み終わった（画面のスレッドで呼ぶ）</summary>
        public static event Action? Loaded;

        /// <summary>%WINDIR%\Media の音の場所</summary>
        public static string MediaPath(string name) =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", name);

        /// <summary>設定の音を読んでおく。同じなら何もしない。reload はファイルを選び直した時</summary>
        public static Task<SoundPlayer?> Prepare(AppSettings s, bool reload = false)
        {
            var source = (s.NotifySound, s.NotifySound == Sounds.Custom ? s.NotifySoundFile : "");
            bool decode = reload || _decoded == null || source != _source;
            if (!decode && s.NotifySoundVolume == _volume) return _player;
            if (decode)
            {
                _source = source;
                Error = null;
                var (id, file) = source;
                _decoded = Task.Run(() => LoadAsync(id, file));
            }
            _volume = s.NotifySoundVolume;
            return _player = MakeAsync(_decoded!, _volume);
        }

        /// <summary>設定どおりに鳴らす（鳴り終わりは待たない）</summary>
        public static void Play()
        {
            var s = App.Settings;
            if (App.SnapshotMode || s.NotifySound == Sounds.None || s.NotifySoundVolume <= 0) return;
            // 読み終わっていればその場で鳴る。まだなら読み終わってから
            Prepare(s).ContinueWith(t =>
            {
                try
                {
                    if (t.Result is not { } player) return;
                    _playing = player;
                    player.Play();
                }
                catch (Exception e) { App.Log(e); }
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        /// <summary>音量を掛けて、鳴らすだけの状態にする</summary>
        private static async Task<SoundPlayer?> MakeAsync(Task<(Wav.Pcm? Pcm, Failure? Failure)> decoded, int volume)
        {
            try
            {
                var (pcm, failure) = await decoded.ConfigureAwait(false);
                SoundPlayer? player = null;
                if (pcm != null)
                {
                    player = new SoundPlayer(new MemoryStream(Wav.Write(pcm, volume)));
                    player.Load();
                }
                _ = System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    if (decoded != _decoded) return;
                    Error = failure;
                    Loaded?.Invoke();
                });
                return player;
            }
            catch (Exception e)
            {
                App.Log(e);
                return null;
            }
        }

        private static async Task<(Wav.Pcm?, Failure?)> LoadAsync(string id, string file)
        {
            if (id == Sounds.None) return (null, null);
            Failure? failure = null;
            // 自分のファイルを選んでいない時は、黙って Windows の通知音
            if (id != Sounds.Default && !(id == Sounds.Custom && file.Length == 0))
            {
                var path = id == Sounds.Custom ? file : MediaPath(id);
                if (!File.Exists(path)) failure = new Failure(true, Path.GetFileName(path));
                else
                {
                    try { return (await DecodeAsync(path).ConfigureAwait(false), null); }
                    catch (Exception e)
                    {
                        App.Log(e);
                        failure = new Failure(false, e is InvalidDataException ? null : e.Message);
                    }
                }
            }
            try { return (await DecodeAsync(WindowsSound()).ConfigureAwait(false), failure); }
            catch (Exception e)
            {
                App.Log(e);
                return (null, failure ?? new Failure(false, e.Message));
            }
        }

        /// <summary>Windows の「通知」に割り当てられている音</summary>
        private static string WindowsSound()
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"AppEvents\Schemes\Apps\.Default\Notification.Default\.Current");
            return key?.GetValue("") is string path && File.Exists(path) ? path : MediaPath(Sounds.Media[0]);
        }

        /// <summary>wav・mp3・m4a・wma を 16bit PCM にする</summary>
        private static async Task<Wav.Pcm> DecodeAsync(string path)
        {
            using var input = File.OpenRead(path);
            using var output = new InMemoryRandomAccessStream();
            var profile = MediaEncodingProfile.CreateWav(AudioEncodingQuality.High);
            profile.Audio = AudioEncodingProperties.CreatePcm(44100, 2, 16);
            // 長い曲を選んでも読み過ぎない（先頭の無音を切る分の余裕を持つ）
            var transcoder = new MediaTranscoder { TrimStopTime = TimeSpan.FromSeconds(MaxSeconds * 3) };
            var job = await transcoder.PrepareStreamTranscodeAsync(input.AsRandomAccessStream(), output, profile);
            if (!job.CanTranscode) throw new InvalidDataException(job.FailureReason.ToString());
            await job.TranscodeAsync();

            var wav = new byte[output.Size];
            output.Seek(0);
            await output.AsStreamForRead().ReadExactlyAsync(wav).ConfigureAwait(false);
            var pcm = Wav.Trim(Wav.Read(wav), MaxSeconds);
            return pcm.Samples.Length > 0 ? pcm : throw new InvalidDataException("no audio data");
        }
    }
}
