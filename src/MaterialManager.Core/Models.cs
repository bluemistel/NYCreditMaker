namespace MaterialManager.Core;

/// <summary>ymmp 内で見つかった参照の種類</summary>
public enum MaterialKind
{
    File,
    Font,
    Plugin,
    CustomVoice,
}

/// <summary>ymmp を走査して得た「素材への参照」。同じキーは1件にまとめ、使用回数を数える。</summary>
public sealed class ScannedMaterial
{
    public required MaterialKind Kind { get; init; }

    /// <summary>File: 絶対パス / Font: フォント名 / Plugin: アセンブリ名</summary>
    public required string Key { get; init; }

    /// <summary>使用中のシーンでの参照回数</summary>
    public int UseCount { get; set; }

    /// <summary>未使用シーン・非表示アイテム/レイヤーでの参照回数</summary>
    public int UnusedCount { get; set; }

    /// <summary>参照されていたタイムライン（シーン）名</summary>
    public HashSet<string> Timelines { get; } = [];

    /// <summary>参照元のアイテム型（ImageItem, VideoItem, TachieItem など）</summary>
    public HashSet<string> OwnerTypes { get; } = [];

    /// <summary>参照元のプロパティ名（FilePath, Mouth, VideoEffects など）</summary>
    public HashSet<string> Properties { get; } = [];

    /// <summary>Plugin のとき、使われていた型のフルネーム</summary>
    public HashSet<string> PluginTypes { get; } = [];

    public bool IsTachiePart { get; set; }
}

/// <summary>
/// キャラクターと音声エンジン（ymmp のキャラクター設定から）。
/// カスタムボイスの実体は音声ファイルなので、YMM4 の設定からは生成元の合成音声ソフトが分からない。
/// </summary>
public sealed record CastMember(
    string CharacterName,
    string Engine,
    string VoiceName,
    int UseCount,
    bool IsCustomVoice = false,
    string? TachiePath = null);

/// <summary>ユーザー設定を反映したキャスト1人分（一覧表示・キャスト欄の生成用）</summary>
public sealed record CastEntry(
    CastMember Member,
    /// <summary>キャスト欄に出す合成音声ソフト名（空なら不明）</summary>
    string Engine,
    /// <summary>キャスト欄に出す名前</summary>
    string DisplayName,
    bool IsExcluded,
    bool HasOverride,
    /// <summary>規約で決められた表記（あればキャスト欄にこの文をそのまま載せる）</summary>
    string? CreditText = null,
    /// <summary>キャラクター自体の作品ID（親作品IDにだけ入れる）</summary>
    IReadOnlyList<string>? ContentIds = null)
{
    /// <summary>合成音声ソフトが分からず、入力が必要</summary>
    public bool NeedsInput => !IsExcluded && Engine.Length == 0 && CreditText is null;

    public IReadOnlyList<string> Ids => ContentIds ?? [];
}

/// <param name="IsUsed">素材を使用扱いにするシーン（メインからたどれる、または使用扱いに指定したシーンからたどれる）</param>
/// <param name="IsMain">先頭のタイムライン（メイン）</param>
/// <param name="UsedFromMain">指定が無くてもメインからたどれる</param>
public sealed record TimelineInfo(string Name, bool IsUsed, bool IsMain = false, bool UsedFromMain = false);

public sealed class ScanResult
{
    public required string ProjectPath { get; init; }
    public List<TimelineInfo> Timelines { get; } = [];
    public List<ScannedMaterial> Materials { get; } = [];
    public List<CastMember> Cast { get; } = [];
}

public enum ResolveStatus
{
    /// <summary>作者まで判明</summary>
    Resolved,
    /// <summary>作品IDはあるが作者不明（要入力）</summary>
    Unresolved,
    /// <summary>作品IDも作者も記録がない（自作や UGC サイトの素材が多い）。requireIdOrAuthor のとき出力候補外</summary>
    Unrecorded,
    /// <summary>出力しない（未使用・除外指定・カスタムボイスなど）。理由は ExcludeReason</summary>
    Excluded,
}

/// <summary>クレジット判定済みの素材</summary>
public sealed class ResolvedMaterial
{
    public required ScannedMaterial Source { get; init; }
    public required string Category { get; set; }
    public required string Title { get; set; }
    public string? Author { get; set; }
    public List<string> ContentIds { get; } = [];
    public ResolveStatus Status { get; set; }
    public string? ExcludeReason { get; set; }

    /// <summary>概要欄に載せる対象か（作者不明でも ID があれば載せる）</summary>
    public bool IsCreditCandidate => Status is ResolveStatus.Resolved or ResolveStatus.Unresolved;

    /// <summary>判定に使った情報源（"YMM4設定", "Eagle:URL" など）。一覧で根拠を確認するため。</summary>
    public List<string> Evidence { get; } = [];

    /// <summary>グループ化の単位（立ち絵ならフォルダ、それ以外はキー）</summary>
    public required string UnitKey { get; set; }

    /// <summary>上書き・採用/除外の指定に使うキー（"eagle:ID"、立ち絵フォルダ、"plugin:"、"font:"、パス）</summary>
    public required string OverrideKey { get; set; }

    public string? EagleId { get; set; }
    public string? EagleUrl { get; set; }
    /// <summary>素材のダウンロード元の URL（上書きの URL、無ければ Eagle の URL）</summary>
    public string? Url { get; set; }
    public string? EagleNote { get; set; }
    public IReadOnlyList<string> EagleTags { get; set; } = [];
    public bool IsSelf { get; set; }

    /// <summary>一致した配布元ルールの名前</summary>
    public string? SourceName { get; set; }
}
