using System.IO;
using MaterialDesignThemes.Wpf;
using MaterialManager.Core;

namespace MaterialManager.App.ViewModels;

/// <summary>一覧の編集できる列</summary>
public enum RowField
{
    Category,
    Title,
    Author,
}

/// <summary>
/// 一覧の1行。立ち絵はフォルダ単位で複数ファイルを1行にまとめる。
/// 編集後の再判定では行を作り直さず Update で中身だけ差し替える（スクロール位置・選択を保つため）。
/// </summary>
public sealed class MaterialRow : ObservableObject
{
    readonly Action<MaterialRow, RowField, string> onEdit;

    public MaterialRow(IReadOnlyList<ResolvedMaterial> members, ProjectDecision decision, bool hasEdit, bool isHiddenCategory,
        Action<MaterialRow, RowField, string> onEdit)
    {
        this.onEdit = onEdit;
        UnitKey = members[0].UnitKey;
        Update(members, decision, hasEdit, isHiddenCategory);
    }

    public string UnitKey { get; }
    public IReadOnlyList<ResolvedMaterial> Members { get; private set; } = [];
    public ResolvedMaterial Primary { get; private set; } = null!;
    public ProjectDecision Decision { get; private set; }
    public bool HasEdit { get; private set; }
    /// <summary>概要欄に出さない分類（config の hiddenCategories）</summary>
    public bool IsHiddenCategory { get; private set; }

    public void Update(IReadOnlyList<ResolvedMaterial> members, ProjectDecision decision, bool hasEdit, bool isHiddenCategory)
    {
        Members = members;
        // 立ち絵の一部ファイルだけ未使用、のような場合は「載る」側の状態を代表にする
        Primary = members.OrderBy(m => m.Status).First();
        Decision = decision;
        HasEdit = hasEdit;
        IsHiddenCategory = isHiddenCategory;
        OnPropertyChanged(string.Empty);
    }

    // ---- クレジット順（一覧の既定の並び）と手動の並べ替え
    long creditSortKey;
    bool canMoveUp, canMoveDown;
    /// <summary>クレジット文と同じ順に並べるためのキー（分類の順 → クレジット文での位置。載らない素材は分類の末尾）</summary>
    public long CreditSortKey { get => creditSortKey; set => Set(ref creditSortKey, value); }
    public bool CanMoveUp { get => canMoveUp; set => Set(ref canMoveUp, value); }
    public bool CanMoveDown { get => canMoveDown; set => Set(ref canMoveDown, value); }

    public ResolveStatus Status => Primary.Status;
    public string StatusLabel => Label(Status);
    public string Category => Primary.Category;
    public string Title => Primary.Title;
    public string? Author => Primary.Author;

    // 一覧で直接編集する列（確定すると全プロジェクト共通の上書きとして保存。空欄で自動判定に戻す）
    public string CategoryEdit { get => Category; set { if (value != Category) onEdit(this, RowField.Category, value); } }
    public string TitleEdit { get => Title; set { if (value != Title) onEdit(this, RowField.Title, value); } }
    public string AuthorEdit { get => Author ?? ""; set { if (value != (Author ?? "")) onEdit(this, RowField.Author, value); } }

    /// <summary>概要欄に載るか（一覧のチェックボックス）</summary>
    public bool IsIncluded => Primary.IsCreditCandidate && !IsHiddenCategory;
    /// <summary>チェックで切り替えられるか（概要欄に出さない分類・カスタムボイスは不可）</summary>
    public bool CanToggle => !IsHiddenCategory && Primary.Source.Kind != MaterialKind.CustomVoice;
    public string IncludeToolTip => !CanToggle
        ? $"分類「{Category}」は概要欄に出さない設定です"
        : IsIncluded ? "概要欄に載せる（外すとこのプロジェクトでは載せない）" : "概要欄に載せない（チェックするとこのプロジェクトで載せる）";

    public string Ids => string.Join(" ", Members.SelectMany(m => m.ContentIds).Distinct());
    public string IdsDisplay => Ids.Length > 0 ? Ids : "—";
    public IReadOnlyList<string> IdList => Members.SelectMany(m => m.ContentIds).Distinct().ToList();
    public int UseCount => Members.Sum(m => m.Source.UseCount);
    public int UnusedCount => Members.Sum(m => m.Source.UnusedCount);
    public string Scenes => string.Join(" / ", Members.SelectMany(m => m.Source.Timelines).Distinct());
    public string Evidence => string.Join(", ", Members.SelectMany(m => m.Evidence).Distinct());
    public string? ExcludeReason => Primary.ExcludeReason;
    public string Note => (Decision switch
    {
        ProjectDecision.Include => "載せる指定 ",
        ProjectDecision.Exclude => "載せない指定 ",
        _ => "",
    }) + (HasEdit ? "上書きあり " : "") + (ExcludeReason ?? "");

    public string? EagleId => Primary.EagleId;
    public string? EagleUrl => Primary.EagleUrl;
    public string? EagleNote => Primary.EagleNote;
    public string EagleTags => string.Join(", ", Primary.EagleTags);
    public string OverrideKey => Primary.OverrideKey;

    /// <summary>表示用のパス（立ち絵はフォルダ、複数ファイルならその旨）</summary>
    public string DisplayPath => Members.Count > 1 ? $"{Primary.UnitKey}（{Members.Count} ファイル）" : Primary.Source.Key;

    /// <summary>エクスプローラーで開く対象</summary>
    public string? LocalPath => Primary.Source.Kind is MaterialKind.File or MaterialKind.CustomVoice ? Primary.Source.Key : null;

    /// <summary>サムネイルが無いときに出す種類のアイコン</summary>
    public PackIconKind PlaceholderIcon => Primary.Source.Kind switch
    {
        MaterialKind.Font => PackIconKind.FormatFont,
        MaterialKind.Plugin => PackIconKind.PuzzleOutline,
        MaterialKind.CustomVoice => PackIconKind.MicrophoneOutline,
        _ => Category switch
        {
            "音声" or "BGM" or "効果音" or "環境音" => PackIconKind.MusicNoteOutline,
            "動画" => PackIconKind.MovieOpenOutline,
            "立ち絵" => PackIconKind.AccountBoxOutline,
            "MMD" => PackIconKind.CubeOutline,
            _ => PackIconKind.ImageOutline,
        },
    };

    public string SearchText => string.Join("\n", Title, Author, Ids, Category, Primary.Source.Key, EagleNote, EagleUrl, EagleTags);

    public static string Label(ResolveStatus s) => s switch
    {
        ResolveStatus.Resolved => "判明",
        ResolveStatus.Unresolved => "作者不明",
        ResolveStatus.Unrecorded => "未記録",
        _ => "除外",
    };
}

/// <summary>一覧の分類フィルター（分類ごとに表示/非表示）</summary>
public sealed class CategoryFilterItem(string name, bool isVisible, Action changed) : ObservableObject
{
    public string Name { get; } = name;

    int count;
    public int Count { get => count; set { if (Set(ref count, value)) OnPropertyChanged(nameof(Label)); } }
    public string Label => $"{Name} {Count}";

    bool visible = isVisible;
    public bool IsVisible { get => visible; set { if (Set(ref visible, value)) changed(); } }
}

/// <summary>キャラクタータブの1行。合成音声ソフト・記載名・掲載を編集できる（キャラクター名で全プロジェクト共通）</summary>
public sealed class CastRow : ObservableObject
{
    readonly Action<CastRow, Action<CastOverride>> onEdit;
    CastEntry entry;

    public CastRow(CastEntry entry, Action<CastRow, Action<CastOverride>> onEdit)
    {
        this.entry = entry;
        this.onEdit = onEdit;
    }

    public void Update(CastEntry e)
    {
        entry = e;
        OnPropertyChanged(string.Empty);
    }

    bool canMoveUp, canMoveDown;
    public bool CanMoveUp { get => canMoveUp; set => Set(ref canMoveUp, value); }
    public bool CanMoveDown { get => canMoveDown; set => Set(ref canMoveDown, value); }

    public string CharacterName => entry.Member.CharacterName;
    public int UseCount => entry.Member.UseCount;
    public bool IsCustomVoice => entry.Member.IsCustomVoice;
    public bool NeedsInput => entry.NeedsInput;
    public bool HasOverride => entry.HasOverride;

    /// <summary>YMM4 側の音声設定（参考表示）</summary>
    public string Ymm4Voice => IsCustomVoice
        ? "カスタムボイス（音声ファイル）"
        : entry.Member.Engine is "" or "None" ? "なし" : $"{entry.Member.Engine} / {entry.Member.VoiceName}";

    public string? TachieName => entry.Member.TachiePath is { } p ? Path.GetFileName(p.TrimEnd('\\')) : null;
    public string? TachiePath => entry.Member.TachiePath;

    /// <summary>キャスト欄に出す合成音声ソフト（空欄で YMM4 の設定に戻す）</summary>
    public string Engine
    {
        get => entry.Engine;
        set { if (value != entry.Engine) onEdit(this, o => o.Engine = Blank(value)); }
    }

    /// <summary>キャスト欄に出す名前（空欄でキャラクター設定名に戻す）</summary>
    public string DisplayName
    {
        get => entry.DisplayName;
        set { if (value != entry.DisplayName) onEdit(this, o => o.VoiceName = Blank(value)); }
    }

    public bool IsIncluded
    {
        get => !entry.IsExcluded;
        set { if (value == entry.IsExcluded) onEdit(this, o => o.Exclude = value ? null : true); }
    }

    /// <summary>規約で決められた表記（例: VOICEVOX:冥鳴ひまり）。入れるとソフト名・記載名の代わりにこの文を載せる</summary>
    public string CreditText
    {
        get => entry.CreditText ?? "";
        set { if (Blank(value) != entry.CreditText) onEdit(this, o => o.CreditText = Blank(value)); }
    }

    public bool HasCreditText => entry.CreditText is not null;

    /// <summary>キャラクター自体の作品ID（親作品IDにだけ入れる）。URL を貼っても ID だけ取り出す</summary>
    public string Ids
    {
        get => string.Join(" ", entry.Ids);
        set
        {
            var ids = ContentIds.Extract(value).Distinct().ToList();
            if (!ids.SequenceEqual(entry.Ids)) onEdit(this, o => o.ContentIds = ids.Count > 0 ? ids : null);
        }
    }

    static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>タイムスタンプ入力の1行（時刻と見出し）</summary>
public sealed class TimestampRow : ObservableObject
{
    string time = "", label = "";
    public string Time { get => time; set { if (Set(ref time, value)) OnPropertyChanged(nameof(IsValid)); } }
    public string Label { get => label; set => Set(ref label, value); }
    /// <summary>時刻として読める（読めない行は概要欄に入れない）</summary>
    public bool IsValid => Timestamps.Parse(Time) is not null;

    public TimestampEntry ToEntry() => new() { Time = Time, Label = Label };
}

public sealed class CreditTab
{
    public required string Name { get; init; }
    /// <summary>表示するクレジット文（共通記入欄は含まない）</summary>
    public required string Text { get; init; }
    /// <summary>コピーする文（共通記入欄＋クレジット文）</summary>
    public required string CopyText { get; init; }
    /// <summary>タブ見出しの文字数</summary>
    public required string Summary { get; init; }
    /// <summary>内訳・短縮の内容など</summary>
    public string? Detail { get; init; }
    /// <summary>メーターの対象（合計文字数。上限が無ければクレジット文字数）</summary>
    public int MeterLength { get; init; }
    /// <summary>メーターの上限。null ならメーターを出さない</summary>
    public int? MeterMax { get; init; }
    public bool HasMeter => MeterMax is not null;
    public double MeterValue => MeterMax is { } m && m > 0 ? Math.Min(100.0, MeterLength * 100.0 / m) : 0;
    /// <summary>"Normal"（〜90%）/ "Warn"（90〜100%）/ "Over"（超過）</summary>
    public string MeterLevel => MeterMax is not { } m ? "Normal" : MeterLength > m ? "Over" : MeterLength > m * 0.9 ? "Warn" : "Normal";
    public bool IsOver => MeterLevel == "Over";
    /// <summary>親作品ID のように等幅で見せるもの</summary>
    public bool IsMono { get; init; }
    /// <summary>共通記入欄と結合してコピーするタブか</summary>
    public bool HasCommon { get; init; }
    /// <summary>出力先のクレジット文のタブ（親作品ID のタブは false）。プレビュー・全文コピーの対象</summary>
    public bool IsCredit { get; init; }
}

public enum LinkKind
{
    Web,
    Eagle,
    Explorer,
}

/// <summary>詳細パネルの「確認・リンク」の1項目（アイコン＋リンク文字＋ガイド）</summary>
public sealed class LinkItem
{
    public required PackIconKind Icon { get; init; }
    public required string Text { get; init; }
    public string? Guide { get; init; }
    public required LinkKind Kind { get; init; }
    public required string Target { get; init; }
    public bool IsExternal => Kind == LinkKind.Web;
}
