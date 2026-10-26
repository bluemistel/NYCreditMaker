using System.Text.Json;
using System.Text.RegularExpressions;

namespace MaterialManager.Core;

public sealed class ScanOptions
{
    /// <summary>メインから呼ばれていなくても使用扱いにするシーン名（サムネイル用など）</summary>
    public IReadOnlyCollection<string> AlwaysUsedTimelines { get; init; } = [];
}

/// <summary>
/// ymmp(JSON) を走査し、ファイル・フォント・プラグイン・キャストへの参照を集める。
/// YMM4 の「使用素材一覧」と違い、ファイル名を加工せず元のパスのまま扱う。
/// メイン（先頭のタイムライン）からシーンアイテムでたどれないシーン、非表示アイテム、非表示レイヤーは「未使用」として数える。
/// </summary>
public static partial class YmmpScanner
{
    [GeneratedRegex(@"^[A-Za-z]:[\\/]")]
    private static partial Regex AbsolutePathRegex();

    static readonly HashSet<string> CustomVoiceProps = ["Hatsuon"];
    static readonly HashSet<string> IgnoredProps = ["CustomVoiceDirectory", "CustomVoiceFileName", "LayoutXml"];

    sealed class Context(Dictionary<(MaterialKind, string), ScannedMaterial> materials, Dictionary<string, int> characterUse)
    {
        public Dictionary<(MaterialKind, string), ScannedMaterial> Materials { get; } = materials;
        public Dictionary<string, int> CharacterUse { get; } = characterUse;
        public bool Used { get; set; }
        public string Timeline { get; set; } = "";
    }

    public static ScanResult Scan(string ymmpPath, ScanOptions? options = null)
    {
        options ??= new ScanOptions();
        using var fs = File.OpenRead(ymmpPath);
        using var doc = JsonDocument.Parse(fs, new JsonDocumentOptions { MaxDepth = 512 });
        var root = doc.RootElement;
        var result = new ScanResult { ProjectPath = ymmpPath };
        var ctx = new Context([], []);

        if (root.TryGetProperty("Timelines", out var timelines))
        {
            var used = ReachableTimelines(timelines, options.AlwaysUsedTimelines);
            // 「使用扱いにするシーン」を除いた、メインからだけでたどれるシーン（プロジェクト設定の画面で区別する）
            var fromMain = options.AlwaysUsedTimelines.Count == 0 ? used : ReachableTimelines(timelines, []);
            var first = true;
            foreach (var tl in timelines.EnumerateArray())
            {
                var id = tl.GetProperty("ID").GetString() ?? "";
                var name = tl.TryGetProperty("Name", out var n) ? n.GetString() ?? "" : "";
                result.Timelines.Add(new TimelineInfo(name, used.Contains(id), IsMain: first, UsedFromMain: fromMain.Contains(id)));
                first = false;
                var hiddenLayers = HiddenLayers(tl);
                if (!tl.TryGetProperty("Items", out var items)) continue;
                foreach (var item in items.EnumerateArray())
                {
                    ctx.Timeline = name;
                    ctx.Used = used.Contains(id) && IsVisible(item, hiddenLayers);
                    Walk(item, null, null, ctx);
                }
            }
        }

        if (root.TryGetProperty("Characters", out var characters))
        {
            foreach (var ch in characters.EnumerateArray())
            {
                var name = ch.GetProperty("Name").GetString() ?? "";
                if (!ctx.CharacterUse.TryGetValue(name, out var count)) continue; // 使用中のシーンで喋っていないキャラクターは無視
                ctx.Timeline = "キャラクター設定";
                ctx.Used = true;
                Walk(ch, null, null, ctx);

                var engine = "";
                var voiceName = "";
                if (ch.TryGetProperty("Voice", out var voice) && voice.ValueKind == JsonValueKind.Object)
                {
                    engine = voice.TryGetProperty("API", out var api) ? api.GetString() ?? "" : "";
                    voiceName = voice.TryGetProperty("Arg", out var arg) ? arg.GetString() ?? "" : "";
                }
                var isCustomVoice = ch.TryGetProperty("CustomVoiceIsEnabled", out var cv) && cv.ValueKind == JsonValueKind.True;
                string? tachiePath = null;
                if (ch.TryGetProperty("TachieCharacterParameter", out var tp) && tp.ValueKind == JsonValueKind.Object)
                {
                    tachiePath = (tp.TryGetProperty("Directory", out var dirEl) ? dirEl.GetString() : null)
                                 ?? (tp.TryGetProperty("FilePath", out var fileEl) ? fileEl.GetString() : null);
                }
                result.Cast.Add(new CastMember(name, engine, voiceName, count, isCustomVoice, string.IsNullOrEmpty(tachiePath) ? null : tachiePath));
            }
        }

        result.Materials.AddRange(ctx.Materials.Values);
        return result;
    }

    /// <summary>先頭のタイムライン（メイン）と alwaysUsed のシーンから、表示中のシーンアイテムでたどれるタイムライン</summary>
    static HashSet<string> ReachableTimelines(JsonElement timelines, IReadOnlyCollection<string> alwaysUsed)
    {
        var refs = new Dictionary<string, List<string>>();
        string? rootId = null;
        foreach (var tl in timelines.EnumerateArray())
        {
            var id = tl.GetProperty("ID").GetString() ?? "";
            rootId ??= id;
            var list = refs[id] = [];
            var hiddenLayers = HiddenLayers(tl);
            if (!tl.TryGetProperty("Items", out var items)) continue;
            foreach (var item in items.EnumerateArray())
            {
                if (item.TryGetProperty("SceneId", out var sid) && sid.GetString() is { } s && IsVisible(item, hiddenLayers))
                    list.Add(s);
            }
        }

        var used = new HashSet<string>();
        var queue = new Queue<string>();
        foreach (var tl in timelines.EnumerateArray())
        {
            var id = tl.GetProperty("ID").GetString() ?? "";
            var name = tl.TryGetProperty("Name", out var n) ? n.GetString() ?? "" : "";
            if (id == rootId || alwaysUsed.Contains(name)) queue.Enqueue(id);
        }
        while (queue.TryDequeue(out var id))
        {
            if (!used.Add(id)) continue;
            foreach (var next in refs.GetValueOrDefault(id) ?? []) queue.Enqueue(next);
        }
        return used;
    }

    static HashSet<int> HiddenLayers(JsonElement timeline)
    {
        var hidden = new HashSet<int>();
        if (timeline.TryGetProperty("LayerSettings", out var ls) && ls.ValueKind == JsonValueKind.Object
            && ls.TryGetProperty("Items", out var items))
        {
            foreach (var l in items.EnumerateArray())
            {
                if (l.TryGetProperty("IsHidden", out var h) && h.ValueKind == JsonValueKind.True && l.TryGetProperty("Layer", out var layer))
                    hidden.Add(layer.GetInt32());
            }
        }
        return hidden;
    }

    static bool IsVisible(JsonElement item, HashSet<int> hiddenLayers)
    {
        if (item.TryGetProperty("IsHidden", out var h) && h.ValueKind == JsonValueKind.True) return false;
        return !(item.TryGetProperty("Layer", out var layer) && layer.ValueKind == JsonValueKind.Number && hiddenLayers.Contains(layer.GetInt32()));
    }

    static void Walk(JsonElement e, string? ownerType, string? property, Context ctx)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var x in e.EnumerateArray())
                    Walk(x, ownerType, property, ctx);
                break;

            case JsonValueKind.Object:
                if (e.TryGetProperty("$type", out var t) && t.GetString() is { } typeName)
                {
                    ownerType = typeName;
                    var comma = typeName.IndexOf(',');
                    var assembly = comma >= 0 ? typeName[(comma + 1)..].Trim() : "";
                    if (assembly.Length > 0 && !assembly.StartsWith("YukkuriMovieMaker", StringComparison.Ordinal))
                    {
                        var m = Get(ctx, MaterialKind.Plugin, assembly);
                        m.PluginTypes.Add(typeName[..comma].Trim());
                        if (property is not null) m.Properties.Add(property);
                    }
                }
                foreach (var p in e.EnumerateObject())
                {
                    if (p.Name == "$type" || IgnoredProps.Contains(p.Name)) continue;
                    if (p.Name == "CharacterName" && p.Value.ValueKind == JsonValueKind.String)
                    {
                        var c = p.Value.GetString() ?? "";
                        if (c.Length > 0 && ctx.Used) ctx.CharacterUse[c] = ctx.CharacterUse.GetValueOrDefault(c) + 1;
                        continue;
                    }
                    if (p.Value.ValueKind == JsonValueKind.String)
                        OnString(p.Name, p.Value.GetString()!, ownerType, ctx);
                    else
                        Walk(p.Value, ownerType, p.Name, ctx);
                }
                break;
        }
    }

    static void OnString(string prop, string value, string? ownerType, Context ctx)
    {
        if (value.Length == 0) return;
        var owner = ShortName(ownerType);

        if (prop == "Font")
        {
            Get(ctx, MaterialKind.Font, value).OwnerTypes.Add(owner);
            return;
        }
        if (!AbsolutePathRegex().IsMatch(value)) return;

        var kind = MaterialKind.File;
        if (CustomVoiceProps.Contains(prop) || (owner == "VoiceItem" && prop == "FilePath"))
            kind = MaterialKind.CustomVoice;

        var m = Get(ctx, kind, value);
        m.OwnerTypes.Add(owner);
        m.Properties.Add(prop);
        if (IsTachieContext(ownerType, owner, prop)) m.IsTachiePart = true;
    }

    static bool IsTachieContext(string? ownerType, string owner, string prop)
    {
        if (ownerType is not null && ownerType.Contains(".Tachie.", StringComparison.Ordinal)) return true;
        if (owner is "TachieItem" or "TachieFaceItem") return true;
        // VoiceItem 内の口パク等の差分パーツ
        return owner == "VoiceItem" && prop != "FilePath";
    }

    static string ShortName(string? typeName)
    {
        if (typeName is null) return "";
        var comma = typeName.IndexOf(',');
        var full = comma >= 0 ? typeName[..comma] : typeName;
        return full[(full.LastIndexOf('.') + 1)..];
    }

    static ScannedMaterial Get(Context ctx, MaterialKind kind, string key)
    {
        // Windows のパスは大文字小文字を区別しない
        var normKey = kind == MaterialKind.File || kind == MaterialKind.CustomVoice ? key.ToUpperInvariant() : key;
        if (!ctx.Materials.TryGetValue((kind, normKey), out var m))
            ctx.Materials[(kind, normKey)] = m = new ScannedMaterial { Kind = kind, Key = key };
        if (ctx.Used) m.UseCount++;
        else m.UnusedCount++;
        m.Timelines.Add(ctx.Timeline);
        return m;
    }
}
