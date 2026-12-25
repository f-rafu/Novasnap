using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Novasnap
{
    /// <summary>コマンドに渡す値</summary>
    public sealed record CommandValues(string File, string Folder, string Name, string App, int Width, int Height);

    /// <summary>自分のコマンドの引数を組み立てる。値はアプリの名前などを含むので、引数の区切りや命令にならない形で渡す</summary>
    public static class CommandLine
    {
        /// <summary>引数の欄を空白で区切る。" で囲んだ中の空白では区切らない（\ はそのまま）</summary>
        public static List<string> Split(string? line)
        {
            var list = new List<string>();
            var sb = new StringBuilder();
            bool quoted = false, any = false;
            foreach (var c in line ?? "")
            {
                if (c == '"') { quoted = !quoted; any = true; }
                else if (!quoted && char.IsWhiteSpace(c))
                {
                    if (any) list.Add(sb.ToString());
                    sb.Clear();
                    any = false;
                }
                else { sb.Append(c); any = true; }
            }
            if (any) list.Add(sb.ToString());
            return list;
        }

        /// <summary>{file} {folder} {name} {app} {ext} {width} {height} を置き換える（置き換えた中身はもう一度見ない）</summary>
        public static string Fill(string token, CommandValues v, Func<string, string>? clean = null) =>
            Regex.Replace(token, @"\{(file|folder|name|app|ext|width|height)\}", m =>
            {
                var value = m.Groups[1].Value switch
                {
                    "file" => v.File,
                    "folder" => v.Folder,
                    "name" => v.Name,
                    "app" => v.App,
                    "ext" => Path.GetExtension(v.File).TrimStart('.'),
                    "width" => v.Width.ToString(),
                    _ => v.Height.ToString(),
                };
                return clean == null ? value : clean(value);
            });

        /// <summary>1 つずつ渡す引数の一覧</summary>
        public static List<string> Arguments(string? template, CommandValues v) => Split(template).Select(t => Fill(t, v)).ToList();

        public static bool IsBatch(string program) =>
            program.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) || program.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// バッチファイルは cmd が引数を読み直すので、cmd.exe /c に渡す形で組む。
        /// 1 つずつ " で囲み、値の中の " と %（変数の展開）と制御文字は落とす
        /// </summary>
        public static string BatchCommand(string program, string? template, CommandValues v)
        {
            static string Clean(string s) => new(s.Where(c => c != '"' && c != '%' && !char.IsControl(c)).ToArray());
            var args = Split(template).Select(t => "\"" + Fill(t, v, Clean) + "\"");
            return "/d /s /c \"" + string.Join(" ", args.Prepend("\"" + program + "\"")) + "\"";
        }

        /// <summary>出力した文字を読む。UTF-8 でなければ、コンソールの文字コード（日本語の Windows なら 932）で読む</summary>
        public static string Decode(byte[] bytes, int oemCodePage)
        {
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF').Trim();
            }
            catch (DecoderFallbackException)
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                try { return Encoding.GetEncoding(oemCodePage).GetString(bytes).Trim(); }
                catch (Exception e) when (e is ArgumentException or NotSupportedException) { return Encoding.UTF8.GetString(bytes).Trim(); }
            }
        }
    }
}
