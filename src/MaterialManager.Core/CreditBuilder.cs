using System.Text;
using System.Text.RegularExpressions;

namespace MaterialManager.Core;

/// <summary>概要欄の1行に相当する単位（同じ作品IDや同じ作品名の素材をまとめたもの）</summary>
public sealed class CreditLine
{
    public required string Category { get; init; }
    public required string Title { get; init; }
    public string? Author { get; init; }
    public List<string> ContentIds { get; init; } = [];
    public bool IsSelf { get; init; }
    public int MaterialCount { get; init; }
}

public sealed class CreditText
{
    /// <summary>共通記入欄とクレジット文の間</summary>
    public const string Separator = "\n\n";

    public required OutputProfile Profile { get; init; }
    /// <summary>クレジット文だけ</summary>
    public required string Text { get; init; }
    public required int Length { get; init; }
    public string CommonText { get; init; } = "";
    /// <summary>共通記入欄＋クレジット文（コピー・ファイル出力に使う）</summary>
    public string Combined => CommonText.Length > 0 ? CommonText + Separator + Text : Text;
    public int CommonLength => Profile.Count(CommonText);
    public int SeparatorLength => Profile.Count(Separator);
    public int TotalLength => Profile.Count(Combined);
    /// <summary>短縮のために表記方式を切り替えた作者</summary>
    public List<string> Shortened { get; init; } = [];
}

/// <summary>判定結果からクレジット表記文と親作品ID一覧を作る</summary>
/// <param name="application">YMM4 の設定から作った「編集ソフト」の行（固定項目と同じ扱い）</param>
public sealed partial class CreditBuilder(CreditConfig config, PinnedItem? application = null)
{
    // ID が無いときに消す部分。"({ids})" のように括弧で囲んでいれば括弧ごと、そうでなければ直前の区切り1文字ごと
    [GeneratedRegex(@"[\(（\[［]\{ids\}[\)）\]］]|[^{}\s]?\{ids\}")]
    private static partial Regex IdsSlotRegex();

    [GeneratedRegex(@"[^{}\s]?(\{at\})?\{author\}")]
    private static partial Regex AuthorSlotRegex();

    public List<CreditLine> BuildLines(IEnumerable<ResolvedMaterial> materials, string projectPath)
    {
        var lines = new List<CreditLine>();
        var visible = materials.Where(m => m.IsCreditCandidate && !config.HiddenCategories.Contains(m.Category));

        // 作品IDがあればIDで、なければ作者+作品名でまとめる（立ち絵はフォルダ単位）
        foreach (var g in visible.GroupBy(m => (m.Category, Key: m.ContentIds.FirstOrDefault() ?? (m.Author + "|" + UnitTitle(m)))))
        {
            var ids = g.SelectMany(m => m.ContentIds).Distinct().ToList();
            var title = ids.Select(id => config.Works.GetValueOrDefault(id)?.Title).FirstOrDefault(t => t is not null)
                ?? RepresentativeTitle(g.Select(m => m.Title).ToList());
            lines.Add(new CreditLine
            {
                Category = g.Key.Category,
                Title = title,
                Author = g.Select(m => m.Author).FirstOrDefault(a => a is not null),
                ContentIds = ids,
                IsSelf = g.Any(m => m.IsSelf),
                MaterialCount = g.Count(),
            });
        }

        foreach (var p in PinnedFor(projectPath))
        {
            // ymmp から同じ作品が拾えていれば固定項目は不要
            if (p.ContentIds.Count > 0 && p.ContentIds.All(id => lines.Any(l => l.ContentIds.Contains(id)))) continue;
            if (lines.Any(l => l.Category == p.Category && l.Title == p.Title)) continue;
            lines.Add(new CreditLine
            {
                Category = p.Category,
                Title = p.Title,
                Author = p.Author,
                ContentIds = p.ContentIds,
                IsSelf = p.Author is not null && config.SelfAuthors.Contains(p.Author),
                MaterialCount = 1,
            });
        }
        return lines;
    }

    IEnumerable<PinnedItem> PinnedFor(string projectPath) =>
        (application is null ? [] : new[] { application })
            .Concat(config.Pinned.Where(p => p.ProjectPattern is null || projectPath.Contains(p.ProjectPattern, StringComparison.OrdinalIgnoreCase)));

    static string UnitTitle(ResolvedMaterial m) => m.Category == "立ち絵" ? m.UnitKey : m.Title;

    /// <summary>同じ作品の素材名がばらばらなとき、共通の先頭部分か最頻の名前を代表にする</summary>
    static string RepresentativeTitle(List<string> titles)
    {
        if (titles.Distinct().Count() == 1) return titles[0];
        var prefix = titles.Aggregate((a, b) => new string(a.Zip(b).TakeWhile(p => p.First == p.Second).Select(p => p.First).ToArray()));
        prefix = prefix.TrimEnd(' ', '_', '-', '　', '(', '（');
        if (prefix.Length >= 4) return prefix;
        return titles.GroupBy(t => t).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Length).First().Key;
    }

    /// <summary>「ほか」表記の代表名。"ai93" のような型番より日本語の名前、多く使った素材を優先する</summary>
    static string SummaryRepresentative(List<CreditLine> items) =>
        items.OrderByDescending(l => l.Title.Any(c => c > 0x2E80))
            .ThenByDescending(l => l.MaterialCount)
            .ThenBy(l => l.Title.Length)
            .First().Title;

    /// <summary>
    /// キャラクターごとの合成音声ソフト・記載名を決める。
    /// カスタムボイスは YMM4 の音声設定が生成元とは限らないので、上書きが無ければ「不明」にする。
    /// </summary>
    public List<CastEntry> ResolveCast(IEnumerable<CastMember> cast) => cast.Select(c =>
    {
        var o = config.Cast.GetValueOrDefault(c.CharacterName);
        var ymm4Engine = c.IsCustomVoice || c.Engine is "" or "None" ? "" : c.Engine;
        var ymm4Name = c.IsCustomVoice || c.VoiceName.Length == 0 ? c.CharacterName : c.VoiceName;
        return new CastEntry(
            c,
            Engine: o?.Engine ?? ymm4Engine,
            DisplayName: o?.VoiceName ?? ymm4Name,
            IsExcluded: o?.Exclude == true,
            HasOverride: o is not null,
            CreditText: string.IsNullOrWhiteSpace(o?.CreditText) ? null : o.CreditText.Trim(),
            ContentIds: o?.ContentIds);
    }).ToList();

    /// <summary>
    /// キャスト欄（エンジンごとに「CeVIO AI さとうささら/すずきつづみ」）。
    /// 規約の表記があるキャラクターはまとめずに、その文をそのまま1行にする（例: VOICEVOX:冥鳴ひまり）
    /// </summary>
    public List<string> BuildCast(IEnumerable<CastMember> cast) =>
        ResolveCast(cast).Where(e => !e.IsExcluded)
            .GroupBy(e => e.CreditText is { } t ? (Fixed: true, Key: t) : (Fixed: false, Key: e.Engine))
            .Select(g => g.Key.Fixed
                ? g.Key.Key
                : (g.Key.Key.Length > 0 ? g.Key.Key + " " : "") + string.Join("/", g.Select(e => e.DisplayName).Distinct()))
            .ToList();

    SourceRule? Source(string author) => config.Sources.FirstOrDefault(s => s.Name == author);

    DisplayMode ConfiguredMode(string category, string author)
    {
        var s = Source(author);
        if (s is not null && s.DisplayByCategory.TryGetValue(category, out var byCat)) return byCat;
        return s?.Display ?? config.DefaultDisplay;
    }

    /// <summary>
    /// クレジット文を作る。profile.MaxLength を超える場合、短縮を許可された作者のうち行数の多いものから
    /// 「1素材1行/見出し+箇条書き」→「代表名ほか」→「作者名のみ」の順に切り替えて収める。
    /// </summary>
    public CreditText BuildText(List<CreditLine> lines, List<string> cast, OutputProfile profile, string commonText = "")
    {
        // クレジット文の上限は、目安（MaxLength）と「概要欄の上限 − 共通記入欄」の小さい方
        var commonCost = commonText.Length > 0 ? profile.Count(commonText) + profile.Count(CreditText.Separator) : 0;
        int? limit = profile.MaxLength;
        if (profile.TotalMaxLength is { } total)
            limit = Math.Min(limit ?? int.MaxValue, Math.Max(0, total - commonCost));

        var modes = new Dictionary<(string Category, string Author), DisplayMode>();
        foreach (var g in lines.Where(l => l.Author is not null && !l.IsSelf).GroupBy(l => (l.Category, l.Author!)))
            modes[g.Key] = ConfiguredMode(g.Key.Item1, g.Key.Item2);

        var shortened = new List<string>();
        var text = Render(lines, cast, modes, profile);
        while (limit is { } max && profile.Count(text) > max)
        {
            var candidate = lines.Where(l => l.Author is not null && !l.IsSelf && (Source(l.Author)?.AllowShorten ?? true))
                .GroupBy(l => (l.Category, l.Author!))
                .Select(g => (g.Key, Lines: g.Count(), Mode: modes[g.Key]))
                .Where(x => x.Mode is not (DisplayMode.AuthorOnly or DisplayMode.IdsOnly) && (x.Lines > 1 || x.Mode == DisplayMode.Summary))
                .OrderBy(x => x.Mode == DisplayMode.Summary ? 1 : 0)
                .ThenByDescending(x => x.Lines)
                .FirstOrDefault();
            if (candidate.Key == default) break;
            modes[candidate.Key] = candidate.Mode == DisplayMode.Summary ? DisplayMode.AuthorOnly : DisplayMode.Summary;
            shortened.Add($"{candidate.Key.Category}/{candidate.Key.Item2}→{ModeLabel(modes[candidate.Key])}");
            text = Render(lines, cast, modes, profile);
        }
        return new CreditText { Profile = profile, Text = text, Length = profile.Count(text), Shortened = shortened, CommonText = commonText };
    }

    static string ModeLabel(DisplayMode m) => m switch
    {
        DisplayMode.Summary => "ほか",
        DisplayMode.AuthorOnly => "作者名のみ",
        DisplayMode.Grouped => "見出し",
        _ => "個別",
    };

    /// <summary>
    /// 文字数を数える。CRLF も改行1つとする。html なら HTML に変換した後の文字数
    /// （ニコニコの概要欄: 改行 → &lt;br&gt; で4文字、&amp; → &amp;amp; で5文字、&lt; &gt; → &amp;lt; &amp;gt; で4文字）
    /// </summary>
    public static int Count(string text, bool html = false)
    {
        var plain = text.Replace("\r\n", "\n").Replace('\r', '\n');
        if (!html) return plain.Length;
        return plain.Sum(c => c switch
        {
            '\n' => 4,
            '&' => 5,
            '<' or '>' => 4,
            _ => 1,
        });
    }

    string Render(List<CreditLine> lines, List<string> cast, Dictionary<(string, string), DisplayMode> modes, OutputProfile profile)
    {
        var f = config.Format;
        var at = profile.AuthorPrefix;
        var sb = new StringBuilder();
        if (f.Header.Length > 0) sb.Append(f.Header).Append("\n\n");

        var sections = new List<(string Category, List<string> Rows)>();
        if (cast.Count > 0) sections.Add(("キャスト", cast.Select(c => f.Bullet + c).ToList()));

        foreach (var cat in OrderCategories(lines.Select(l => l.Category)))
        {
            var rows = new List<string>();
            // 見出し+箇条書きのブロックは、後続の行が紛れ込んで見えないよう分類の末尾に置く
            var blocks = new List<string>();
            // 表記方式「作品IDのみ」の作品IDは分類ごとに1行にまとめる
            var idsOnly = new List<string>();
            var inCat = lines.Where(l => l.Category == cat).ToList();

            foreach (var g in inCat.Where(l => !l.IsSelf)
                         .GroupBy(l => l.Author)
                         .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
            {
                // 作者不明の素材は、既定が「作品IDのみ」ならそれに従い、それ以外は1素材1行
                var mode = g.Key is null
                    ? config.DefaultDisplay == DisplayMode.IdsOnly ? DisplayMode.IdsOnly : DisplayMode.Individual
                    : modes.GetValueOrDefault((cat, g.Key), DisplayMode.Individual);
                var items = g.OrderBy(l => l.Title, StringComparer.Ordinal).ToList();
                switch (mode)
                {
                    case DisplayMode.AuthorOnly:
                        rows.Add(f.Bullet + g.Key);
                        break;
                    case DisplayMode.IdsOnly:
                        idsOnly.AddRange(items.SelectMany(l => l.ContentIds));
                        // 作品IDの無い素材はクレジットが消えないよう作者名だけ載せる
                        if (g.Key is not null && items.Any(l => l.ContentIds.Count == 0))
                            rows.Add(f.Bullet + g.Key);
                        break;
                    case DisplayMode.Summary when items.Count > 1:
                        var title = Source(g.Key!)?.SummaryTitle ?? SummaryRepresentative(items);
                        rows.Add(f.Bullet + Fill(f.Summary, title, [], g.Key, at));
                        break;
                    case DisplayMode.Grouped:
                        blocks.Add(Fill(f.GroupHeader, "", [], g.Key, at));
                        blocks.AddRange(items.Select(l => f.GroupBullet + Fill(f.GroupItem, l.Title, l.ContentIds, null, at)));
                        break;
                    default:
                        rows.AddRange(items.Select(l => f.Bullet + Fill(f.Item, l.Title, l.ContentIds, l.Author, at)));
                        break;
                }
            }
            if (inCat.Any(l => l.IsSelf))
                rows.Add(f.Bullet + (config.SelfLabels.GetValueOrDefault(cat) ?? config.DefaultSelfLabel));
            if (idsOnly.Count > 0) rows.Add(f.Bullet + string.Join(" ", idsOnly.Distinct()));
            rows.AddRange(blocks);

            if (rows.Count > 0) sections.Add((cat, rows));
        }

        sb.AppendJoin("\n\n", sections.Select(s => CategoryHeading(s.Category) + "\n" + string.Join("\n", s.Rows)));
        return sb.ToString();
    }

    string CategoryHeading(string category) => FillCategory(config.Format.CategoryHeader, category);

    /// <summary>分類の見出しの書式に分類名を入れる（設定画面のプレビューでも使う）</summary>
    public static string FillCategory(string template, string category) =>
        string.IsNullOrEmpty(template) ? category : template.Replace("{category}", category);

    IEnumerable<string> OrderCategories(IEnumerable<string> categories) =>
        categories.Distinct().OrderBy(c => config.CategoryOrder.IndexOf(c) is var i && i >= 0 ? i : int.MaxValue).ThenBy(c => c);

    /// <summary>書式テンプレートに値を入れる（設定画面のプレビューでも使う）</summary>
    public static string Fill(string template, string title, List<string> ids, string? author, string at)
    {
        var s = ids.Count > 0 ? template.Replace("{ids}", string.Join("_", ids)) : IdsSlotRegex().Replace(template, "");
        s = author is not null ? s.Replace("{author}", author) : AuthorSlotRegex().Replace(s, "");
        return s.Replace("{at}", at).Replace("{title}", title);
    }

    /// <summary>親作品登録用のID一覧（スペース区切り）。自作・非表示分類も含め、出力対象外にしたもの以外は全部。</summary>
    /// <param name="cast">キャラクター自体の作品ID（キャスト欄に載せるキャラクターのもの）を先頭に入れる</param>
    public string BuildIdList(IEnumerable<ResolvedMaterial> materials, string projectPath, IEnumerable<CastEntry>? cast = null)
    {
        var castIds = (cast ?? []).Where(c => !c.IsExcluded).SelectMany(c => c.Ids);
        var materialIds = materials.Where(m => m.Status != ResolveStatus.Excluded)
            .OrderBy(m => config.CategoryOrder.IndexOf(m.Category) is var i && i >= 0 ? i : int.MaxValue)
            .SelectMany(m => m.ContentIds);
        var ids = castIds.Concat(materialIds)
            .Concat(PinnedFor(projectPath).SelectMany(p => p.ContentIds))
            .Distinct();
        return string.Join(" ", ids);
    }
}
