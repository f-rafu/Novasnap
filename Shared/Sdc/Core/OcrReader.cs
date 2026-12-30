using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace ScreenDataCalc.Core
{
    /// <summary>文字の読み取り方</summary>
    /// <param name="Lang">"auto" / "ja" / "en"</param>
    /// <param name="Filter">"auto"（何通りか試す） / "bw"（白黒くっきり） / "color"（文字の色を指定） / "none"（そのまま）</param>
    /// <param name="Digits">数字だけを読む</param>
    public sealed record OcrOptions(string Lang = "auto", string Filter = "auto", Color TextColor = default, int Tolerance = 60, bool Digits = false);

    /// <summary>1通りの読み方で試した結果（読み取りテストの表示用）</summary>
    public sealed record OcrAttempt(string Name, string Text, byte[]? Png);

    /// <summary>画面の文字の読み取り（登録した文字の形と、Windows の OCR）</summary>
    public static class OcrReader
    {
        private static readonly Dictionary<string, OcrEngine?> _engines = new();

        public static IReadOnlyList<string> Languages() =>
            OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToList();

        /// <summary>指定した言語の文字認識が Windows に入っているか（"auto" は常に true）</summary>
        public static bool HasLanguage(string lang)
        {
            if (string.IsNullOrWhiteSpace(lang) || lang == "auto") return true;
            try { return OcrEngine.IsLanguageSupported(new Language(lang)); }
            catch { return false; }
        }

        public static string MissingLanguageNote(string lang)
        {
            var name = lang switch { "en" => "英語", "ja" => "日本語", _ => lang };
            return $"{name}の文字認識が Windows に入っていないため、別の言語（{string.Join(", ", Languages())}）で読んでいます";
        }

        private static OcrEngine? GetEngine(string lang)
        {
            lock (_engines)
            {
                if (_engines.TryGetValue(lang, out var e)) return e;
                OcrEngine? eng = null;
                try
                {
                    if (string.IsNullOrWhiteSpace(lang) || lang == "auto")
                        eng = OcrEngine.TryCreateFromUserProfileLanguages();
                    else
                    {
                        var l = new Language(lang);
                        if (OcrEngine.IsLanguageSupported(l)) eng = OcrEngine.TryCreateFromLanguage(l);
                        eng ??= OcrEngine.TryCreateFromUserProfileLanguages();
                    }
                }
                catch { eng = null; }
                _engines[lang] = eng;
                return eng;
            }
        }

        // ---------- 呼び出し口 ----------

        /// <summary>範囲の文字を読み取る。読めない場合は空文字。timeoutMs を過ぎたらエラー（マクロが固まらないように）。</summary>
        public static string Read(Rectangle region, OcrOptions options, CancellationToken token, int timeoutMs = 5000)
        {
            using var src = ScreenReader.Capture(region);
            return Wait(ReadAsync(src, options), token, timeoutMs);
        }

        /// <summary>範囲に文字 want があるか。どれか1通りの読み方で見つかれば true。</summary>
        public static bool Contains(Rectangle region, OcrOptions options, string want, CancellationToken token, int timeoutMs = 5000)
        {
            using var src = ScreenReader.Capture(region);
            return Wait(ContainsAsync(src, options, want), token, timeoutMs);
        }

        private static T Wait<T>(Task<T> task, CancellationToken token, int timeoutMs)
        {
            bool done = false;
            try
            {
                done = task.Wait(timeoutMs, token);
                if (!done) throw new TimeoutException("文字の読み取りが時間内に終わりませんでした（範囲を小さくしてください）");
                return task.Result;
            }
            catch (AggregateException ae) when (ae.InnerException != null)
            {
                throw ae.InnerException;
            }
            finally
            {
                // 途中でやめたときの例外は捨てる（画像は破棄されるので失敗することがある）
                if (!done) task.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            }
        }

        public static async Task<string> ReadAsync(Bitmap source, OcrOptions options)
        {
            using var src = (Bitmap)source.Clone();
            var engine = Engine(options);
            var results = new List<string>();
            foreach (var v in Variants(options))
            {
                var text = Clean(await RecognizeAsync(engine, src, options, v).ConfigureAwait(false), options.Digits);
                results.Add(text);
                // 3通りの読み方が一致すれば、それで決まり
                if (text.Length > 0 && results.Count(r => Key(r) == Key(text)) >= 3) return text;
            }
            return Choose(results, options.Digits);
        }

        public static async Task<bool> ContainsAsync(Bitmap source, OcrOptions options, string want)
        {
            using var src = (Bitmap)source.Clone();
            var key = Key(Clean(want, options.Digits));
            if (key.Length == 0) key = Key(want);
            var engine = Engine(options);
            foreach (var v in Variants(options))
            {
                var text = Clean(await RecognizeAsync(engine, src, options, v).ConfigureAwait(false), options.Digits);
                if (Key(text).Contains(key, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>読み方ごとの結果と、実際に使った画像を返す（読み取りテスト用）</summary>
        public static async Task<List<OcrAttempt>> DiagnoseAsync(Bitmap source, OcrOptions options)
        {
            using var src = (Bitmap)source.Clone();
            var list = new List<OcrAttempt>();
            var engine = Engine(options);
            foreach (var v in Variants(options))
            {
                byte[]? png = null;
                var text = Clean(await RecognizeAsync(engine, src, options, v, p => png = p).ConfigureAwait(false), options.Digits);
                list.Add(new OcrAttempt(VariantName(v), text, png));
            }
            return list;
        }

        private static OcrEngine Engine(OcrOptions o) =>
            GetEngine(o.Lang) ?? throw new InvalidOperationException("OCRが使えません（Windowsの言語パックを確認）");

        // ---------- 読み方 ----------

        private enum Mode { Gray, Binary, Color, Plain }

        /// <param name="Height">小さい範囲をこの高さ (px) まで拡大する</param>
        /// <param name="Pad">周りに足す余白 (px)</param>
        private readonly record struct Variant(Mode Mode, int Height, int Pad);

        // 文字認識は大きさや濃さで結果が大きく変わるので、効きの違う組み合わせを順に試す
        private static readonly Variant[] AutoVariants =
        {
            new(Mode.Gray, 60, 8), new(Mode.Binary, 170, 8), new(Mode.Gray, 170, 8), new(Mode.Binary, 100, 40),
            new(Mode.Gray, 220, 8), new(Mode.Gray, 100, 40), new(Mode.Plain, 60, 0),
        };

        private static Variant[] Variants(OcrOptions o) => o.Filter switch
        {
            "none" => new Variant[] { new(Mode.Plain, 60, 0) },
            "bw" => new Variant[] { new(Mode.Binary, 100, 40), new(Mode.Binary, 170, 8), new(Mode.Binary, 60, 8) },
            "color" => new Variant[] { new(Mode.Color, 100, 8), new(Mode.Color, 60, 8), new(Mode.Color, 170, 8) },
            _ => AutoVariants,
        };

        private static string VariantName(Variant v) => v.Mode switch
        {
            Mode.Binary => $"白黒くっきり（{v.Height}）",
            Mode.Gray => $"濃淡を強調（{v.Height}）",
            Mode.Color => $"文字の色だけ（{v.Height}）",
            _ => "そのまま",
        };

        private static Bitmap Prepare(Bitmap src, OcrOptions o, Variant v, int maxDim)
        {
            double fit = Math.Min((double)maxDim / src.Width, (double)maxDim / src.Height);
            if (v.Mode == Mode.Plain)
            {
                // 小さい文字は拡大すると読みやすい
                double s = 1;
                if (src.Height < v.Height) s = Math.Min(4, (double)v.Height / src.Height);
                s = Math.Min(s, fit);
                return s > 1.01 || s < 0.99 ? ImageFilters.Resize(src, s) : (Bitmap)src.Clone();
            }

            // 何行もある大きな範囲は、80px の範囲と同じ倍率にとどめる
            double scale = Math.Max(1, (double)v.Height / Math.Min(src.Height, 80));
            scale = Math.Min(scale, 8);
            // 大きすぎる画像は時間がかかるので面積を抑え、余白の分を残して上限に収める
            scale = Math.Min(scale, Math.Max(1, Math.Sqrt(6_000_000.0 / ((double)src.Width * src.Height))));
            scale = Math.Min(scale, (maxDim - v.Pad * 2.0) / Math.Max(src.Width, src.Height));

            using var big = ImageFilters.Resize(src, scale);
            using var filtered = v.Mode switch
            {
                Mode.Color => ImageFilters.ExtractColor(big, o.TextColor, o.Tolerance),
                Mode.Binary => ImageFilters.ToDarkOnLight(big, true),
                _ => ImageFilters.ToDarkOnLight(big, false),
            };
            return ImageFilters.Pad(filtered, v.Pad);
        }

        private static async Task<string> RecognizeAsync(OcrEngine engine, Bitmap src, OcrOptions o, Variant v, Action<byte[]>? image = null)
        {
            using var img = Prepare(src, o, v, (int)OcrEngine.MaxImageDimension);

            byte[] png;
            using (var ms = new MemoryStream())
            {
                img.Save(ms, ImageFormat.Png);
                png = ms.ToArray();
            }
            image?.Invoke(png);

            using var ras = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(ras.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(png);
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }
            ras.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(ras);
            using var soft = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            var result = await engine.RecognizeAsync(soft);

            var lines = result.Lines.Select(l =>
            {
                // 日本語は文字間にスペースが入るので詰める
                bool cjk = l.Text.Any(ch => ch > 0x2E80);
                return cjk ? string.Concat(l.Words.Select(w => w.Text)) : l.Text;
            });
            return string.Join("\n", lines).Trim();
        }

        // ---------- 結果の整え方 ----------

        /// <summary>比べるための形（空白をなくし、全角英数字は半角に）</summary>
        private static string Key(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (var ch in s)
                if (!char.IsWhiteSpace(ch)) sb.Append(char.ToUpperInvariant(Half(ch)));
            return sb.ToString();
        }

        private static char Half(char c) =>
            c >= '！' && c <= '～' ? (char)(c - 0xFEE0) : c == '　' ? ' ' : c;

        /// <summary>全角の英数字・記号を半角にする。数字だけの場合は、似た形の文字を数字に直して他を捨てる。</summary>
        public static string Clean(string text, bool digits)
        {
            var half = new string(text.Select(Half).ToArray());
            if (!digits) return half;
            var lines = half.Split('\n').Select(line => string.Concat(line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Number)));
            var res = string.Join("\n", lines).Trim();
            // 記号だけなら読めていないとみなす
            return res.Any(char.IsAsciiDigit) ? res : "";
        }

        /// <summary>
        /// 1語を数字にする。語の全体が数字に見えるときだけ、形の似た文字（O→0 など）を直す。
        /// 「HP」のような見出しが混じっても、数字に化けないように。
        /// </summary>
        private static string Number(string word)
        {
            static bool Keep(char c) => char.IsAsciiDigit(c) || c is '.' or ',' or '-' or '+' or ':' or '/' or '%';
            var fixedWord = new string(word.Select(Similar).ToArray());
            return fixedWord.All(Keep) ? fixedWord : new string(word.Where(Keep).ToArray());
        }

        private static char Similar(char c) => c switch
        {
            'O' or 'o' or '〇' or '○' or 'ロ' or '口' or '□' => '0',
            'I' or 'l' or 'i' or '|' or '丨' => '1',
            'Z' or 'z' => '2',
            'S' or 's' => '5',
            'B' => '8',
            'g' or 'q' => '9',
            '一' or 'ー' or '−' or '―' or '‐' or '–' or '—' => '-',
            '、' => ',',
            '。' or '・' => '.',
            _ => c,
        };

        /// <summary>多く一致した結果を選ぶ。同数なら先に試した読み方（数字は桁が多いほう）</summary>
        private static string Choose(List<string> results, bool digits)
        {
            var found = results.Where(r => r.Length > 0).ToList();
            if (found.Count == 0) return "";
            return found
                .Select((text, index) => (text, index, votes: found.Count(r => Key(r) == Key(text)), n: digits ? text.Count(char.IsAsciiDigit) : 0))
                .OrderByDescending(x => x.votes).ThenByDescending(x => x.n).ThenBy(x => x.index)
                .First().text;
        }
    }
}
