using System.Text.Json;
using System.Text.RegularExpressions;

namespace MaterialManager.Core;

public sealed record EagleItem(
    string Id,
    string Name,
    string Url,
    string Annotation,
    IReadOnlyList<string> Tags,
    /// <summary>所属フォルダの名前（祖先フォルダ含む）</summary>
    IReadOnlyList<string> FolderNames);

/// <summary>
/// Eagle ライブラリのメタデータを読む（読み取り専用）。
/// YMM4 に投げ込んだファイルのパスは "～.library\images\{ID}.info\ファイル名" なので、
/// パスから直接 Eagle の項目を引ける。
/// </summary>
public sealed partial class EagleLibraryCache
{
    [GeneratedRegex(@"^(?<lib>.+?\.library)[\\/]images[\\/](?<id>[A-Z0-9]+)\.info[\\/]", RegexOptions.IgnoreCase)]
    private static partial Regex EaglePathRegex();

    readonly Dictionary<string, Dictionary<string, (string Name, string? Parent)>> folderMaps = new(StringComparer.OrdinalIgnoreCase);

    public EagleItem? Find(string filePath)
    {
        var m = EaglePathRegex().Match(filePath);
        if (!m.Success) return null;
        var lib = m.Groups["lib"].Value;
        var id = m.Groups["id"].Value;
        var metaPath = Path.Combine(lib, "images", id + ".info", "metadata.json");
        if (!File.Exists(metaPath)) return null;

        try
        {
            using var fs = File.OpenRead(metaPath);
            using var doc = JsonDocument.Parse(fs);
            var r = doc.RootElement;
            var folders = GetFolderMap(lib);
            var folderNames = new List<string>();
            if (r.TryGetProperty("folders", out var fids))
            {
                foreach (var f in fids.EnumerateArray())
                {
                    // 祖先フォルダもたどる（"BGM/BGMer" なら "BGMer", "BGM"）
                    var cur = f.GetString();
                    while (cur is not null && folders.TryGetValue(cur, out var info))
                    {
                        folderNames.Add(info.Name);
                        cur = info.Parent;
                    }
                }
            }
            return new EagleItem(
                id,
                Str(r, "name"),
                Str(r, "url"),
                Str(r, "annotation"),
                r.TryGetProperty("tags", out var tags) ? tags.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : [],
                folderNames);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            // 空や壊れた metadata.json が混ざっていることがある
            return null;
        }
    }

    static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    Dictionary<string, (string Name, string? Parent)> GetFolderMap(string lib)
    {
        if (folderMaps.TryGetValue(lib, out var map)) return map;
        map = [];
        try
        {
            using var fs = File.OpenRead(Path.Combine(lib, "metadata.json"));
            using var doc = JsonDocument.Parse(fs);
            if (doc.RootElement.TryGetProperty("folders", out var folders))
                AddFolders(folders, null, map);
        }
        catch (Exception ex) when (ex is JsonException or IOException) { }
        folderMaps[lib] = map;
        return map;
    }

    static void AddFolders(JsonElement folders, string? parent, Dictionary<string, (string, string?)> map)
    {
        foreach (var f in folders.EnumerateArray())
        {
            var id = Str(f, "id");
            map[id] = (Str(f, "name"), parent);
            if (f.TryGetProperty("children", out var children))
                AddFolders(children, id, map);
        }
    }
}
