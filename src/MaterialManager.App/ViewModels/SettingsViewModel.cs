using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Input;
using MaterialDesignThemes.Wpf;
using MaterialManager.Core;

namespace MaterialManager.App.ViewModels;

public sealed record SettingsPage(PackIconKind Icon, string Title, string Description);

/// <summary>表記方式の選択肢（"default" は配布元ルールで「既定に従う」）</summary>
public sealed record DisplayOption(string Key, string Label, DisplayMode? Mode);

/// <summary>
/// 設定画面。config.json（edits.json を重ねる前の素の設定）を項目ごとに編集し、ToConfig で書き戻す。
/// 設定画面で扱わない項目（overrides・plugins・cast・projects）は元の値をそのまま引き継ぐ。
/// WPF のウィンドウに依存しないので単体テストできる（フォルダ選択だけ PickFolder で外から渡す）。
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    readonly CreditConfig original;

    public static IReadOnlyList<DisplayOption> DisplayOptions { get; } =
    [
        new("individual", "1素材1行（素材名(ID)@制作者）", DisplayMode.Individual),
        new("summary", "代表素材ほか@制作者", DisplayMode.Summary),
        new("grouped", "制作者を見出しに、素材を箇条書き", DisplayMode.Grouped),
        new("authorOnly", "制作者名のみ", DisplayMode.AuthorOnly),
        new("idsOnly", "作品IDのみ（スペース区切り）", DisplayMode.IdsOnly),
        new("authorUrl", "制作者［ URL ］", DisplayMode.AuthorUrl),
        new("authorUrlLines", "制作者＋改行＋URL", DisplayMode.AuthorUrlLines),
    ];

    /// <summary>配布元ルール用（既定に従う、を含む）</summary>
    public static IReadOnlyList<DisplayOption> SourceDisplayOptions { get; } =
        [new("default", "既定に従う（一般設定）", null), .. DisplayOptions];

    public static IReadOnlyList<string> HasContentIdOptions { get; } = ["問わない", "あり", "なし"];

    public IReadOnlyList<SettingsPage> Pages { get; } =
    [
        new(PackIconKind.TuneVariant, "一般", "自分の名義・未記録素材の扱い・既定の表記方式"),
        new(PackIconKind.FormatListBulleted, "分類", "並び順・概要欄に出す分類・自作素材の表記"),
        new(PackIconKind.Earth, "配布元ルール", "作者の判定と、作者ごとの表記方式"),
        new(PackIconKind.CardTextOutline, "作品ID", "作品IDごとの正式な作品名・作者・分類"),
        new(PackIconKind.ClipboardTextOutline, "固定項目", "ymmp に現れないが毎回載せるもの"),
        new(PackIconKind.MinusCircleOutline, "除外ルール", "命名規則などで全プロジェクト共通に除外"),
        new(PackIconKind.TextBoxOutline, "書式・出力", "クレジット文の書式と、出力先ごとの文字数・記号"),
        new(PackIconKind.FolderOpenOutline, "フォルダ", "YMM4・立ち絵・除外するフォルダ"),
    ];

    int pageIndex;
    public int PageIndex { get => pageIndex; set => Set(ref pageIndex, value); }

    /// <summary>フォルダ選択ダイアログ（ウィンドウ側で設定）</summary>
    public Func<string?, string?>? PickFolder { get; set; }

    /// <param name="knownCategories">今のプロジェクトにある分類（分類ページに並べる）</param>
    /// <param name="projectAuthors">
    /// 今のプロジェクトで使っている素材の作者。配布元ルールが無い作者も一覧に並べ、表記方式などを変えられるようにする
    /// （変更しなければ保存しない）
    /// </param>
    /// <param name="eagleNotes">今のプロジェクトの素材の Eagle のメモ（作者ごと）。配布元ルールに読み取り専用で出す</param>
    public SettingsViewModel(CreditConfig raw, IEnumerable<string>? knownCategories = null, IEnumerable<string>? projectAuthors = null,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? eagleNotes = null)
    {
        this.eagleNotes = eagleNotes ?? new Dictionary<string, IReadOnlyList<string>>();
        original = Clone(raw);

        // 一般
        selfAuthorsText = string.Join("、", raw.SelfAuthors);
        defaultSelfLabel = raw.DefaultSelfLabel;
        requireIdOrAuthor = raw.RequireIdOrAuthor;
        includeApplication = raw.IncludeApplication;
        alwaysUsedTimelinesText = string.Join("、", raw.AlwaysUsedTimelines);
        defaultDisplay = Key(raw.DefaultDisplay);

        // 分類: 並び順 → それ以外（非表示・自作表記・今のプロジェクトにある分類）
        var names = raw.CategoryOrder
            .Concat(raw.HiddenCategories).Concat(raw.SelfLabels.Keys).Concat(knownCategories ?? [])
            .Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();
        foreach (var n in names)
            Categories.Add(new CategorySetting(n, !raw.HiddenCategories.Contains(n), raw.SelfLabels.GetValueOrDefault(n) ?? ""));

        foreach (var s in raw.Sources) Sources.Add(SourceSetting.From(s));
        // ルールの無い作者（エクスプローラーから使った素材・YMM4 で入力した作者など）。名前・別名が一致するルールがあれば出さない
        var registered = raw.Sources.SelectMany(s => s.Aliases.Prepend(s.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var author in (projectAuthors ?? [])
                     .Where(a => !string.IsNullOrWhiteSpace(a) && !registered.Contains(a) && !raw.SelfAuthors.Contains(a))
                     .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal))
            Sources.Add(SourceSetting.Detected(author));
        foreach (var s in Sources) AttachEagleNotes(s);
        SelectedSource = Sources.FirstOrDefault();
        foreach (var (id, w) in raw.Works) Works.Add(new WorkSetting { Id = id, Title = w.Title ?? "", Author = w.Author ?? "", Category = w.Category ?? "" });
        foreach (var p in raw.Pinned)
            Pinned.Add(new PinnedSetting { ProjectPattern = p.ProjectPattern ?? "", Category = p.Category, Title = p.Title, Author = p.Author ?? "", IdsText = string.Join(" ", p.ContentIds) });
        foreach (var r in raw.ExcludeRules)
        {
            ExcludeRules.Add(new ExcludeRuleSetting
            {
                NamePattern = r.NamePattern ?? "",
                PathPattern = r.PathPattern ?? "",
                Category = r.Category ?? "",
                Author = r.Author ?? "",
                HasContentId = r.HasContentId switch { true => "あり", false => "なし", _ => "問わない" },
            });
        }

        // 書式・出力
        var f = raw.Format;
        (header, categoryHeader, bullet, itemFormat, summaryFormat, groupHeader, groupBullet, groupItem) =
            (f.Header, f.CategoryHeader, f.Bullet, f.Item, f.Summary, f.GroupHeader, f.GroupBullet, f.GroupItem);
        (authorUrlFormat, authorUrlLinesFormat) = (f.AuthorUrl, f.AuthorUrlLines);
        foreach (var o in raw.Outputs)
            Outputs.Add(new OutputSetting { Name = o.Name, File = o.File, MaxLength = o.MaxLength, TotalMaxLength = o.TotalMaxLength, AuthorPrefix = o.AuthorPrefix, CountAsHtml = o.EffectiveCountAsHtml });

        // フォルダ
        ymm4Directory = raw.Ymm4Directory;
        foreach (var p in raw.TachieRoots) TachieRoots.Add(new PathSetting(p));
        foreach (var p in raw.ExcludePaths) ExcludePaths.Add(new PathSetting(p));

        // プレビューは最初の出力先の記号を使うので、出力先の変更にも追従する
        Outputs.CollectionChanged += (_, e) =>
        {
            foreach (var o in e.NewItems?.OfType<OutputSetting>() ?? []) o.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Preview));
            OnPropertyChanged(nameof(Preview));
        };
        foreach (var o in Outputs) o.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Preview));

        AddCategoryCommand = new RelayCommand(AddCategory, () => !string.IsNullOrWhiteSpace(NewCategoryName));
        MoveCategoryCommand = new RelayCommand(p => Move(Categories, p as CategorySetting, -1));
        MoveCategoryDownCommand = new RelayCommand(p => Move(Categories, p as CategorySetting, 1));
        RemoveCategoryCommand = new RelayCommand(p => { if (p is CategorySetting c) Categories.Remove(c); });

        AddSourceCommand = new RelayCommand(() =>
        {
            var s = new SourceSetting { Name = "新しい配布元" };
            Sources.Add(s);
            SelectedSource = s;
        });
        RemoveSourceCommand = new RelayCommand(() =>
        {
            if (SelectedSource is null) return;
            var i = Sources.IndexOf(SelectedSource);
            Sources.Remove(SelectedSource);
            SelectedSource = Sources.Count == 0 ? null : Sources[Math.Min(i, Sources.Count - 1)];
        }, () => SelectedSource is not null);
        MoveSourceUpCommand = new RelayCommand(() => Move(Sources, SelectedSource, -1), () => SelectedSource is not null);
        MoveSourceDownCommand = new RelayCommand(() => Move(Sources, SelectedSource, 1), () => SelectedSource is not null);

        AddTachieRootCommand = new RelayCommand(() => AddPath(TachieRoots));
        AddExcludePathCommand = new RelayCommand(() => AddPath(ExcludePaths));
        RemovePathCommand = new RelayCommand(p =>
        {
            if (p is not PathSetting ps) return;
            TachieRoots.Remove(ps);
            ExcludePaths.Remove(ps);
        });
        BrowseYmm4Command = new RelayCommand(() => { if (PickFolder?.Invoke(Ymm4Directory) is { } d) Ymm4Directory = d; });
        AddOutputCommand = new RelayCommand(() => Outputs.Add(new OutputSetting { Name = "新しい出力先", File = $"credit_{Outputs.Count + 1}.txt" }));
        RemoveOutputCommand = new RelayCommand(p => { if (p is OutputSetting o) Outputs.Remove(o); });
        GoToPageCommand = new RelayCommand(p => { if (int.TryParse(p?.ToString(), out var i)) PageIndex = i; });
    }

    /// <summary>
    /// 配布元ルールのページを開き、author のルール（名前か別名が一致するもの）を選ぶ。
    /// ルールが無ければ「未登録」として一覧の末尾に足して選ぶ（変えなければ保存しない）。author が null ならページを開くだけ
    /// </summary>
    public void SelectSourceFor(string? author)
    {
        PageIndex = 2;
        if (string.IsNullOrWhiteSpace(author)) return;
        var source = Sources.FirstOrDefault(s => s.Name.Trim().Equals(author, StringComparison.OrdinalIgnoreCase))
                     ?? Sources.FirstOrDefault(s => Names(s.AliasesText).Contains(author, StringComparer.OrdinalIgnoreCase));
        if (source is null)
        {
            Sources.Add(source = SourceSetting.Detected(author));
            AttachEagleNotes(source);
        }
        SelectedSource = source;
    }

    readonly IReadOnlyDictionary<string, IReadOnlyList<string>> eagleNotes;

    /// <summary>ルールの名前・別名の作者の素材の Eagle のメモを付ける</summary>
    void AttachEagleNotes(SourceSetting s) =>
        s.EagleNotes = Names(s.AliasesText).Prepend(s.Name.Trim())
            .SelectMany(n => eagleNotes.FirstOrDefault(kv => kv.Key.Equals(n, StringComparison.OrdinalIgnoreCase)).Value ?? [])
            .Distinct().ToList();

    /// <summary>ほかのページへのリンク（パラメーターはページ番号）</summary>
    public ICommand GoToPageCommand { get; }

    // ===== 一般
    string selfAuthorsText, defaultSelfLabel, alwaysUsedTimelinesText, defaultDisplay;
    bool requireIdOrAuthor, includeApplication;
    /// <summary>編集ソフト（YMM4）の行を載せる</summary>
    public bool IncludeApplication { get => includeApplication; set => Set(ref includeApplication, value); }
    /// <summary>自分の名義（読点・カンマ区切り）</summary>
    public string SelfAuthorsText { get => selfAuthorsText; set => Set(ref selfAuthorsText, value); }
    public string DefaultSelfLabel { get => defaultSelfLabel; set => Set(ref defaultSelfLabel, value); }
    public bool RequireIdOrAuthor { get => requireIdOrAuthor; set => Set(ref requireIdOrAuthor, value); }
    public string AlwaysUsedTimelinesText { get => alwaysUsedTimelinesText; set => Set(ref alwaysUsedTimelinesText, value); }
    public string DefaultDisplay { get => defaultDisplay; set => Set(ref defaultDisplay, value); }

    // ===== 分類
    public ObservableCollection<CategorySetting> Categories { get; } = [];
    string newCategoryName = "";
    public string NewCategoryName { get => newCategoryName; set => Set(ref newCategoryName, value); }
    public ICommand AddCategoryCommand { get; }
    public ICommand MoveCategoryCommand { get; }
    public ICommand MoveCategoryDownCommand { get; }
    public ICommand RemoveCategoryCommand { get; }

    void AddCategory()
    {
        var name = NewCategoryName.Trim();
        if (name.Length == 0) return;
        if (Categories.All(c => c.Name != name)) Categories.Add(new CategorySetting(name, true, ""));
        NewCategoryName = "";
    }

    /// <summary>入力候補（配布元ルール・作品ID・固定項目の分類欄）</summary>
    public IEnumerable<string> CategoryNames => Categories.Select(c => c.Name);

    // ===== 配布元ルール
    public ObservableCollection<SourceSetting> Sources { get; } = [];
    SourceSetting? selectedSource;
    public SourceSetting? SelectedSource
    {
        get => selectedSource;
        set { if (Set(ref selectedSource, value)) OnPropertyChanged(nameof(HasSelectedSource)); }
    }
    public bool HasSelectedSource => SelectedSource is not null;
    public ICommand AddSourceCommand { get; }
    public ICommand RemoveSourceCommand { get; }
    public ICommand MoveSourceUpCommand { get; }
    public ICommand MoveSourceDownCommand { get; }

    // ===== 作品ID・固定項目・除外ルール
    public ObservableCollection<WorkSetting> Works { get; } = [];
    public ObservableCollection<PinnedSetting> Pinned { get; } = [];
    public ObservableCollection<ExcludeRuleSetting> ExcludeRules { get; } = [];

    // ===== 書式・出力
    string header, categoryHeader, bullet, itemFormat, summaryFormat, groupHeader, groupBullet, groupItem, authorUrlFormat, authorUrlLinesFormat;
    /// <summary>表記方式「制作者［URL］」の書式（{author} {url}）</summary>
    public string AuthorUrlFormat { get => authorUrlFormat; set { if (Set(ref authorUrlFormat, value)) OnPropertyChanged(nameof(Preview)); } }
    /// <summary>表記方式「制作者＋URL」の書式（改行で2行に分ける）</summary>
    public string AuthorUrlLinesFormat { get => authorUrlLinesFormat; set { if (Set(ref authorUrlLinesFormat, value)) OnPropertyChanged(nameof(Preview)); } }
    public string Header { get => header; set { if (Set(ref header, value)) OnPropertyChanged(nameof(Preview)); } }
    /// <summary>分類の見出し（{category} が分類名。例: ■{category}）</summary>
    public string CategoryHeader { get => categoryHeader; set { if (Set(ref categoryHeader, value)) OnPropertyChanged(nameof(Preview)); } }
    public string Bullet { get => bullet; set { if (Set(ref bullet, value)) OnPropertyChanged(nameof(Preview)); } }
    public string ItemFormat { get => itemFormat; set { if (Set(ref itemFormat, value)) OnPropertyChanged(nameof(Preview)); } }
    public string SummaryFormat { get => summaryFormat; set { if (Set(ref summaryFormat, value)) OnPropertyChanged(nameof(Preview)); } }
    public string GroupHeader { get => groupHeader; set { if (Set(ref groupHeader, value)) OnPropertyChanged(nameof(Preview)); } }
    public string GroupBullet { get => groupBullet; set { if (Set(ref groupBullet, value)) OnPropertyChanged(nameof(Preview)); } }
    public string GroupItem { get => groupItem; set { if (Set(ref groupItem, value)) OnPropertyChanged(nameof(Preview)); } }
    public ObservableCollection<OutputSetting> Outputs { get; } = [];
    public ICommand AddOutputCommand { get; }
    public ICommand RemoveOutputCommand { get; }

    /// <summary>書式のプレビュー（最初の出力先の記号で表示）</summary>
    public string Preview
    {
        get
        {
            var at = Outputs.FirstOrDefault()?.AuthorPrefix ?? "@";
            var lines = new List<string>();
            if (Header.Length > 0) lines.AddRange([Header, ""]);
            lines.Add(CreditBuilder.FillCategory(CategoryHeader, "画像"));
            // 実在の素材名・配布元は使わない
            lines.Add(Bullet + CreditBuilder.Fill(ItemFormat, "素材名1", ["nc9999999"], "素材配布元A", at));
            lines.Add(Bullet + CreditBuilder.Fill(ItemFormat, "素材名2", [], "素材配布元B", at));
            lines.Add(Bullet + CreditBuilder.Fill(SummaryFormat, "素材名3", [], "素材配布元C", at));
            lines.Add(Bullet + "素材配布元D（制作者名のみ）");
            lines.Add(Bullet + CreditBuilder.FillUrl(AuthorUrlFormat, "素材配布元F", "https://example.com"));
            lines.Add(Bullet + CreditBuilder.FillUrl(AuthorUrlLinesFormat, "素材配布元G", "https://example.net").Replace("\r\n", "\n"));
            lines.Add(CreditBuilder.Fill(GroupHeader, "", [], "素材配布元E", at));
            lines.Add(GroupBullet + CreditBuilder.Fill(GroupItem, "素材名4", ["nc9999998"], null, at));
            lines.Add(GroupBullet + CreditBuilder.Fill(GroupItem, "素材名5", [], null, at));
            lines.Add("");
            lines.Add(CreditBuilder.FillCategory(CategoryHeader, "動画"));
            lines.Add(Bullet + "nc9999997 nc9999996（作品IDのみ）");
            return string.Join("\n", lines);
        }
    }

    // ===== フォルダ
    string ymm4Directory;
    public string Ymm4Directory { get => ymm4Directory; set => Set(ref ymm4Directory, value); }
    public ObservableCollection<PathSetting> TachieRoots { get; } = [];
    public ObservableCollection<PathSetting> ExcludePaths { get; } = [];
    public ICommand AddTachieRootCommand { get; }
    public ICommand AddExcludePathCommand { get; }
    public ICommand RemovePathCommand { get; }
    public ICommand BrowseYmm4Command { get; }

    void AddPath(ObservableCollection<PathSetting> list)
    {
        if (PickFolder?.Invoke(null) is { } d && list.All(p => !p.Path.Equals(d, StringComparison.OrdinalIgnoreCase)))
            list.Add(new PathSetting(d));
    }

    static void Move<T>(ObservableCollection<T> list, T? item, int delta) where T : class
    {
        if (item is null) return;
        var i = list.IndexOf(item);
        var j = i + delta;
        if (i < 0 || j < 0 || j >= list.Count) return;
        list.Move(i, j);
    }

    // ===== 検証・書き戻し
    /// <summary>保存前の検証。問題があれば「ページ: 内容」の一覧を返す</summary>
    public List<string> Validate()
    {
        var errors = new List<string>();
        void Regexes(string page, string label, IEnumerable<string> patterns)
        {
            foreach (var p in patterns)
            {
                try { _ = new Regex(p); }
                catch (ArgumentException) { errors.Add($"{page}: {label}「{p}」は正規表現として正しくありません"); }
            }
        }
        void Ids(string page, string label, IEnumerable<string> ids)
        {
            foreach (var id in ids.Where(i => !ContentIds.IsContentId(i)))
                errors.Add($"{page}: {label}「{id}」は作品IDの形式（sm/nc/im/td + 数字）ではありません");
        }

        if (Categories.Any(c => string.IsNullOrWhiteSpace(c.Name))) errors.Add("分類: 名前が空の分類があります");

        // 一覧に並べただけで変えていない作者は保存しないので検証もしない
        var sources = Sources.Where(s => !s.IsDetected || s.IsChanged).ToList();
        foreach (var s in sources)
        {
            if (string.IsNullOrWhiteSpace(s.Name)) errors.Add("配布元ルール: 名前が空のルールがあります");
            Regexes("配布元ルール", $"{s.Name} の名前パターン", Lines(s.NamePatternsText));
            Regexes("配布元ルール", $"{s.Name} の作品名から除く文字", Lines(s.TitleStripText));
            if (!string.IsNullOrWhiteSpace(s.DefaultContentId)) Ids("配布元ルール", $"{s.Name} の既定の作品ID", [s.DefaultContentId.Trim()]);
            foreach (var line in Lines(s.DisplayByCategoryText).Where(l => ParseCategoryDisplay(l) is null))
                errors.Add($"配布元ルール: {s.Name} の分類ごとの表記「{line}」は「分類: 方式」の形で書いてください");
        }
        foreach (var dup in sources.GroupBy(s => s.Name.Trim()).Where(g => g.Count() > 1))
            errors.Add($"配布元ルール: 「{dup.Key}」が重複しています");

        Ids("作品ID", "", Works.Select(w => w.Id.Trim()).Where(i => i.Length > 0));
        foreach (var dup in Works.GroupBy(w => w.Id.Trim()).Where(g => g.Key.Length > 0 && g.Count() > 1))
            errors.Add($"作品ID: 「{dup.Key}」が重複しています");

        foreach (var p in Pinned)
        {
            if (string.IsNullOrWhiteSpace(p.Title) || string.IsNullOrWhiteSpace(p.Category))
                errors.Add("固定項目: 分類と作品名は必須です");
            Ids("固定項目", "", Words(p.IdsText));
        }

        foreach (var r in ExcludeRules)
        {
            if (r.NamePattern.Length > 0) Regexes("除外ルール", "名前", [r.NamePattern]);
            if (r.PathPattern.Length > 0) Regexes("除外ルール", "パス", [r.PathPattern]);
            if (r.IsEmpty) errors.Add("除外ルール: 条件が1つもないルールはすべての素材を除外してしまいます");
        }

        if (CategoryHeader.Length > 0 && !CategoryHeader.Contains("{category}"))
            errors.Add("書式・出力: 分類の見出しには分類名の場所として {category} を入れてください（例: ■{category}）");
        if (Outputs.Count == 0) errors.Add("書式・出力: 出力先が1つもありません");
        foreach (var o in Outputs)
        {
            if (string.IsNullOrWhiteSpace(o.Name) || string.IsNullOrWhiteSpace(o.File)) errors.Add("書式・出力: 出力先の名前とファイル名は必須です");
            if (o.MaxLength is <= 0 || o.TotalMaxLength is <= 0) errors.Add($"書式・出力: {o.Name} の文字数は 1 以上にしてください");        }
        foreach (var dup in Outputs.GroupBy(o => o.File.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            errors.Add($"書式・出力: ファイル名「{dup.Key}」が重複しています");
        if (!ItemFormat.Contains("{title}")) errors.Add("書式・出力: 1素材1行の書式に {title} がありません");

        // YMM4 のフォルダは空欄（自動検出）でもよい。指定したときだけ確かめる
        if (!string.IsNullOrWhiteSpace(Ymm4Directory) && !Ymm4Locator.IsYmm4Directory(Ymm4Directory.Trim()))
            errors.Add("フォルダ: 指定した YMM4 のフォルダに YukkuriMovieMaker.exe がありません（空欄なら自動で探します）");
        return errors;
    }

    /// <summary>編集内容を CreditConfig にする（扱わない項目は元の値のまま）</summary>
    public CreditConfig ToConfig()
    {
        var c = Clone(original);
        c.SelfAuthors = Names(SelfAuthorsText).ToList();
        c.DefaultSelfLabel = DefaultSelfLabel.Trim();
        c.RequireIdOrAuthor = RequireIdOrAuthor;
        c.IncludeApplication = IncludeApplication;
        c.AlwaysUsedTimelines = Names(AlwaysUsedTimelinesText).ToList();
        c.DefaultDisplay = Mode(DefaultDisplay) ?? DisplayMode.Individual;

        c.CategoryOrder = Categories.Select(x => x.Name.Trim()).ToList();
        c.HiddenCategories = Categories.Where(x => !x.ShowInCredit).Select(x => x.Name.Trim()).ToList();
        c.SelfLabels = Categories.Where(x => !string.IsNullOrWhiteSpace(x.SelfLabel)).ToDictionary(x => x.Name.Trim(), x => x.SelfLabel.Trim());

        // 一覧に並べただけの作者（ルール未登録）は、何か変えたときだけルールとして保存する
        c.Sources = Sources.Where(s => !s.IsDetected || s.IsChanged).Select(s => s.ToRule()).ToList();
        c.Works = Works.Where(w => w.Id.Trim().Length > 0).ToDictionary(w => w.Id.Trim(), w => new WorkInfo
        {
            Title = Blank(w.Title),
            Author = Blank(w.Author),
            Category = Blank(w.Category),
        });
        c.Pinned = Pinned.Select(p => new PinnedItem
        {
            ProjectPattern = Blank(p.ProjectPattern),
            Category = p.Category.Trim(),
            Title = p.Title.Trim(),
            Author = Blank(p.Author),
            ContentIds = Words(p.IdsText).ToList(),
        }).ToList();
        c.ExcludeRules = ExcludeRules.Select(r => new MaterialMatch
        {
            NamePattern = Blank(r.NamePattern),
            PathPattern = Blank(r.PathPattern),
            Category = Blank(r.Category),
            Author = Blank(r.Author),
            HasContentId = r.HasContentId switch { "あり" => true, "なし" => false, _ => null },
        }).ToList();

        c.Format = new FormatSettings
        {
            Header = Header,
            CategoryHeader = CategoryHeader,
            Bullet = Bullet,
            Item = ItemFormat,
            Summary = SummaryFormat,
            GroupHeader = GroupHeader,
            GroupBullet = GroupBullet,
            GroupItem = GroupItem,
            AuthorUrl = AuthorUrlFormat,
            AuthorUrlLines = AuthorUrlLinesFormat.Replace("\r\n", "\n"),
        };
        c.Outputs = Outputs.Select(o => new OutputProfile
        {
            Name = o.Name.Trim(),
            File = o.File.Trim(),
            MaxLength = o.MaxLength,
            TotalMaxLength = o.TotalMaxLength,
            AuthorPrefix = o.AuthorPrefix,
            CountAsHtml = o.CountAsHtml,
        }).ToList();

        c.Ymm4Directory = Ymm4Directory.Trim();
        c.TachieRoots = TachieRoots.Select(p => p.Path.Trim()).Where(p => p.Length > 0).ToList();
        c.ExcludePaths = ExcludePaths.Select(p => p.Path.Trim()).Where(p => p.Length > 0).ToList();
        return c;
    }

    static CreditConfig Clone(CreditConfig c) =>
        JsonSerializer.Deserialize<CreditConfig>(JsonSerializer.Serialize(c, CreditConfig.JsonOptions), CreditConfig.JsonOptions)!;

    internal static string Key(DisplayMode m) => DisplayOptions.First(o => o.Mode == m).Key;
    internal static DisplayMode? Mode(string key) => SourceDisplayOptions.FirstOrDefault(o => o.Key == key)?.Mode;

    /// <summary>"画像: grouped" や "画像: 制作者名のみ" を読む</summary>
    internal static (string Category, DisplayMode Mode)? ParseCategoryDisplay(string line)
    {
        var parts = line.Split([':', '：', '='], 2);
        if (parts.Length != 2) return null;
        var value = parts[1].Trim();
        // 英語名・表示名・括弧の前だけ（「作品IDのみ」など）のどれでもよい
        var opt = DisplayOptions.FirstOrDefault(o => o.Key.Equals(value, StringComparison.OrdinalIgnoreCase)
                                                     || o.Label == value || o.Label.Split('（')[0] == value);
        return opt?.Mode is { } m && parts[0].Trim().Length > 0 ? (parts[0].Trim(), m) : null;
    }

    /// <summary>名前の一覧（読点・カンマ・改行区切り。"BEIZ images" のように空白を含む名前があるので空白では区切らない）</summary>
    internal static IEnumerable<string> Names(string? text) =>
        (text ?? "").Split([',', '、', '，', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>作品IDの一覧（読点・カンマ・空白・改行区切り）</summary>
    internal static IEnumerable<string> Words(string? text) =>
        (text ?? "").Split([',', '、', '，', ' ', '　', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>改行区切り（正規表現など空白を含むもの）</summary>
    internal static IEnumerable<string> Lines(string? text) =>
        (text ?? "").Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

public sealed class CategorySetting(string name, bool showInCredit, string selfLabel) : ObservableObject
{
    string name = name, selfLabel = selfLabel;
    bool showInCredit = showInCredit;
    public string Name { get => name; set => Set(ref name, value); }
    /// <summary>概要欄に出す（false = hiddenCategories）</summary>
    public bool ShowInCredit { get => showInCredit; set => Set(ref showInCredit, value); }
    /// <summary>この分類の自作素材の表記（空なら一般設定の既定）</summary>
    public string SelfLabel { get => selfLabel; set => Set(ref selfLabel, value); }
}

public sealed class SourceSetting : ObservableObject
{
    string name = "", aliasesText = "", domainsText = "", namePatternsText = "", titleStripText = "", display = "default",
        displayByCategoryText = "", summaryTitle = "", category = "", defaultContentId = "", url = "";
    bool allowShorten = true;

    public string Name { get => name; set { if (Set(ref name, value)) OnPropertyChanged(nameof(Summary)); } }
    public string AliasesText { get => aliasesText; set => Set(ref aliasesText, value); }
    public string DomainsText { get => domainsText; set { if (Set(ref domainsText, value)) OnPropertyChanged(nameof(Summary)); } }
    public string NamePatternsText { get => namePatternsText; set => Set(ref namePatternsText, value); }
    public string TitleStripText { get => titleStripText; set => Set(ref titleStripText, value); }
    public string Display { get => display; set { if (Set(ref display, value)) OnPropertyChanged(nameof(Summary)); } }
    public string DisplayByCategoryText { get => displayByCategoryText; set => Set(ref displayByCategoryText, value); }
    public string SummaryTitle { get => summaryTitle; set => Set(ref summaryTitle, value); }
    public string Category { get => category; set => Set(ref category, value); }
    public string DefaultContentId { get => defaultContentId; set => Set(ref defaultContentId, value); }
    /// <summary>クレジットに出す配布元の URL（表記方式「制作者［URL］」「制作者＋URL」）</summary>
    public string Url { get => url; set => Set(ref url, value); }

    string note = "";
    /// <summary>自由に書けるメモ（利用規約など）。クレジット文には出さない</summary>
    public string Note { get => note; set => Set(ref note, value); }

    IReadOnlyList<string> eagleNotes = [];
    /// <summary>この作者の素材の Eagle のメモ（読み取り専用。保存しない）</summary>
    public IReadOnlyList<string> EagleNotes
    {
        get => eagleNotes;
        set { if (Set(ref eagleNotes, value)) OnPropertyChanged(nameof(HasEagleNotes)); }
    }
    public bool HasEagleNotes => EagleNotes.Count > 0;

    /// <summary>Eagle のメモをこのルールのメモの末尾に追加する（押したときだけ。同じ内容が入っていれば何もしない）</summary>
    public void AppendNote(string text)
    {
        text = text.Trim();
        if (text.Length == 0 || Note.Contains(text, StringComparison.Ordinal)) return;
        Note = Note.Trim().Length == 0 ? text : Note.TrimEnd() + "\n" + text;
    }

    public ICommand AppendNoteCommand => appendNoteCommand ??= new RelayCommand(p => { if (p is string t) AppendNote(t); });
    ICommand? appendNoteCommand;
    public bool AllowShorten { get => allowShorten; set { if (Set(ref allowShorten, value)) OnPropertyChanged(nameof(Summary)); } }

    /// <summary>
    /// ルールに登録されていない、今のプロジェクトの作者（エクスプローラーから使った素材など）。
    /// 何か変えたときだけルールとして保存する
    /// </summary>
    public bool IsDetected { get; private init; }
    string? detectedSnapshot;

    public static SourceSetting Detected(string author)
    {
        var s = new SourceSetting { Name = author, IsDetected = true };
        s.detectedSnapshot = s.RuleJson();
        // 変えたら一覧の「未登録」表示を消す
        s.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Summary) or nameof(IsChanged)) return;
            s.OnPropertyChanged(nameof(IsChanged));
            s.OnPropertyChanged(nameof(Summary));
        };
        return s;
    }

    /// <summary>一覧に並べてから何か変えたか（ルール未登録の作者のみ意味を持つ）</summary>
    public bool IsChanged => detectedSnapshot is null || RuleJson() != detectedSnapshot;

    string RuleJson() => System.Text.Json.JsonSerializer.Serialize(ToRule(), CreditConfig.JsonOptions);

    public SourceSetting()
    {
        // 折り畳んだ「詳細設定」の見出しに、入力済みの項目を出す
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(DisplayByCategoryText) or nameof(DomainsText) or nameof(AliasesText)
                or nameof(NamePatternsText) or nameof(TitleStripText))
                OnPropertyChanged(nameof(DetailSummary));
        };
    }

    /// <summary>「詳細設定」に入力済みの項目（折り畳んでいても分かるように）</summary>
    public string DetailSummary
    {
        get
        {
            var filled = new[]
            {
                (DisplayByCategoryText, "分類ごとの表記方式"), (DomainsText, "ドメイン"), (AliasesText, "別名"),
                (NamePatternsText, "名前のパターン"), (TitleStripText, "作品名から取り除く文字"),
            }.Where(x => !string.IsNullOrWhiteSpace(x.Item1)).Select(x => x.Item2).ToList();
            return filled.Count == 0 ? "未入力（入力しなくても動きます）" : "入力あり: " + string.Join("・", filled);
        }
    }

    /// <summary>一覧に出す要約（表記方式・ドメイン）</summary>
    public string Summary =>
        string.Join("・", new[]
        {
            IsDetected && !IsChanged ? "このプロジェクトで使用（未登録）" : null,
            SettingsViewModel.SourceDisplayOptions.FirstOrDefault(o => o.Key == Display)?.Label.Split('（')[0],
            AllowShorten ? null : "短縮しない",
            SettingsViewModel.Names(DomainsText).FirstOrDefault(),
        }.Where(x => !string.IsNullOrEmpty(x)));

    public static SourceSetting From(SourceRule r) => new()
    {
        Name = r.Name,
        AliasesText = string.Join("、", r.Aliases),
        DomainsText = string.Join("、", r.Domains),
        NamePatternsText = string.Join("\n", r.NamePatterns),
        TitleStripText = string.Join("\n", r.TitleStrip),
        Display = r.Display is { } m ? SettingsViewModel.Key(m) : "default",
        DisplayByCategoryText = string.Join("\n", r.DisplayByCategory.Select(kv => $"{kv.Key}: {SettingsViewModel.Key(kv.Value)}")),
        SummaryTitle = r.SummaryTitle ?? "",
        Category = r.Category ?? "",
        DefaultContentId = r.DefaultContentId ?? "",
        AllowShorten = r.AllowShorten,
        Url = r.Url ?? "",
        Note = r.Note ?? "",
    };

    public SourceRule ToRule() => new()
    {
        Name = Name.Trim(),
        Aliases = SettingsViewModel.Names(AliasesText).ToList(),
        Domains = SettingsViewModel.Names(DomainsText).ToList(),
        NamePatterns = SettingsViewModel.Lines(NamePatternsText).ToList(),
        TitleStrip = SettingsViewModel.Lines(TitleStripText).ToList(),
        Display = SettingsViewModel.Mode(Display),
        DisplayByCategory = SettingsViewModel.Lines(DisplayByCategoryText)
            .Select(SettingsViewModel.ParseCategoryDisplay).Where(x => x is not null).Select(x => x!.Value)
            .GroupBy(x => x.Category).ToDictionary(g => g.Key, g => g.Last().Mode),
        SummaryTitle = string.IsNullOrWhiteSpace(SummaryTitle) ? null : SummaryTitle.Trim(),
        Category = string.IsNullOrWhiteSpace(Category) ? null : Category.Trim(),
        DefaultContentId = string.IsNullOrWhiteSpace(DefaultContentId) ? null : DefaultContentId.Trim(),
        AllowShorten = AllowShorten,
        Url = string.IsNullOrWhiteSpace(Url) ? null : Url.Trim(),
        Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim().Replace("\r\n", "\n"),
    };
}

public sealed class WorkSetting
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public string Category { get; set; } = "";
}

public sealed class PinnedSetting
{
    public string ProjectPattern { get; set; } = "";
    public string Category { get; set; } = "";
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public string IdsText { get; set; } = "";
}

public sealed class ExcludeRuleSetting
{
    public string NamePattern { get; set; } = "";
    public string PathPattern { get; set; } = "";
    public string Category { get; set; } = "";
    public string Author { get; set; } = "";
    public string HasContentId { get; set; } = "問わない";
    public bool IsEmpty => NamePattern.Trim().Length == 0 && PathPattern.Trim().Length == 0 && Category.Trim().Length == 0
                           && Author.Trim().Length == 0 && HasContentId == "問わない";
}

public sealed class OutputSetting : ObservableObject
{
    string name = "", file = "", authorPrefix = "@";
    int? maxLength, totalMaxLength;
    bool countAsHtml;
    public string Name { get => name; set => Set(ref name, value); }
    public string File { get => file; set => Set(ref file, value); }
    /// <summary>クレジット文だけの目安（超えたら短縮）</summary>
    public int? MaxLength { get => maxLength; set => Set(ref maxLength, value); }
    /// <summary>概要欄の上限（共通記入欄＋クレジット文）</summary>
    public int? TotalMaxLength { get => totalMaxLength; set => Set(ref totalMaxLength, value); }
    /// <summary>作者名の前の記号（YouTube は全角 ＠）</summary>
    public string AuthorPrefix { get => authorPrefix; set => Set(ref authorPrefix, value); }
    /// <summary>HTML に変換した後の文字数で数える（ニコニコ: 改行 → &lt;br&gt;、&amp; → &amp;amp; など）</summary>
    public bool CountAsHtml { get => countAsHtml; set => Set(ref countAsHtml, value); }
}

public sealed class PathSetting(string path) : ObservableObject
{
    string path = path;
    public string Path { get => path; set => Set(ref path, value); }
}
