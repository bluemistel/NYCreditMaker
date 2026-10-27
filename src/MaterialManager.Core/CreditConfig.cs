using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace MaterialManager.Core;

/// <summary>
/// ユーザーが編集する設定。配布元ルール・個別上書き・固定項目・出力書式を持つ。
/// Eagle と YMM4 の情報は読み取り専用で、ここにはそれで判定できない分だけを書く。
/// </summary>
public sealed class CreditConfig
{
    /// <summary>YMM4 のフォルダ。空なら自動で探す（ymmp が参照するファイル → .ymmp の関連付け → 起動中の YMM4）</summary>
    public string Ymm4Directory { get; set; } = "";

    /// <summary>false なら YMM4 を .ymmp の関連付け・起動中のプロセスからは探さない（テスト用）</summary>
    public bool AutoDetectYmm4 { get; set; } = true;

    /// <summary>
    /// この配下の1階層目のフォルダを「立ち絵1件」とみなす。
    /// 空でも、ymmp の各キャラクターの立ち絵フォルダから共通の親フォルダを推定して使う
    /// </summary>
    public List<string> TachieRoots { get; set; } = [];

    /// <summary>この配下のファイルはクレジット対象外（自作の絵コンテなど）。YMM4 のフォルダは書かなくても自動で除外する</summary>
    public List<string> ExcludePaths { get; set; } = [];

    /// <summary>編集ソフト（YMM4）を「編集ソフト」の行として載せる。名前・作者・IDは YMM4 の使用素材一覧の設定から読む</summary>
    public bool IncludeApplication { get; set; } = true;

    /// <summary>自分の名義。該当する素材は「その他自作の〜」の1行にまとめる</summary>
    public List<string> SelfAuthors { get; set; } = [];

    /// <summary>分類ごとの自作素材の表記。未指定の分類は DefaultSelfLabel</summary>
    public Dictionary<string, string> SelfLabels { get; set; } = [];
    public string DefaultSelfLabel { get; set; } = "その他自作素材";

    /// <summary>
    /// ID も作者も記録がない素材を概要欄の候補から外す（自作や UGC サイトの素材が多いため）。
    /// 外したものも一覧には「未記録」として出る。projects の include で個別に戻せる。
    /// </summary>
    public bool RequireIdOrAuthor { get; set; } = true;

    /// <summary>メインから呼ばれていなくても使用扱いにするシーン名（サムネイル用など）</summary>
    public List<string> AlwaysUsedTimelines { get; set; } = [];

    /// <summary>このプロジェクトで使用扱いにするシーン（全プロジェクト共通の分＋プロジェクトごとに選んだ分）</summary>
    public List<string> AlwaysUsedTimelinesFor(string projectPath) => AlwaysUsedTimelines
        .Concat(Projects.Where(p => projectPath.Contains(p.ProjectPattern, StringComparison.OrdinalIgnoreCase)).SelectMany(p => p.AlwaysUsedTimelines))
        .Distinct().ToList();

    /// <summary>全プロジェクト共通の除外ルール（命名規則で自作素材を見分けるなど）</summary>
    public List<MaterialMatch> ExcludeRules { get; set; } = [];

    /// <summary>プロジェクトごとの採用/除外（流用で混入した素材を外す、未記録の素材を載せるなど）</summary>
    public List<ProjectRule> Projects { get; set; } = [];

    /// <summary>sources に無い作者の表記方式</summary>
    public DisplayMode DefaultDisplay { get; set; } = DisplayMode.Individual;

    /// <summary>概要欄に出す分類の順番。ここにない分類は末尾に並ぶ</summary>
    public List<string> CategoryOrder { get; set; } = [];

    /// <summary>概要欄に出さない分類（一覧には出る）</summary>
    public List<string> HiddenCategories { get; set; } = [];

    public List<SourceRule> Sources { get; set; } = [];

    /// <summary>作品ID → 正式な作品名・作者</summary>
    public Dictionary<string, WorkInfo> Works { get; set; } = [];

    /// <summary>パス（ファイルまたはフォルダ）または "eagle:ID" → 個別の上書き</summary>
    public Dictionary<string, MaterialOverride> Overrides { get; set; } = [];

    /// <summary>プラグインのアセンブリ名 → 表示名などの上書き</summary>
    public Dictionary<string, MaterialOverride> Plugins { get; set; } = [];

    /// <summary>キャラクター名 → 音声エンジン表記（YMM4 で「なし」にしているカスタムボイス用）</summary>
    public Dictionary<string, CastOverride> Cast { get; set; } = [];

    /// <summary>ymmp に現れないが毎回載せる項目（動画制作支援ツールなど）</summary>
    public List<PinnedItem> Pinned { get; set; } = [];

    public FormatSettings Format { get; set; } = new();

    public List<OutputProfile> Outputs { get; set; } =
    [
        new() { Name = "ニコニコ", File = "credit_nico.txt", MaxLength = 1000, TotalMaxLength = 1200, AuthorPrefix = "@", CountAsHtml = true },
        new() { Name = "YouTube", File = "credit_youtube.txt", MaxLength = 5000, TotalMaxLength = 5000, AuthorPrefix = "＠", CountAsHtml = false },
    ];

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static CreditConfig Load(string path)
    {
        using var fs = File.OpenRead(path);
        return JsonSerializer.Deserialize<CreditConfig>(fs, JsonOptions) ?? new CreditConfig();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }
}

public enum DisplayMode
{
    /// <summary>1素材1行（「作品名_ID@作者」）</summary>
    Individual,
    /// <summary>複数あれば「代表名ほか@作者」の1行にまとめる</summary>
    Summary,
    /// <summary>作者名だけを1行（OtoLogic、効果音ラボなど）</summary>
    AuthorOnly,
    /// <summary>作者名を見出しにして、その下に素材名を箇条書き</summary>
    Grouped,
    /// <summary>
    /// 作品IDだけをスペース区切りで並べる（分類ごとに1行にまとめる）。
    /// 作品IDが無い素材は作者名だけを載せる
    /// </summary>
    IdsOnly,
    /// <summary>制作者と配布元の URL を1行（「フリー素材ぱくたそ［ https://www.pakutaso.com ］」）。URL が分からなければ制作者名のみ</summary>
    AuthorUrl,
    /// <summary>制作者の次の行に配布元の URL。URL が分からなければ制作者名のみ</summary>
    AuthorUrlLines,
}

/// <summary>配布元（作者・サイト）の判定ルール</summary>
public sealed class SourceRule
{
    /// <summary>クレジットに出す正式名</summary>
    public required string Name { get; set; }

    /// <summary>表記ゆれ（"OtoLogic", "Otologic様" など）。@作者 や Eagle のタグ・フォルダ名と照合する</summary>
    public List<string> Aliases { get; set; } = [];

    /// <summary>Eagle の URL のホスト名（後方一致）</summary>
    public List<string> Domains { get; set; } = [];

    /// <summary>ファイル名・Eagle 名に対する正規表現</summary>
    public List<string> NamePatterns { get; set; } = [];

    /// <summary>作品名から取り除く正規表現（" OKUMONO (4)" など）</summary>
    public List<string> TitleStrip { get; set; } = [];

    /// <summary>表記方式。未指定なら defaultDisplay</summary>
    public DisplayMode? Display { get; set; }

    /// <summary>分類ごとの表記方式（"画像": "grouped" など）。Display より優先</summary>
    public Dictionary<string, DisplayMode> DisplayByCategory { get; set; } = [];

    /// <summary>false なら文字数超過でも短縮しない（ID を見せたい配布元など）</summary>
    public bool AllowShorten { get; set; } = true;

    /// <summary>まとめ表記のときの代表名（未指定なら最初の素材名）</summary>
    public string? SummaryTitle { get; set; }

    /// <summary>この配布元の音声を振り分ける分類（"BGM" など）</summary>
    public string? Category { get; set; }

    /// <summary>個別IDがないときに使う親作品ID（OtoLogic の nc325178 など）</summary>
    public string? DefaultContentId { get; set; }

    /// <summary>
    /// クレジットに出す配布元の URL（表記方式「制作者［URL］」「制作者＋URL」で使う）。
    /// 空なら素材の URL（上書きの URL か Eagle の URL）のサイトのトップ（https://ホスト名）を使う
    /// </summary>
    public string? Url { get; set; }

    /// <summary>自由に書けるメモ（利用規約・クレジットの書き方の指定など）。クレジット文には出さない</summary>
    public string? Note { get; set; }
}

public sealed class WorkInfo
{
    public string? Title { get; set; }
    public string? Author { get; set; }
    /// <summary>この作品IDを含む素材の分類（スクリーンショット素材を元の作品と同じ分類にするなど）</summary>
    public string? Category { get; set; }
}

public sealed class MaterialOverride
{
    public string? Title { get; set; }
    public string? Author { get; set; }
    public string? Category { get; set; }
    public List<string>? ContentIds { get; set; }
    public bool? Exclude { get; set; }
    /// <summary>素材のダウンロード元の URL（Eagle が無い・Eagle の URL が空のときに手で入れる）。配布元ルールのドメインと照合する</summary>
    public string? Url { get; set; }
}

/// <summary>キャラクターごとの上書き（キャラクター名で照合するので、別のプロジェクトでも有効）</summary>
public sealed class CastOverride
{
    /// <summary>合成音声ソフト（A.I.VOICE2、CeVIO AI、VoiSona Talk、VOICEVOX など）</summary>
    public string? Engine { get; set; }
    /// <summary>キャスト欄に出す名前（キャラクター設定名と変えたいとき）</summary>
    public string? VoiceName { get; set; }
    /// <summary>キャスト欄に載せない</summary>
    public bool? Exclude { get; set; }
    /// <summary>
    /// 規約で決められた表記（例: VOICEVOX:冥鳴ひまり）。指定するとソフトごとにまとめず、この文をそのまま1行で載せる
    /// </summary>
    public string? CreditText { get; set; }
    /// <summary>キャラクター自体の作品ID（二次創作ガイドラインなど）。クレジット文には出さず、親作品IDにだけ入れる</summary>
    public List<string>? ContentIds { get; set; }
}

/// <summary>素材の条件。指定した項目すべてに一致したら該当（正規表現は大文字小文字を区別しない）</summary>
public sealed class MaterialMatch
{
    /// <summary>作品名・ファイル名・Eagle の名前に対する正規表現</summary>
    public string? NamePattern { get; set; }
    /// <summary>パスに対する正規表現</summary>
    public string? PathPattern { get; set; }
    public string? Category { get; set; }
    public string? Author { get; set; }
    /// <summary>true: 作品IDあり / false: 作品IDなし</summary>
    public bool? HasContentId { get; set; }
}

public sealed class ProjectRule
{
    /// <summary>ymmp のパスにこの文字列を含むプロジェクトに適用</summary>
    public required string ProjectPattern { get; set; }

    /// <summary>
    /// 必ず載せる素材のキー。キーは作品ID（"im11356207"）、"eagle:EagleのID"、ファイル/フォルダのパス、
    /// "font:フォント名"、"plugin:アセンブリ名" のいずれか
    /// </summary>
    public List<string> Include { get; set; } = [];

    /// <summary>載せない素材のキー（書式は Include と同じ）。親作品IDからも外れる</summary>
    public List<string> Exclude { get; set; } = [];

    /// <summary>作品単体の共通記入欄（動画の説明など）。クレジット文の前に付けて出力する</summary>
    public string? CommonText { get; set; }

    /// <summary>このプロジェクトで、メインから呼ばれていなくても素材に含めるシーン（alwaysUsedTimelines に加える）</summary>
    public List<string> AlwaysUsedTimelines { get; set; } = [];

    /// <summary>手動で並べたクレジットの順（一覧の行キーの並び）。無い素材は自動の並びで後ろ</summary>
    public List<string> Order { get; set; } = [];

    /// <summary>手動で並べたキャストの順（キャラクター名の並び）</summary>
    public List<string> CastOrder { get; set; } = [];

    /// <summary>タイムスタンプ（チャプター）。TimestampsEnabled のときだけ共通記入欄の後に入れる</summary>
    public List<TimestampEntry> Timestamps { get; set; } = [];
    public bool TimestampsEnabled { get; set; }
}

public sealed class PinnedItem
{
    /// <summary>ymmp のパスにこの文字列を含むときだけ追加する。null なら常に追加</summary>
    public string? ProjectPattern { get; set; }
    public required string Category { get; set; }
    public required string Title { get; set; }
    public string? Author { get; set; }
    public List<string> ContentIds { get; set; } = [];
}

public sealed class FormatSettings
{
    public string Header { get; set; } = "クレジット表記";
    /// <summary>分類（キャスト・画像など）の見出し行。{category} を分類名に置換（例: "■{category}"）</summary>
    public string CategoryHeader { get; set; } = "{category}";
    public string Bullet { get; set; } = "・";

    /// <summary>
    /// {title} {ids} {at} {author} を置換。{at} は出力先ごとの authorPrefix（"@" / "＠"）。
    /// ID が無いときは "({ids})" が、作者が無いときは "{at}{author}" が消える。
    /// ID は括弧で囲む（ニコニコの概要欄では "_" でつなぐと作品IDのリンクにならないため）
    /// </summary>
    public string Item { get; set; } = "{title}({ids}){at}{author}";
    public string Summary { get; set; } = "{title}ほか{at}{author}";

    /// <summary>表記方式 grouped の見出し行と各行</summary>
    public string GroupHeader { get; set; } = "{author}";
    public string GroupBullet { get; set; } = "・";
    public string GroupItem { get; set; } = "{title}({ids})";

    /// <summary>表記方式「制作者［URL］」の1行。{author} 制作者 / {url} 配布元の URL</summary>
    public string AuthorUrl { get; set; } = "{author}［ {url} ］";
    /// <summary>表記方式「制作者＋URL」。改行で2行に分ける</summary>
    public string AuthorUrlLines { get; set; } = "{author}\n{url}";

    /// <summary>以前の既定値。"_" でつなぐとニコニコの概要欄で作品IDのリンクにならない</summary>
    public const string LegacyItem = "{title}_{ids}{at}{author}";
    public const string LegacyGroupItem = "{title}_{ids}";
}

/// <summary>出力先ごとの設定（文字数上限、@ の表記）</summary>
public sealed class OutputProfile
{
    public required string Name { get; set; }
    public required string File { get; set; }
    /// <summary>クレジット文だけの目安の文字数（改行込み）。超えたら短縮する。null なら短縮しない</summary>
    public int? MaxLength { get; set; }
    /// <summary>概要欄の上限（共通記入欄＋クレジット文）。クレジット文はこれにも収まるよう短縮する</summary>
    public int? TotalMaxLength { get; set; }
    /// <summary>作者名の前に付ける記号。YouTube では半角 @ がメンション扱いになるので全角 ＠ など</summary>
    public string AuthorPrefix { get; set; } = "@";
    /// <summary>
    /// HTML に変換した後の文字数で数えるか。ニコニコは改行を &lt;br&gt;、&amp; &lt; &gt; を &amp;amp; &amp;lt; &amp;gt; に
    /// 変換してから数える。未指定なら名前かファイル名に「ニコニコ」か「nico」を含む出力先だけ true
    /// </summary>
    public bool? CountAsHtml { get; set; }

    public bool EffectiveCountAsHtml => CountAsHtml ?? IsNiconico;

    /// <summary>タイムスタンプの書き方。未指定なら名前かファイル名に「ニコニコ」か「nico」を含む出力先は「#mm:ss」、それ以外は「mm:ss」</summary>
    public TimestampStyle? Timestamps { get; set; }

    public TimestampStyle EffectiveTimestampStyle => Timestamps ?? (IsNiconico ? TimestampStyle.Niconico : TimestampStyle.YouTube);

    bool IsNiconico => Name.Contains("ニコニコ", StringComparison.Ordinal) || Name.Contains("nico", StringComparison.OrdinalIgnoreCase)
                       || File.Contains("nico", StringComparison.OrdinalIgnoreCase);

    /// <summary>この出力先の数え方での文字数</summary>
    public int Count(string text) => CreditBuilder.Count(text, EffectiveCountAsHtml);
}
