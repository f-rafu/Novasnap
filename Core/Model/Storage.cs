using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Novasnap.Model
{
    /// <summary>設定の読み書き（%AppData%\Novasnap\settings.json）。テスト・スナップショットは NOVASNAP_ROOT で場所を変える</summary>
    public static class Storage
    {
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

        public static string Root =>
            Environment.GetEnvironmentVariable("NOVASNAP_ROOT") is { Length: > 0 } r
                ? r : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Novasnap");

        public static string SettingsPath => Path.Combine(Root, "settings.json");
        /// <summary>自分で足す・直す言語ファイルの場所</summary>
        public static string LangDir => Path.Combine(Root, "lang");

        public static AppSettings Load(string? path = null)
        {
            path ??= SettingsPath;
            try
            {
                if (File.Exists(path))
                    return (JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) ?? new()).Normalize();
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
            {
                // 壊れていたら退けて作り直す
                try { File.Copy(path, path + ".bak", true); } catch { }
            }
            return new AppSettings().Normalize();
        }

        /// <summary>
        /// 読み直した設定にエディタの値だけを反映して書く。
        /// 今の設定が読めない時は例外にして何も書かない（既定の値で上書きしないように）
        /// </summary>
        public static void SaveEditor(AppSettings from, string? path = null)
        {
            path ??= SettingsPath;
            var s = File.Exists(path) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) ?? new() : new();
            s.CopyEditorFrom(from);
            Save(s.Normalize(), path);
        }

        /// <summary>書いている途中で切れても前の内容が残るように、別の名前で書いてから置き換える</summary>
        public static void Save(AppSettings s, string? path = null)
        {
            path ??= SettingsPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(s, Options), Encoding.UTF8);
            File.Move(tmp, path, true);
        }
    }
}
