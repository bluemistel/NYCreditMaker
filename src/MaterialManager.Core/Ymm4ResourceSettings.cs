using System.Text.Json;

namespace MaterialManager.Core;

public sealed record Ymm4ResourceEntry(string Key, string? Name, string? Author, string? ContentId, string? Note);

/// <summary>
/// YMM4 の「使用素材一覧」で手入力した制作者・ID（TimelineResourceSettings.json）を読む（読み取り専用）。
/// キーは file:/// URI（ファイルまたはフォルダ）、ve://型名、plugin://型名 など。
/// </summary>
public sealed class Ymm4ResourceSettings
{
    readonly Dictionary<string, Ymm4ResourceEntry> byPath = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Ymm4ResourceEntry> byKey = new(StringComparer.Ordinal);

    public string? SourceFile { get; private init; }

    /// <summary>すべての登録（app:// の編集ソフトなどを探すため）</summary>
    public IEnumerable<Ymm4ResourceEntry> Entries => byKey.Values;

    /// <param name="ymm4Directory">null（YMM4 が見つからない）なら空の設定</param>
    public static Ymm4ResourceSettings Load(string? ymm4Directory)
    {
        var file = ymm4Directory is null ? null : FindLatest(ymm4Directory);
        var s = new Ymm4ResourceSettings { SourceFile = file };
        if (file is null) return s;

        using var fs = File.OpenRead(file);
        using var doc = JsonDocument.Parse(fs);
        if (!doc.RootElement.TryGetProperty("Items", out var items)) return s;

        foreach (var item in items.EnumerateArray())
        {
            if (!item.TryGetProperty("Default", out var def)) continue;
            var key = def.GetProperty("Key").GetString();
            if (key is null) continue;
            // ユーザーが入力していない項目は、YMM4 の既定値（Default）で補う
            var entry = new Ymm4ResourceEntry(
                key,
                Str(item, "Name") ?? Str(def, "Name"),
                Str(item, "Author") ?? Str(def, "Author"),
                ContentIdOf(item) ?? ContentIdOf(def),
                Str(item, "Note") ?? Str(def, "Remark"));
            s.byKey[key] = entry;
            if (key.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(key, UriKind.Absolute, out var uri))
                s.byPath[Normalize(uri.LocalPath)] = entry;
        }
        return s;
    }

    /// <summary>設定はバージョンごとのフォルダにあるので、最も新しいものを使う</summary>
    static string? FindLatest(string ymm4Directory)
    {
        var settingDir = Path.Combine(ymm4Directory, "user", "setting");
        if (!Directory.Exists(settingDir)) return null;
        return Directory.EnumerateDirectories(settingDir)
            .Select(d => (Dir: d, Ok: Version.TryParse(Path.GetFileName(d), out var v), Ver: v))
            .Where(x => x.Ok)
            .OrderByDescending(x => x.Ver)
            .Select(x => Path.Combine(x.Dir, "YukkuriMovieMaker.Settings.TimelineResourceSettings.json"))
            .FirstOrDefault(File.Exists);
    }

    public Ymm4ResourceEntry? FindByKey(string key) => byKey.GetValueOrDefault(key);

    /// <summary>パス完全一致、なければ祖先フォルダの登録を探す（立ち絵はフォルダ単位で登録されている）</summary>
    public Ymm4ResourceEntry? FindForPath(string path)
    {
        var p = Normalize(path);
        while (!string.IsNullOrEmpty(p))
        {
            if (byPath.TryGetValue(p, out var e)) return e;
            p = Path.GetDirectoryName(p);
        }
        return null;
    }

    /// <summary>フォルダ配下に登録されたもの（立ち絵フォルダの奥に登録がある場合）</summary>
    public IEnumerable<Ymm4ResourceEntry> FindUnder(string directory)
    {
        var d = Normalize(directory) + Path.DirectorySeparatorChar;
        return byPath.Where(kv => kv.Key.StartsWith(d, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Value);
    }

    static string? ContentIdOf(JsonElement e) =>
        e.TryGetProperty("ContentId", out var cid) && cid.ValueKind == JsonValueKind.Object ? Str(cid, "Id") : null;

    static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    static string Normalize(string path) => Path.GetFullPath(path).TrimEnd('\\', '/');
}
