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
    /// <summary>素材のダウンロード元の URL（まとめた素材のうち最初に見つかったもの）</summary>
    public string? Url { get; init; }
    /// <summary>この行にまとめた素材の一覧の行キー（固定項目は空）</summary>
    public List<string> UnitKeys { get; init; } = [];
    /// <summary>プロジェクトで手動に並べた順位（無ければ int.MaxValue で自動の並び）</summary>
    public int Rank { get; init; } = int.MaxValue;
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
    /// <summary>出力先の書き方にしたタイムスタンプ（無効なら空）</summary>
    public string TimestampText { get; init; } = "";
    /// <summary>クレジット文の前に付ける部分（共通記入欄、空行、タイムスタンプ）</summary>
    public string Prefix => Join(CommonText, TimestampText);
    /// <summary>共通記入欄・タイムスタンプ＋クレジット文（コピー・ファイル出力に使う）</summary>
    public string Combined => Join(Prefix, Text);
    public int CommonLength => Profile.Count(CommonText);
    public int TimestampLength => Profile.Count(TimestampText);
    public int SeparatorLength => Profile.Count(Separator);
    public int TotalLength => Profile.Count(Combined);
    /// <summary>短縮のために表記方式を切り替えた作者</summary>
    public List<string> Shortened { get; init; } = [];

    /// <summary>空でないものを空行で区切ってつなぐ</summary>
    internal static string Join(params string[] parts) => string.Join(Separator, parts.Where(p => p.Length > 0));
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
        var ranks = CreditOrdering.Ranks(config.Projects
            .Where(p => projectPath.Contains(p.ProjectPattern, StringComparison.OrdinalIgnoreCase)).SelectMany(p => p.Order));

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
                Url = g.Select(m => m.Url).FirstOrDefault(u => u is not null),
                UnitKeys = g.Select(m => m.UnitKey).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                Rank = g.Select(m => ranks.TryGetValue(m.UnitKey, out var r) ? r : int.MaxValue).Min(),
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
    public List<string> BuildCast(IEnumerable<CastMember> cast, string projectPath = "") =>
        BuildCast(OrderCast(ResolveCast(cast), projectPath));

    /// <summary>並べ済みのキャストからキャスト欄を作る</summary>
    public static List<string> BuildCast(IEnumerable<CastEntry> ordered) =>
        ordered.Where(e => !e.IsExcluded)
            .GroupBy(CastGroup)
            .Select(g => g.First().CreditText is { } fixedText
                ? fixedText
                : (g.First().Engine.Length > 0 ? g.First().Engine + " " : "") + string.Join("/", g.Select(e => e.DisplayName).Distinct()))
            .ToList();

    /// <summary>キャスト欄のまとまり（規約の表記があればその文だけで1行、無ければ合成音声ソフトごと）</summary>
    static string CastGroup(CastEntry e) => e.CreditText is { } t ? "表記:" + t : "ソフト:" + e.Engine;

    /// <summary>
    /// キャストを並べる。手動の順位（プロジェクトの castOrder）があればそれに従い、無ければ ymmp の登場順。
    /// 同じ合成音声ソフトのキャラクターはまとめて並ぶ
    /// </summary>
    public List<CastEntry> OrderCast(List<CastEntry> entries, string projectPath)
    {
        var ranks = CreditOrdering.Ranks(config.Projects
            .Where(p => projectPath.Length > 0 && projectPath.Contains(p.ProjectPattern, StringComparison.OrdinalIgnoreCase))
            .SelectMany(p => p.CastOrder));
        int Rank(CastEntry e) => ranks.TryGetValue(e.Member.CharacterName, out var r) ? r : int.MaxValue;
        return entries.Select((e, i) => (Entry: e, Index: i))
            .GroupBy(x => CastGroup(x.Entry))
            .OrderBy(g => g.Min(x => Rank(x.Entry))).ThenBy(g => g.Min(x => x.Index))
            .SelectMany(g => g.OrderBy(x => Rank(x.Entry)).ThenBy(x => x.Index).Select(x => x.Entry))
            .ToList();
    }

    /// <summary>キャストタブの並べ替えに使う並び</summary>
    public static List<CreditOrderItem> CastOrder(IEnumerable<CastEntry> ordered) =>
        ordered.Select(e => new CreditOrderItem("キャスト", CastGroup(e), 0, [e.Member.CharacterName])).ToList();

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
    /// <param name="timestamps">タイムスタンプ（null なら入れない）。出力先の書き方にして共通記入欄の後に入れる</param>
    public CreditText BuildText(List<CreditLine> lines, List<string> cast, OutputProfile profile, string commonText = "",
        IReadOnlyList<TimestampEntry>? timestamps = null)
    {
        var timestampText = timestamps is null ? "" : Timestamps.Render(timestamps, profile.EffectiveTimestampStyle);
        // クレジット文の上限は、目安（MaxLength）と「概要欄の上限 − 共通記入欄・タイムスタンプ」の小さい方
        var prefix = CreditText.Join(commonText, timestampText);
        var commonCost = prefix.Length > 0 ? profile.Count(prefix) + profile.Count(CreditText.Separator) : 0;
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
                .Where(x => x.Mode is not (DisplayMode.AuthorOnly or DisplayMode.IdsOnly) && (x.Lines > 1 || IsAuthorLevel(x.Mode)))
                .OrderBy(x => IsAuthorLevel(x.Mode) ? 1 : 0)
                .ThenByDescending(x => x.Lines)
                .FirstOrDefault();
            if (candidate.Key == default) break;
            // 1素材1行・見出し → ほか → 制作者名のみ。URL 付きの表記は URL を外して制作者名のみ
            modes[candidate.Key] = IsAuthorLevel(candidate.Mode) ? DisplayMode.AuthorOnly : DisplayMode.Summary;
            shortened.Add($"{candidate.Key.Category}/{candidate.Key.Item2}→{ModeLabel(modes[candidate.Key])}");
            text = Render(lines, cast, modes, profile);
        }
        return new CreditText
        {
            Profile = profile, Text = text, Length = profile.Count(text), Shortened = shortened,
            CommonText = commonText, TimestampText = timestampText,
        };
    }

    /// <summary>制作者ごとに1つにまとめる表記（次の短縮は「制作者名のみ」）</summary>
    static bool IsAuthorLevel(DisplayMode m) => m is DisplayMode.Summary or DisplayMode.AuthorUrl or DisplayMode.AuthorUrlLines;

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
            // 表記方式「作品IDのみ」の作品IDは分類ごとに1行にまとめる。作品IDの無い素材は作者名だけ載せる
            var idsOnly = new List<string>();
            var idsOnlyAuthors = new List<string>();

            foreach (var g in Arrange(cat, lines.Where(l => l.Category == cat).ToList(), modes))
            {
                var items = g.Items;
                switch (g.Segment)
                {
                    case Segment.Self:
                        rows.Add(f.Bullet + (config.SelfLabels.GetValueOrDefault(cat) ?? config.DefaultSelfLabel));
                        break;
                    case Segment.IdsOnly:
                        idsOnly.AddRange(items.SelectMany(l => l.ContentIds));
                        if (g.Author is not null && items.Any(l => l.ContentIds.Count == 0)) idsOnlyAuthors.Add(f.Bullet + g.Author);
                        break;
                    case Segment.Grouped:
                        blocks.Add(Fill(f.GroupHeader, "", [], g.Author, at));
                        blocks.AddRange(items.Select(l => f.GroupBullet + Fill(f.GroupItem, l.Title, l.ContentIds, null, at)));
                        break;
                    case Segment.Normal when g.Mode == DisplayMode.AuthorOnly:
                        rows.Add(f.Bullet + g.Author);
                        break;
                    case Segment.Normal when g.Mode is DisplayMode.AuthorUrl or DisplayMode.AuthorUrlLines:
                        var url = AuthorUrl(g.Author!, items);
                        rows.Add(f.Bullet + (url is null ? g.Author : FillUrl(g.Mode == DisplayMode.AuthorUrl ? f.AuthorUrl : f.AuthorUrlLines, g.Author!, url)));
                        break;
                    case Segment.Normal when g.Mode == DisplayMode.Summary && items.Count > 1:
                        var title = Source(g.Author!)?.SummaryTitle ?? SummaryRepresentative(items);
                        rows.Add(f.Bullet + Fill(f.Summary, title, [], g.Author, at));
                        break;
                    default:
                        rows.AddRange(items.Select(l => f.Bullet + Fill(f.Item, l.Title, l.ContentIds, l.Author, at)));
                        break;
                }
            }
            rows.AddRange(idsOnlyAuthors);
            if (idsOnly.Count > 0) rows.Add(f.Bullet + string.Join(" ", idsOnly.Distinct()));
            rows.AddRange(blocks);

            if (rows.Count > 0) sections.Add((cat, rows));
        }

        sb.AppendJoin("\n\n", sections.Select(s => CategoryHeading(s.Category) + "\n" + string.Join("\n", s.Rows)));
        return sb.ToString();
    }

    /// <summary>分類の中の区画。通常の行 → 自作 → 作品IDのみ（1行にまとめる）→ 見出し表記（後の行が紛れ込まないよう末尾）</summary>
    enum Segment { Normal, Self, IdsOnly, Grouped }

    /// <summary>
    /// 分類の中の行を制作者ごとのまとまりにして並べる（クレジット文と一覧の「クレジット順」で共通）。
    /// 手動の順位があればそれに従い、無ければ素材の多い制作者順・作品名順
    /// </summary>
    List<(Segment Segment, string? Author, DisplayMode Mode, List<CreditLine> Items)> Arrange(
        string category, List<CreditLine> inCat, Dictionary<(string, string), DisplayMode> modes)
    {
        static List<CreditLine> Sorted(IEnumerable<CreditLine> items) =>
            items.OrderBy(l => l.Rank).ThenBy(l => l.Title, StringComparer.Ordinal).ToList();

        var groups = inCat.Where(l => !l.IsSelf).GroupBy(l => l.Author)
            .Select(g =>
            {
                // 作者不明の素材は、既定が「作品IDのみ」ならそれに従い、それ以外は1素材1行
                var mode = g.Key is null
                    ? config.DefaultDisplay == DisplayMode.IdsOnly ? DisplayMode.IdsOnly : DisplayMode.Individual
                    : modes.GetValueOrDefault((category, g.Key), DisplayMode.Individual);
                var segment = mode switch { DisplayMode.IdsOnly => Segment.IdsOnly, DisplayMode.Grouped => Segment.Grouped, _ => Segment.Normal };
                return (Segment: segment, Author: g.Key, Mode: mode, Items: Sorted(g));
            })
            .ToList();
        var self = inCat.Where(l => l.IsSelf).ToList();
        if (self.Count > 0) groups.Add((Segment.Self, null, DisplayMode.Individual, Sorted(self)));
        return groups
            .OrderBy(g => g.Segment)
            .ThenBy(g => g.Items.Min(l => l.Rank))
            .ThenByDescending(g => g.Items.Count)
            .ThenBy(g => g.Author, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>一覧の「クレジット順」と手動の並べ替えに使う、クレジット文の行の並び（表記方式は設定どおり、短縮前）</summary>
    public List<CreditOrderItem> CreditOrder(List<CreditLine> lines)
    {
        var modes = lines.Where(l => l.Author is not null && !l.IsSelf).Select(l => (l.Category, l.Author!)).Distinct()
            .ToDictionary(k => k, k => ConfiguredMode(k.Item1, k.Item2));
        return OrderCategories(lines.Select(l => l.Category))
            .SelectMany(cat => Arrange(cat, lines.Where(l => l.Category == cat).ToList(), modes)
                .SelectMany(g => g.Items.Where(l => l.UnitKeys.Count > 0)
                    .Select(l => new CreditOrderItem(cat, g.Segment == Segment.Self ? "（自作）" : g.Author ?? "", (int)g.Segment, l.UnitKeys))))
            .ToList();
    }

    /// <summary>
    /// 制作者の URL。配布元ルールの URL があればそれ、無ければ素材の URL のサイトのトップ（https://ホスト名）
    /// </summary>
    string? AuthorUrl(string author, IEnumerable<CreditLine> items) =>
        Source(author)?.Url is { Length: > 0 } ruleUrl ? ruleUrl : items.Select(l => SiteUrl(l.Url)).FirstOrDefault(u => u is not null);

    /// <summary>URL のサイトのトップ（"https://www.pakutaso.com/20230101.html" → "https://www.pakutaso.com"）</summary>
    public static string? SiteUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https"
            ? u.GetLeftPart(UriPartial.Authority)
            : null;

    /// <summary>「制作者［URL］」などの書式に値を入れる（設定画面のプレビューでも使う）</summary>
    public static string FillUrl(string template, string author, string url) =>
        template.Replace("{author}", author).Replace("{url}", url);

    string CategoryHeading(string category) => FillCategory(config.Format.CategoryHeader, category);

    /// <summary>分類の見出しの書式に分類名を入れる（設定画面のプレビューでも使う）</summary>
    public static string FillCategory(string template, string category) =>
        string.IsNullOrEmpty(template) ? category : template.Replace("{category}", category);

    IEnumerable<string> OrderCategories(IEnumerable<string> categories) =>
        categories.Distinct().OrderBy(c => config.CategoryOrder.IndexOf(c) is var i && i >= 0 ? i : int.MaxValue).ThenBy(c => c);

    /// <summary>書式テンプレートに値を入れる（設定画面のプレビューでも使う）</summary>
    public static string Fill(string template, string title, List<string> ids, string? author, string at)
    {
        // 複数の ID はスペース区切り（ニコニコの概要欄でそれぞれがリンクになる）
        var s = ids.Count > 0 ? template.Replace("{ids}", string.Join(" ", ids)) : IdsSlotRegex().Replace(template, "");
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
