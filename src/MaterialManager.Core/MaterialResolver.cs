using System.Text.RegularExpressions;

namespace MaterialManager.Core;

/// <summary>
/// 判定に使うフォルダ（設定値に、ymmp から推定・検出したものを足したもの）
/// </summary>
/// <param name="TachieRoots">1階層目のフォルダを立ち絵1件にまとめるフォルダ</param>
/// <param name="TachieUnits">フォルダ全体を立ち絵1件とするフォルダ（キャラクターの立ち絵フォルダ）</param>
/// <param name="ExcludePaths">配下の素材をクレジット対象外にするフォルダ（YMM4 のフォルダを含む）</param>
public sealed record ResolveContext(IReadOnlyList<string> TachieRoots, IReadOnlyList<string> TachieUnits, IReadOnlyList<string> ExcludePaths);

/// <summary>
/// 走査結果に、YMM4 設定・Eagle・プラグイン DLL・ユーザー設定を突き合わせて作者と作品IDを決める。
/// 作者の優先順位: 個別上書き → YMM4 で入力済みの制作者 → 作品ID登録 → 名前の @作者 → 配布元ルール（URL/タグ/フォルダ/名前）
/// </summary>
public sealed partial class MaterialResolver(
    CreditConfig config,
    Ymm4ResourceSettings ymm4,
    EagleLibraryCache eagle,
    PluginDetailsReader plugins,
    ResolveContext context)
{
    static readonly HashSet<string> ImageExt = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".psd", ".svg", ".tif", ".tiff"];
    static readonly HashSet<string> VideoExt = [".mp4", ".mov", ".avi", ".webm", ".mkv", ".wmv"];
    static readonly HashSet<string> AudioExt = [".mp3", ".wav", ".ogg", ".m4a", ".flac", ".aac", ".wma"];

    [GeneratedRegex(@"[\s_\-・]*[\(（]\d+[\)）]\s*$")]
    private static partial Regex CopySuffixRegex();

    [GeneratedRegex(@"(様|さん)$")]
    private static partial Regex HonorificRegex();

    public List<ResolvedMaterial> Resolve(ScanResult scan)
    {
        var projectRules = config.Projects
            .Where(p => scan.ProjectPath.Contains(p.ProjectPattern, StringComparison.OrdinalIgnoreCase)).ToList();
        var list = scan.Materials.Select(m => m.Kind switch
        {
            MaterialKind.File => ResolveFile(m),
            MaterialKind.Plugin => ResolvePlugin(m),
            MaterialKind.Font => ResolveFont(m),
            _ => new ResolvedMaterial
            {
                Source = m,
                Category = "カスタムボイス",
                Title = Path.GetFileNameWithoutExtension(m.Key),
                UnitKey = m.Key,
                OverrideKey = m.Key,
                ExcludeReason = "カスタムボイス",
            },
        }).ToList();
        foreach (var r in list) Classify(r, projectRules);
        return list;
    }

    /// <summary>
    /// 出力するかを決める。優先順: プロジェクトの include → 除外指定（プロジェクト/個別/パス/ルール） → 未使用シーン
    /// → 作者あり=判明 / IDのみ=作者不明 / どちらもなし=未記録（requireIdOrAuthor なら候補外）
    /// </summary>
    void Classify(ResolvedMaterial r, List<ProjectRule> projectRules)
    {
        var byAuthorOrId = r.Author is not null ? ResolveStatus.Resolved
            : r.ContentIds.Count > 0 || !config.RequireIdOrAuthor ? ResolveStatus.Unresolved
            : ResolveStatus.Unrecorded;

        if (r.Source.Kind != MaterialKind.CustomVoice && projectRules.Any(p => p.Include.Any(k => MatchesKey(r, k))))
        {
            r.Status = r.Author is not null ? ResolveStatus.Resolved : ResolveStatus.Unresolved;
            r.ExcludeReason = null;
            r.Evidence.Add("プロジェクトで採用");
            return;
        }
        if (projectRules.Any(p => p.Exclude.Any(k => MatchesKey(r, k)))) r.ExcludeReason ??= "プロジェクトで除外";
        if (config.ExcludeRules.Any(rule => Matches(r, rule))) r.ExcludeReason ??= "除外ルール";
        if (r.Source.UseCount == 0) r.ExcludeReason ??= "未使用(" + string.Join("/", r.Source.Timelines) + ")";

        r.Status = r.ExcludeReason is not null ? ResolveStatus.Excluded : byAuthorOrId;
    }

    /// <summary>素材のキー: 作品ID / "eagle:ID" / "font:名前" / "plugin:アセンブリ" / ファイル・フォルダのパス</summary>
    static bool MatchesKey(ResolvedMaterial r, string key)
    {
        if (ContentIds.IsContentId(key)) return r.ContentIds.Contains(key);
        if (key.StartsWith("eagle:", StringComparison.OrdinalIgnoreCase)) return r.EagleId == key[6..];
        if (key.StartsWith("font:") || key.StartsWith("plugin:")) return r.UnitKey == key;
        return Path.IsPathFullyQualified(key)
            && (r.Source.Key.Equals(key.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase) || IsUnder(r.Source.Key, key));
    }

    static bool Matches(ResolvedMaterial r, MaterialMatch rule)
    {
        if (rule.Category is not null && rule.Category != r.Category) return false;
        if (rule.Author is not null && rule.Author != r.Author) return false;
        if (rule.HasContentId is { } has && has != (r.ContentIds.Count > 0)) return false;
        if (rule.PathPattern is not null && !Regex.IsMatch(r.Source.Key, rule.PathPattern, RegexOptions.IgnoreCase)) return false;
        if (rule.NamePattern is not null)
        {
            var names = new[] { r.Title, Path.GetFileNameWithoutExtension(r.Source.Key) };
            if (!names.Any(n => Regex.IsMatch(n, rule.NamePattern, RegexOptions.IgnoreCase))) return false;
        }
        return true;
    }

    ResolvedMaterial ResolveFile(ScannedMaterial m)
    {
        var path = m.Key;
        var fileName = Path.GetFileNameWithoutExtension(path);
        // 立ち絵フォルダの1階層目、またはキャラクターの立ち絵フォルダそのものを「立ち絵1件」にまとめる
        var tachieUnit = context.TachieRoots.FirstOrDefault(r => IsUnder(path, r)) is { } root ? TachieUnit(path, root)
            : context.TachieUnits.FirstOrDefault(u => IsUnder(path, u));
        var isTachie = m.IsTachiePart || tachieUnit is not null;
        var unitKey = tachieUnit ?? (m.IsTachiePart ? Path.GetDirectoryName(path)! : path);

        var r = new ResolvedMaterial { Source = m, Category = "", Title = fileName, UnitKey = unitKey, OverrideKey = unitKey };

        var e = eagle.Find(path);
        if (e is not null)
        {
            r.EagleId = e.Id;
            r.EagleUrl = e.Url.Length > 0 ? e.Url : null;
            r.EagleNote = e.Annotation.Length > 0 ? e.Annotation : null;
            r.EagleTags = e.Tags;
            if (!isTachie) r.OverrideKey = "eagle:" + e.Id;
        }

        var ov = FindOverride(path, e?.Id);
        // ダウンロード元の URL: 手で入れた URL を Eagle の URL より優先する
        r.Url = ov?.Url ?? r.EagleUrl;
        if (ov?.Url is not null) r.Evidence.Add("URL:上書き");
        var y = ymm4.FindForPath(path);
        if (isTachie && y?.Author is null)
            y = ymm4.FindUnder(unitKey).FirstOrDefault(x => x.Author is not null) ?? y;

        // 名前の候補（優先順）。立ち絵はフォルダ名にも ID や @作者 が入っていることが多い
        var names = new List<string>();
        if (e is not null) names.Add(e.Name);
        names.Add(fileName);
        if (isTachie) names.AddRange(FolderNamesBetween(unitKey, path));

        // --- 作品ID
        if (ov?.ContentIds is { } fixedIds)
        {
            r.ContentIds.AddRange(fixedIds);
            r.Evidence.Add("ID:上書き");
        }
        else
        {
            AddIds(r, y?.ContentId is { } yid ? [yid] : [], "ID:YMM4");
            AddIds(r, names.SelectMany(ContentIds.Extract), "ID:名前");
            if (e is not null) AddIds(r, ContentIds.Extract(e.Url).Concat(ContentIds.Extract(e.Annotation)), "ID:Eagle");
            if (ov?.Url is { } ou) AddIds(r, ContentIds.Extract(ou), "ID:URL");
        }

        // --- 作者
        SourceRule? source = null;
        string? author = null;
        if (ov?.Author is { } oa) { author = oa; r.Evidence.Add("作者:上書き"); }
        else if (y?.Author is { } ya) { author = ya; r.Evidence.Add("作者:YMM4"); }
        else if (r.ContentIds.Select(id => config.Works.GetValueOrDefault(id)?.Author).FirstOrDefault(a => a is not null) is { } wa)
        { author = wa; r.Evidence.Add("作者:作品ID登録"); }
        else if (names.Select(AtAuthor).FirstOrDefault(a => a is not null) is { } at) { author = at; r.Evidence.Add("作者:@"); }
        else if (MatchSource(path, names, e, r.Url) is { } hit) { source = hit.Rule; author = hit.Rule.Name; r.Evidence.Add("作者:" + hit.Why); }
        else if (e?.FolderNames.Concat(e.Tags).FirstOrDefault(n => n.EndsWith('様')) is { } honored)
        {
            // Eagle で「蒲鉾さちこ様」のように敬称付きで分けているフォルダ・タグは作者名とみなす
            author = honored; r.Evidence.Add("作者:Eagle(様)");
        }

        if (author is not null)
        {
            source ??= FindSourceByName(author);
            author = source?.Name ?? StripHonorific(author);
        }
        r.Author = author;
        r.SourceName = source?.Name;
        if (r.ContentIds.Count == 0 && source?.DefaultContentId is { } dcid) AddIds(r, [dcid], "ID:配布元既定");

        // --- 作品名
        r.Title = ov?.Title
            ?? r.ContentIds.Select(id => config.Works.GetValueOrDefault(id)?.Title).FirstOrDefault(t => t is not null)
            ?? CleanTitle(y?.Name ?? (tachieUnit is not null ? Path.GetFileName(unitKey) : e?.Name ?? fileName), source);
        if (r.Title.Length == 0) r.Title = fileName;

        // ID が取れなかったとき、登録済み作品の名前と一致すればその ID を使う（"kulori_唯世かのん立ち絵" など）
        if (r.ContentIds.Count == 0 && FindWorkByTitle(r.Title, r.Author) is { } work)
        {
            AddIds(r, [work.Key], "ID:作品名一致");
            r.Title = work.Value.Title!;
            if (r.Author is null && work.Value.Author is { } wa2) { r.Author = wa2; r.Evidence.Add("作者:作品名一致"); }
        }

        // --- 分類
        r.Category = ov?.Category
            ?? r.ContentIds.Select(id => config.Works.GetValueOrDefault(id)?.Category).FirstOrDefault(c => c is not null)
            ?? (isTachie ? "立ち絵" : FileCategory(m, path, e, source));

        r.IsSelf = r.Author is not null && config.SelfAuthors.Contains(r.Author);
        if (ov?.Exclude == true) r.ExcludeReason = "個別除外";
        else if (context.ExcludePaths.Any(x => IsUnder(path, x))) r.ExcludeReason = "除外パス";
        return r;
    }

    ResolvedMaterial ResolvePlugin(ScannedMaterial m)
    {
        var info = plugins.Read(m.Key);
        // アプリでの編集（overrides の "plugin:"）を config.json の plugins より優先
        var ov = config.Overrides.GetValueOrDefault("plugin:" + m.Key) ?? config.Plugins.GetValueOrDefault(m.Key);
        var r = new ResolvedMaterial { Source = m, Category = "", Title = m.Key, UnitKey = "plugin:" + m.Key, OverrideKey = "plugin:" + m.Key };

        // 使われた型ごとの表示名（YMM4 で名前を付け直していればそれを優先）
        var names = m.PluginTypes
            .Select(t => ymm4.FindByKey("ve://" + t)?.Name ?? info.Types.GetValueOrDefault(t)?.DisplayName)
            .Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
        var yEntries = m.PluginTypes.Select(t => ymm4.FindByKey("ve://" + t)).Where(x => x is not null).ToList();

        r.Title = ov?.Title ?? (names.Count switch { 0 => m.Key, 1 => names[0]!, _ => names[0] + "ほか" });
        r.Author = ov?.Author ?? yEntries.Select(x => x!.Author).FirstOrDefault(a => a is not null) ?? info.AuthorName;
        if (r.Author is not null) r.Author = FindSourceByName(r.Author)?.Name ?? r.Author;

        var ids = ov?.ContentIds ?? yEntries.Select(x => x!.ContentId).Where(x => x is not null).Select(x => x!).ToList();
        if (ids.Count == 0 && info.ContentId is { } cid) ids = [cid];
        AddIds(r, ids, "ID:プラグイン");
        r.Evidence.Add(info.DllPath is null ? "DLL未検出" : "DLL:" + Path.GetFileName(info.DllPath));

        r.Category = ov?.Category
            ?? (m.Properties.Any(p => p.Contains("AudioEffect")) ? "音声エフェクト"
                : m.Properties.Any(p => p.Contains("Effect")) || m.PluginTypes.Any(t => t.EndsWith("Effect")) ? "映像エフェクト"
                : "プラグイン");
        r.IsSelf = r.Author is not null && config.SelfAuthors.Contains(r.Author);
        if (ov?.Exclude == true) r.ExcludeReason = "個別除外";
        return r;
    }

    ResolvedMaterial ResolveFont(ScannedMaterial m)
    {
        var ov = config.Overrides.GetValueOrDefault("font:" + m.Key);
        var r = new ResolvedMaterial
        {
            Source = m,
            Category = ov?.Category ?? "フォント",
            Title = ov?.Title ?? m.Key,
            Author = ov?.Author,
            UnitKey = "font:" + m.Key,
            OverrideKey = "font:" + m.Key,
        };
        if (ov?.ContentIds is { } ids) AddIds(r, ids, "ID:上書き");
        if (ov?.Exclude == true) r.ExcludeReason = "個別除外";
        return r;
    }

    string FileCategory(ScannedMaterial m, string path, EagleItem? e, SourceRule? source)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        string cat;
        if (m.OwnerTypes.Contains("AudioItem") || AudioExt.Contains(ext)) cat = "音声";
        else if (m.OwnerTypes.Contains("VideoItem")) cat = "動画";
        else if (m.OwnerTypes.Contains("ImageItem") || ImageExt.Contains(ext)) cat = "画像";
        else if (VideoExt.Contains(ext)) cat = "動画";
        else cat = "その他";

        if (cat == "音声")
        {
            if (source?.Category is { } sc) return sc;
            if (e is not null && (e.Tags.Contains("BGM") || e.FolderNames.Contains("BGM"))) return "BGM";
        }
        return cat;
    }

    (SourceRule Rule, string Why)? MatchSource(string path, List<string> names, EagleItem? e, string? url)
    {
        var host = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : null;
        foreach (var s in config.Sources)
        {
            if (host is not null && s.Domains.Any(d => host.Equals(d, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + d, StringComparison.OrdinalIgnoreCase)))
                return (s, "URL");
        }
        if (e is not null)
        {
            foreach (var s in config.Sources)
            {
                if (e.Tags.Any(t => NameMatches(s, t))) return (s, "Eagleタグ");
                if (e.FolderNames.Any(f => NameMatches(s, f))) return (s, "Eagleフォルダ");
            }
        }
        foreach (var s in config.Sources)
        {
            foreach (var p in s.NamePatterns)
            {
                var re = new Regex(p, RegexOptions.IgnoreCase);
                if (names.Any(n => re.IsMatch(n)) || re.IsMatch(path)) return (s, "名前パターン");
            }
        }
        return null;
    }

    /// <summary>作品名の完全一致、または6文字以上の作品名を含む場合に一致とみなす。作者が分かっていれば作者も一致が条件。</summary>
    KeyValuePair<string, WorkInfo>? FindWorkByTitle(string title, string? author)
    {
        foreach (var kv in config.Works)
        {
            if (kv.Value.Title is not { } t) continue;
            if (author is not null && kv.Value.Author is not null && kv.Value.Author != author) continue;
            if (title == t || (t.Length >= 6 && title.Contains(t, StringComparison.Ordinal))) return kv;
        }
        return null;
    }

    SourceRule? FindSourceByName(string name) => config.Sources.FirstOrDefault(s => NameMatches(s, name));

    static bool NameMatches(SourceRule s, string name)
    {
        var n = StripHonorific(name.Trim());
        return n.Equals(s.Name, StringComparison.OrdinalIgnoreCase)
            || s.Aliases.Any(a => n.Equals(StripHonorific(a), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>"ノアの箱舟@いらすとや" → "いらすとや"、"@KdRockmanx 両手を…" → "KdRockmanx"</summary>
    static string? AtAuthor(string name)
    {
        var at = name.LastIndexOf('@');
        if (at < 0) return null;
        string a;
        if (at == 0)
        {
            var sp = name.IndexOfAny([' ', '　']);
            a = sp > 0 ? name[1..sp] : name[1..];
        }
        else a = name[(at + 1)..];
        // "@イラストAC - 02"、"@OKUMONO (3)" のような連番は落とす
        a = Regex.Replace(ContentIds.Strip(a), @"\s+[-－]\s*\d+$|\s*[\(（]\d+[\)）]$", "");
        a = StripHonorific(a.Trim(' ', '_', '　'));
        return a.Length > 0 ? a : null;
    }

    static string StripHonorific(string s) => HonorificRegex().Replace(s.Trim(), "");

    string CleanTitle(string name, SourceRule? source)
    {
        var s = name;
        if (s.StartsWith('@'))
        {
            // ツイート由来の "@作者 本文…" は本文を作品名とする
            var sp = s.IndexOfAny([' ', '　']);
            s = sp > 0 ? s[(sp + 1)..] : s;
        }
        else
        {
            var at = s.LastIndexOf('@');
            if (at > 0) s = s[..at];
        }
        s = ContentIds.Strip(s);
        s = s.Replace("()", "").Replace("（）", "");
        if (source is not null)
            foreach (var p in source.TitleStrip) s = Regex.Replace(s, p, "");
        s = CopySuffixRegex().Replace(s, "");
        return s.Trim(' ', '_', '　', '-');
    }

    MaterialOverride? FindOverride(string path, string? eagleId)
    {
        if (eagleId is not null && config.Overrides.TryGetValue("eagle:" + eagleId, out var byEagle)) return byEagle;
        var p = Path.GetFullPath(path).TrimEnd('\\');
        while (!string.IsNullOrEmpty(p))
        {
            if (config.Overrides.FirstOrDefault(kv => kv.Key.TrimEnd('\\').Equals(p, StringComparison.OrdinalIgnoreCase)).Value is { } ov)
                return ov;
            p = Path.GetDirectoryName(p);
        }
        return null;
    }

    static void AddIds(ResolvedMaterial r, IEnumerable<string> ids, string evidence)
    {
        var added = false;
        foreach (var id in ids)
        {
            if (r.ContentIds.Contains(id)) continue;
            r.ContentIds.Add(id);
            added = true;
        }
        if (added) r.Evidence.Add(evidence);
    }

    static bool IsUnder(string path, string dir)
    {
        var d = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
        return Path.GetFullPath(path).StartsWith(d, StringComparison.OrdinalIgnoreCase);
    }

    static string TachieUnit(string path, string root)
    {
        var rel = Path.GetRelativePath(root, path);
        var first = rel.Split(['\\', '/'])[0];
        return Path.Combine(root, first);
    }

    static IEnumerable<string> FolderNamesBetween(string unitDir, string path)
    {
        var dir = Path.GetDirectoryName(path);
        var stop = Path.GetDirectoryName(unitDir.TrimEnd('\\'));
        while (dir is not null && !dir.Equals(stop, StringComparison.OrdinalIgnoreCase))
        {
            yield return Path.GetFileName(dir);
            dir = Path.GetDirectoryName(dir);
        }
    }
}
