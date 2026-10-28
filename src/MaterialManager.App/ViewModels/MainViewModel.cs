using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MaterialDesignThemes.Wpf;
using MaterialManager.Core;
using Microsoft.Win32;

namespace MaterialManager.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    static readonly HashSet<string> ThumbnailExt = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".tif", ".tiff"];

    /// <summary>合成音声ソフトの候補（キャラクタータブの入力補助。一覧にないものも入力できる）</summary>
    public static IReadOnlyList<string> VoiceEngines { get; } =
        ["A.I.VOICE", "A.I.VOICE2", "CeVIO AI", "CeVIO CS7", "VoiSona Talk", "VOICEVOX", "COEIROINK", "VOICEPEAK", "SHAREVOX", "AivisSpeech", "Synthesizer V"];

    readonly ConfigStore store = new(ConfigPathFromArgs() ?? ConfigStore.DefaultConfigPath);
    readonly DispatcherTimer commonTextTimer;
    CreditConfig config = new();
    PipelineResult? last;
    int loadVersion;

    /// <summary>この読み込み中に編集した行。状態が変わってフィルターに外れても、見失わないよう表示し続ける</summary>
    readonly HashSet<string> touched = new(StringComparer.OrdinalIgnoreCase);

    public MainViewModel()
    {
        RowsView = CollectionViewSource.GetDefaultView(Rows);
        RowsView.Filter = o => o is MaterialRow r && Filter(r);
        // 既定はクレジット文と同じ並び（列見出しで並べ替えても「並びをリセット」で戻せる）
        RowsView.SortDescriptions.Add(CreditSort);

        OpenCommand = new RelayCommand(OpenDialog, () => !IsBusy);
        OpenRecentCommand = new RelayCommand(p => { if (p is string path) _ = LoadAsync(path, rescan: true); });
        ReloadCommand = new RelayCommand(() => _ = LoadAsync(ProjectPath!, rescan: true), () => ProjectPath is not null && !IsBusy);
        OpenConfigCommand = new RelayCommand(() => Shell(store.ConfigPath));
        OpenLinkCommand = new RelayCommand(p => { if (p is LinkItem l) OpenLink(l); });
        CopyCommand = new RelayCommand(p => { if (p is string s) { Clipboard.SetText(s); Notify("クリップボードにコピーしました"); } });
        ToggleIncludeCommand = new RelayCommand(p => { if (p is MaterialRow r) ToggleInclude(r); });
        SaveEditCommand = new RelayCommand(SaveEdit, () => Selected is not null && !IsBusy);
        ClearEditCommand = new RelayCommand(ClearEdit, () => Selected?.HasEdit == true && !IsBusy);
        ShowAllCategoriesCommand = new RelayCommand(() => SetAllCategories(true));
        AddTimestampCommand = new RelayCommand(AddTimestamp);
        RemoveTimestampCommand = new RelayCommand(p => { if (p is TimestampRow r && TimestampRows.Remove(r)) OnTimestampsChanged(); });
        MoveUpCommand = new RelayCommand(p => { if (p is MaterialRow r) MoveRow(r, -1); });
        MoveDownCommand = new RelayCommand(p => { if (p is MaterialRow r) MoveRow(r, 1); });
        ResetOrderCommand = new RelayCommand(ResetOrder, () => HasManualOrder && !IsBusy);
        MoveCastUpCommand = new RelayCommand(p => { if (p is CastRow r) MoveCast(r, -1); });
        MoveCastDownCommand = new RelayCommand(p => { if (p is CastRow r) MoveCast(r, 1); });
        ResetCastOrderCommand = new RelayCommand(ResetCastOrder, () => HasManualCastOrder && !IsBusy);

        // 共通記入欄は入力が止まってから保存・再計算する
        commonTextTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        commonTextTimer.Tick += (_, _) => { commonTextTimer.Stop(); SaveCommonText(); };

        try
        {
            if (store.EnsureCreated())
            {
                IsFirstRun = true;
                Status = $"設定ファイルを作成しました: {store.ConfigPath}";
            }
            config = store.Load();
            foreach (var r in store.Edits.RecentProjects) RecentProjects.Add(r);
        }
        catch (Exception ex)
        {
            Status = "設定ファイルを読めません: " + ex.Message;
        }
    }

    // ---- コマンド
    public ICommand OpenCommand { get; }
    public ICommand OpenRecentCommand { get; }
    public ICommand ReloadCommand { get; }
    public ICommand OpenConfigCommand { get; }
    public ICommand OpenLinkCommand { get; }
    public ICommand CopyCommand { get; }
    public ICommand ToggleIncludeCommand { get; }
    public ICommand SaveEditCommand { get; }
    public ICommand ClearEditCommand { get; }
    public ICommand ShowAllCategoriesCommand { get; }

    // ---- 状態
    public ObservableCollection<string> RecentProjects { get; } = [];
    public ObservableCollection<MaterialRow> Rows { get; } = [];
    public ICollectionView RowsView { get; }
    public ObservableCollection<CategoryFilterItem> CategoryFilters { get; } = [];
    /// <summary>分類の入力候補（一覧の分類列・上書き欄）</summary>
    public ObservableCollection<string> CategoryNames { get; } = [];
    public ObservableCollection<CastRow> CastRows { get; } = [];
    public ObservableCollection<CreditTab> CreditTabs { get; } = [];
    public ObservableCollection<LinkItem> SelectedLinks { get; } = [];

    /// <summary>一時的な結果の通知（コピー・保存など）</summary>
    public SnackbarMessageQueue Messages { get; } = new(TimeSpan.FromSeconds(2));

    void Notify(string message)
    {
        Status = message;
        Messages.Enqueue(message);
    }

    string? projectPath;
    public string? ProjectPath
    {
        get => projectPath;
        private set
        {
            Set(ref projectPath, value);
            OnPropertyChanged(nameof(WindowTitle));
            OnPropertyChanged(nameof(ProjectName));
            OnPropertyChanged(nameof(HasProject));
        }
    }
    public string? ProjectName => ProjectPath is null ? null : Path.GetFileName(ProjectPath);
    public bool HasProject => ProjectPath is not null;
    public const string AppName = "NYくれじっとめーかー for YMM4";
    public string WindowTitle => ProjectPath is null ? AppName : $"{Path.GetFileName(ProjectPath)} - {AppName}";

    bool isBusy;
    public bool IsBusy { get => isBusy; private set => Set(ref isBusy, value); }

    string status = "ymmp ファイルを開くか、ウィンドウにドロップしてください";
    public string Status { get => status; set => Set(ref status, value); }

    string sceneSummary = "";
    public string SceneSummary { get => sceneSummary; private set => Set(ref sceneSummary, value); }

    string materialsTabLabel = "素材", castTabLabel = "キャラクター";
    public string MaterialsTabLabel { get => materialsTabLabel; private set => Set(ref materialsTabLabel, value); }
    public string CastTabLabel { get => castTabLabel; private set => Set(ref castTabLabel, value); }

    int castNeedsInput;
    /// <summary>合成音声ソフトが分からず入力が必要なキャラクターの数（タブの「要入力」バッジ）</summary>
    public int CastNeedsInput
    {
        get => castNeedsInput;
        private set { if (Set(ref castNeedsInput, value)) OnPropertyChanged(nameof(HasCastNeedsInput)); }
    }
    public bool HasCastNeedsInput => CastNeedsInput > 0;

    int selectedCreditTab;
    public int SelectedCreditTab { get => selectedCreditTab; set => Set(ref selectedCreditTab, value); }

    // ---- フィルタ
    bool showResolved = true, showUnresolved = true, showUnrecorded = true, showExcluded;
    public bool ShowResolved { get => showResolved; set { if (Set(ref showResolved, value)) RefreshFilter(); } }
    public bool ShowUnresolved { get => showUnresolved; set { if (Set(ref showUnresolved, value)) RefreshFilter(); } }
    public bool ShowUnrecorded { get => showUnrecorded; set { if (Set(ref showUnrecorded, value)) RefreshFilter(); } }
    public bool ShowExcluded { get => showExcluded; set { if (Set(ref showExcluded, value)) RefreshFilter(); } }

    string searchText = "";
    /// <summary>検索欄。× ボタン（MaterialDesign のクリアボタン）は null を入れるので空文字として扱う</summary>
    public string SearchText { get => searchText; set { if (Set(ref searchText, value ?? "")) RefreshFilter(); } }

    /// <summary>検索語（スペース区切りで AND）がすべて text に含まれるか。検索語が空なら常に一致</summary>
    public static bool MatchesSearch(string? query, string text) =>
        (query ?? "").Split([' ', '　'], StringSplitOptions.RemoveEmptyEntries)
            .All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));

    string resolvedLabel = "判明", unresolvedLabel = "作者不明", unrecordedLabel = "未記録", excludedLabel = "除外";
    public string ResolvedLabel { get => resolvedLabel; private set => Set(ref resolvedLabel, value); }
    public string UnresolvedLabel { get => unresolvedLabel; private set => Set(ref unresolvedLabel, value); }
    public string UnrecordedLabel { get => unrecordedLabel; private set => Set(ref unrecordedLabel, value); }
    public string ExcludedLabel { get => excludedLabel; private set => Set(ref excludedLabel, value); }

    /// <summary>フィルターを変えたら、編集中の行の「見失わない表示」も解除する</summary>
    void RefreshFilter()
    {
        touched.Clear();
        UpdateCounts();
        RowsView.Refresh();
    }

    bool IsCategoryVisible(string category) =>
        CategoryFilters.FirstOrDefault(c => c.Name == category)?.IsVisible ?? true;

    bool Filter(MaterialRow r)
    {
        if (!IsCategoryVisible(r.Category)) return false;
        if (!MatchesSearch(SearchText, r.SearchText)) return false;
        if (touched.Contains(r.UnitKey)) return true;
        return r.Status switch
        {
            ResolveStatus.Resolved => ShowResolved,
            ResolveStatus.Unresolved => ShowUnresolved,
            ResolveStatus.Unrecorded => ShowUnrecorded,
            _ => ShowExcluded,
        };
    }

    void OnCategoryFilterChanged()
    {
        store.Edits.HiddenListCategories = CategoryFilters.Where(c => !c.IsVisible).Select(c => c.Name).ToList();
        TrySaveEdits();
        RefreshFilter();
    }

    void SetAllCategories(bool visible)
    {
        foreach (var c in CategoryFilters) c.IsVisible = visible;
    }

    // ---- 選択中の素材
    MaterialRow? selected;
    public MaterialRow? Selected
    {
        get => selected;
        set
        {
            if (!Set(ref selected, value)) return;
            LoadEditFields();
            BuildLinks(value);
            OnSelectedChanged();
            _ = LoadThumbnailAsync(value);
            // 音声素材なら試聴できるようにする（別の素材を選んだら止める）
            Player.Load(value?.Primary.Source is { Kind: MaterialKind.File } src ? src.Key : null);
        }
    }
    public bool HasSelection => Selected is not null;

    /// <summary>選んだ音声素材の試聴</summary>
    public AudioPlayer Player { get; } = new();

    void OnSelectedChanged()
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(DecisionAuto));
        OnPropertyChanged(nameof(DecisionInclude));
        OnPropertyChanged(nameof(DecisionExclude));
        OnPropertyChanged(nameof(ConfigOverrideNote));
    }

    ImageSource? thumbnail;
    public ImageSource? Thumbnail { get => thumbnail; private set => Set(ref thumbnail, value); }

    // このプロジェクトでの扱い（自動 / 載せる / 載せない）
    public bool DecisionAuto { get => Selected?.Decision == ProjectDecision.Auto; set { if (value) SetDecision(Selected, ProjectDecision.Auto); } }
    public bool DecisionInclude { get => Selected?.Decision == ProjectDecision.Include; set { if (value) SetDecision(Selected, ProjectDecision.Include); } }
    public bool DecisionExclude { get => Selected?.Decision == ProjectDecision.Exclude; set { if (value) SetDecision(Selected, ProjectDecision.Exclude); } }

    // 上書き（全プロジェクト共通）。空欄は自動判定
    string editAuthor = "", editTitle = "", editCategory = "", editIds = "", editUrl = "";
    bool editExclude, editReflectUrl = true;
    public string EditAuthor { get => editAuthor; set => Set(ref editAuthor, value); }
    public string EditTitle { get => editTitle; set => Set(ref editTitle, value); }
    public string EditCategory { get => editCategory; set => Set(ref editCategory, value); }
    public string EditIds { get => editIds; set => Set(ref editIds, value); }
    public bool EditExclude { get => editExclude; set => Set(ref editExclude, value); }
    /// <summary>ダウンロード元の URL（Eagle が無い・Eagle の URL が空のときに手で入れる）</summary>
    public string EditUrl { get => editUrl; set => Set(ref editUrl, value); }
    /// <summary>保存するとき URL を配布元ルール（ダウンロード元のドメイン・クレジットに出す URL）にも入れる</summary>
    public bool EditReflectUrl { get => editReflectUrl; set => Set(ref editReflectUrl, value); }

    /// <summary>URL 欄の下の説明（今使っている URL）</summary>
    public string EditUrlHelp => Selected?.Primary.EagleUrl is { } eu
        ? "Eagle の URL: " + eu + "（入力すると、こちらより優先）"
        : "Eagle の URL がありません。配布ページの URL を入れると、配布元ルールのドメインと照合します";

    /// <summary>config.json 側に手書きの上書きがある場合の注意</summary>
    public string? ConfigOverrideNote =>
        Selected is not null && !store.Edits.Overrides.ContainsKey(Selected.OverrideKey) && config.Overrides.ContainsKey(Selected.OverrideKey)
            ? "config.json に上書きがあります（ここで保存するとそちらより優先されます）"
            : null;

    // ---- 共通記入欄
    string commonText = "";
    /// <summary>作品単体の共通記入欄（動画の説明など）。コピー時にクレジット文の前に付く</summary>
    public string CommonText
    {
        get => commonText;
        set
        {
            if (!Set(ref commonText, value)) return;
            OnPropertyChanged(nameof(CommonTextSummary));
            commonTextTimer.Stop();
            commonTextTimer.Start();
        }
    }
    public string CommonTextSummary => $"{CreditBuilder.Count(CommonText):N0} 文字";

    void SaveCommonText()
    {
        if (ProjectPath is null || last is null) return;
        store.SetCommonText(ProjectPath, CommonText);
        store.SetTimestamps(ProjectPath, TimestampsEnabled, TimestampRows.Select(r => r.ToEntry()));
        if (!TrySaveEdits()) return;
        config = store.Load();
        var result = CreditPipeline.Build(config, last.Scan, last.Materials, last.Environment);
        last = result;
        ApplyCredit(result);
    }

    /// <summary>クレジット文の前に付ける部分の内訳（共通記入欄・タイムスタンプ）</summary>
    static string PrefixDetail(CreditText t) => string.Join(" ＋ ", new[]
    {
        t.CommonText.Length > 0 ? $"共通記入欄 {t.CommonLength:N0}" : null,
        t.TimestampText.Length > 0 ? $"タイムスタンプ {t.TimestampLength:N0}" : null,
    }.Where(x => x is not null));

    // ---- タイムスタンプ（共通記入欄の下。有効にすると出力先ごとの書き方で共通記入欄の後に入れる）
    public ObservableCollection<TimestampRow> TimestampRows { get; } = [];
    public ICommand AddTimestampCommand { get; }
    public ICommand RemoveTimestampCommand { get; }

    bool timestampsEnabled;
    /// <summary>概要欄に入れる（ニコニコは「#mm:ss」、YouTube は「mm:ss」）</summary>
    public bool TimestampsEnabled
    {
        get => timestampsEnabled;
        set { if (Set(ref timestampsEnabled, value)) OnTimestampsChanged(); }
    }

    /// <summary>入力の確認（読めない時刻、YouTube のチャプターの条件）。有効なときだけ出す</summary>
    public string TimestampProblems => TimestampsEnabled ? string.Join("\n", Timestamps.Check(TimestampRows.Select(r => r.ToEntry()).ToList())) : "";
    public bool HasTimestampProblems => TimestampProblems.Length > 0;
    public string TimestampSummary => TimestampsEnabled ? $"{TimestampRows.Count(r => r.IsValid)} 件を概要欄に入れる" : "使わない";

    void LoadTimestamps(PipelineResult result)
    {
        foreach (var r in TimestampRows) r.PropertyChanged -= OnTimestampRowChanged;
        TimestampRows.Clear();
        foreach (var e in result.Timestamps) AddRow(e.Time, e.Label);
        timestampsEnabled = result.TimestampsEnabled;
        OnPropertyChanged(nameof(TimestampsEnabled));
        RaiseTimestampState();
    }

    void AddRow(string time, string label)
    {
        var row = new TimestampRow { Time = time, Label = label };
        row.PropertyChanged += OnTimestampRowChanged;
        TimestampRows.Add(row);
    }

    /// <summary>最後の行の1分後を足す</summary>
    void AddTimestamp()
    {
        var lastTime = TimestampRows.Select(r => Timestamps.Parse(r.Time)).LastOrDefault(t => t is not null) ?? TimeSpan.Zero;
        var next = lastTime + TimeSpan.FromMinutes(1);
        AddRow($"{(int)next.TotalHours}:{next.Minutes:00}:{next.Seconds:00}", $"チャプター{TimestampRows.Count + 1}");
        OnTimestampsChanged();
    }

    void OnTimestampRowChanged(object? sender, PropertyChangedEventArgs e) => OnTimestampsChanged();

    /// <summary>入力が変わったら、共通記入欄と同じく入力が止まってから保存・再計算する</summary>
    void OnTimestampsChanged()
    {
        RaiseTimestampState();
        commonTextTimer.Stop();
        commonTextTimer.Start();
    }

    void RaiseTimestampState()
    {
        OnPropertyChanged(nameof(TimestampProblems));
        OnPropertyChanged(nameof(HasTimestampProblems));
        OnPropertyChanged(nameof(TimestampSummary));
    }

    // ---- 読み込み
    void OpenDialog()
    {
        var dlg = new OpenFileDialog { Filter = "YMM4 プロジェクト (*.ymmp)|*.ymmp", Title = "ymmp を開く" };
        if (dlg.ShowDialog() == true) _ = LoadAsync(dlg.FileName, rescan: true);
    }

    /// <param name="rescan">true: ymmp と設定を読み直して一覧を並べ直す / false: 編集後の再判定（並びを保つ）</param>
    public async Task LoadAsync(string path, bool rescan)
    {
        if (!File.Exists(path)) { Status = "ファイルが見つかりません: " + path; return; }
        var version = ++loadVersion;
        IsBusy = true;
        Status = rescan ? "読み込み中…" : "更新中…";
        var keepKey = Selected?.UnitKey;
        var sameProject = string.Equals(ProjectPath, path, StringComparison.OrdinalIgnoreCase);
        try
        {
            if (commonTextTimer.IsEnabled) { commonTextTimer.Stop(); SaveCommonText(); }
            if (rescan) config = store.Load();
            var cfg = config;
            var cached = rescan || !sameProject ? null : last?.Scan;
            var result = await Task.Run(() => CreditPipeline.Run(cfg, path, cached));
            if (version != loadVersion) return;
            // 別のプロジェクトを開いたら、初回（または毎回表示の設定なら毎回）プロジェクト設定を出す
            if (rescan && !sameProject && ConfirmProject is not null
                && (!store.IsReviewed(path) || store.Edits.AlwaysShowProjectSetup))
            {
                if (ReviewProject(path, result))
                {
                    config = store.Load();
                    var updated = config;
                    result = await Task.Run(() => CreditPipeline.Run(updated, path));
                    if (version != loadVersion) return;
                }
            }

            last = result;
            ProjectPath = path;
            if (rescan || !sameProject)
            {
                touched.Clear();
                RebuildRows(result);
                Selected = keepKey is null ? null : Rows.FirstOrDefault(r => r.UnitKey == keepKey);
                commonText = result.CommonText;
                OnPropertyChanged(nameof(CommonText));
                OnPropertyChanged(nameof(CommonTextSummary));
                LoadTimestamps(result);
            }
            else
            {
                UpdateRows(result);
            }
            ApplyCast(result);
            ApplyOrder(result);
            ApplyCredit(result);
            RebuildCategoryFilters();
            UpdateCounts();
            RowsView.Refresh();
            SceneSummary = "シーン: " + string.Join(" / ", result.Scan.Timelines.Select(t => t.IsUsed ? t.Name : t.Name + "（未使用）"));

            if (rescan)
            {
                store.AddRecent(path);
                TrySaveEdits();
                RecentProjects.Clear();
                foreach (var r in store.Edits.RecentProjects) RecentProjects.Add(r);
            }
            Status = $"素材 {result.Materials.Count} 件 / クレジット {result.Lines.Count} 行"
                     + (result.Environment.Ymm4Directory is { } ymm4Dir ? $"　YMM4: {ymm4Dir}" : "（YMM4 が見つかりません。設定の「フォルダ」で指定できます）");
        }
        catch (Exception ex)
        {
            Status = "読み込みに失敗しました: " + ex.Message;
        }
        finally
        {
            if (version == loadVersion) IsBusy = false;
        }
    }

    // ---- 並び順（クレジット順・手動の並べ替え）
    static readonly SortDescription CreditSort = new(nameof(MaterialRow.CreditSortKey), ListSortDirection.Ascending);

    public ICommand MoveUpCommand { get; }
    public ICommand MoveDownCommand { get; }
    public ICommand ResetOrderCommand { get; }
    public ICommand MoveCastUpCommand { get; }
    public ICommand MoveCastDownCommand { get; }
    public ICommand ResetCastOrderCommand { get; }

    bool isCreditOrder = true;
    /// <summary>一覧がクレジット順に並んでいる（列見出しで並べ替えていない）。このときだけ ↑↓ を出す</summary>
    public bool IsCreditOrder { get => isCreditOrder; set => Set(ref isCreditOrder, value); }

    /// <summary>このプロジェクトで手動に並べ替えた（「自動の並びに戻す」を押せる）</summary>
    public bool HasManualOrder => ProjectPath is { } p && store.HasOrder(p);
    public bool HasManualCastOrder => ProjectPath is { } p && store.HasCastOrder(p);

    /// <summary>「並びをリセット」: 列見出しでの並べ替えをやめてクレジット順に戻す（手動の並びはそのまま）</summary>
    public void ResetListSort()
    {
        RowsView.SortDescriptions.Clear();
        RowsView.SortDescriptions.Add(CreditSort);
        IsCreditOrder = true;
    }

    /// <summary>クレジット順の並びと、↑↓ を押せるかを行に入れる</summary>
    void ApplyOrder(PipelineResult result)
    {
        // 分類の順（設定の並び順 → 名前順）。載らない素材も同じ分類の末尾に並べる
        var categories = Rows.Select(r => r.Category).Distinct().OrderBy(CategoryRank).ThenBy(c => c, StringComparer.Ordinal)
            .Select((c, i) => (c, i)).ToDictionary(x => x.c, x => (long)x.i);
        var positions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < result.CreditOrder.Count; i++)
            foreach (var k in result.CreditOrder[i].Keys) positions.TryAdd(k, i);
        foreach (var r in Rows)
        {
            var inCredit = positions.TryGetValue(r.UnitKey, out var pos);
            var rest = 500_000 + r.Status switch
            {
                ResolveStatus.Unresolved => 0,
                ResolveStatus.Unrecorded => 1,
                ResolveStatus.Resolved => 2,
                _ => 3,
            };
            r.CreditSortKey = categories.GetValueOrDefault(r.Category) * 1_000_000 + (inCredit ? pos : rest);
            r.CanMoveUp = inCredit && CreditOrdering.CanMove(result.CreditOrder, r.UnitKey, -1);
            r.CanMoveDown = inCredit && CreditOrdering.CanMove(result.CreditOrder, r.UnitKey, 1);
        }
        foreach (var c in CastRows)
        {
            c.CanMoveUp = CreditOrdering.CanMove(result.CastOrder, c.CharacterName, -1);
            c.CanMoveDown = CreditOrdering.CanMove(result.CastOrder, c.CharacterName, 1);
        }
        OnPropertyChanged(nameof(HasManualOrder));
        OnPropertyChanged(nameof(HasManualCastOrder));
    }

    /// <summary>↑↓: 同じ分類の中で1つ上/下へ（隣が別の制作者なら制作者のまとまりごと入れ替える）</summary>
    void MoveRow(MaterialRow row, int direction)
    {
        if (ProjectPath is not { } path || last is null || IsBusy) return;
        if (CreditOrdering.Move(last.CreditOrder, row.UnitKey, direction) is not { } order) return;
        store.SetOrder(path, order);
        touched.Add(row.UnitKey);
        SaveAndRefresh("並び順を保存しました（このプロジェクトだけ）");
    }

    void MoveCast(CastRow row, int direction)
    {
        if (ProjectPath is not { } path || last is null || IsBusy) return;
        if (CreditOrdering.Move(last.CastOrder, row.CharacterName, direction) is not { } order) return;
        store.SetCastOrder(path, order);
        SaveAndRefresh("キャストの並び順を保存しました（このプロジェクトだけ）");
    }

    /// <summary>「自動の並びに戻す」: このプロジェクトの手動の並びを消す</summary>
    void ResetOrder()
    {
        if (ProjectPath is not { } path) return;
        store.SetOrder(path, []);
        SaveAndRefresh("自動の並び（素材の多い制作者順・作品名順）に戻しました");
    }

    void ResetCastOrder()
    {
        if (ProjectPath is not { } path) return;
        store.SetCastOrder(path, []);
        SaveAndRefresh("キャストを自動の並び（ymmp の登場順）に戻しました");
    }

    // ---- 初回設定・プロジェクト設定
    /// <summary>config.json をこの起動で作った（初回起動）。ウィンドウが初回設定を出す</summary>
    public bool IsFirstRun { get; private set; }

    /// <summary>プロジェクト設定の画面を出す（ウィンドウ側で設定）。閉じ方に関わらず結果は ViewModel に入る</summary>
    public Func<ProjectSetupViewModel, bool>? ConfirmProject { get; set; }

    /// <summary>今のプロジェクトのプロジェクト設定（読み込み済みのときだけ）</summary>
    public ProjectSetupViewModel? CreateProjectSetup() => last is null || ProjectPath is null ? null : CreateProjectSetup(ProjectPath, last);

    ProjectSetupViewModel CreateProjectSetup(string path, PipelineResult result) => new(
        path, result.Scan, result.Cast, config.AlwaysUsedTimelines, store.GetProjectTimelines(path), store.Edits.AlwaysShowProjectSetup);

    /// <summary>プロジェクト設定を出して結果を保存する。含めるシーンが変わったら true（読み直しが必要）</summary>
    bool ReviewProject(string path, PipelineResult result)
    {
        var setup = CreateProjectSetup(path, result);
        var accepted = ConfirmProject!(setup);
        store.Edits.AlwaysShowProjectSetup = setup.AlwaysShow;
        store.MarkReviewed(path);
        var changed = accepted && !setup.SelectedTimelines.SequenceEqual(store.GetProjectTimelines(path));
        if (changed) store.SetProjectTimelines(path, setup.SelectedTimelines);
        TrySaveEdits();
        return changed;
    }

    /// <summary>アプリバーの「プロジェクト設定」。シーンを変えたら読み直す</summary>
    public async Task OpenProjectSetupAsync()
    {
        if (ProjectPath is not { } path || last is not { } result || ConfirmProject is null) return;
        if (ReviewProject(path, result)) await LoadAsync(path, rescan: true);
    }

    IEnumerable<(string Key, List<ResolvedMaterial> Members)> Units(PipelineResult result) =>
        result.Materials.GroupBy(m => m.UnitKey, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.ToList()));

    MaterialRow NewRow(string projectPath, List<ResolvedMaterial> members)
    {
        var key = members[0].OverrideKey;
        return new MaterialRow(members, store.GetDecision(projectPath, key), store.Edits.Overrides.ContainsKey(key),
            config.HiddenCategories.Contains(members[0].Category), OnRowEdited);
    }

    void RebuildRows(PipelineResult result)
    {
        Rows.Clear();
        var path = result.Scan.ProjectPath;
        // 要対応（作者不明・未記録）を先頭に、あとは分類順・作者順
        foreach (var r in Units(result).Select(u => NewRow(path, u.Members))
                     .OrderBy(r => r.Status switch
                     {
                         ResolveStatus.Unresolved => 0,
                         ResolveStatus.Unrecorded => 1,
                         ResolveStatus.Resolved => 2,
                         _ => 3,
                     })
                     .ThenBy(r => CategoryRank(r.Category))
                     .ThenBy(r => r.Author, StringComparer.Ordinal)
                     .ThenBy(r => r.Title, StringComparer.Ordinal))
            Rows.Add(r);
    }

    /// <summary>編集後の再判定。並び順とスクロール位置を保つため、既存の行の中身だけ差し替える</summary>
    void UpdateRows(PipelineResult result)
    {
        var path = result.Scan.ProjectPath;
        var byKey = Rows.ToDictionary(r => r.UnitKey, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, members) in Units(result))
        {
            seen.Add(key);
            var ok = members[0].OverrideKey;
            if (byKey.TryGetValue(key, out var row))
                row.Update(members, store.GetDecision(path, ok), store.Edits.Overrides.ContainsKey(ok), config.HiddenCategories.Contains(members[0].Category));
            else
                Rows.Add(NewRow(path, members));
        }
        foreach (var gone in Rows.Where(r => !seen.Contains(r.UnitKey)).ToList()) Rows.Remove(gone);
        if (Selected is not null)
        {
            LoadEditFields();
            BuildLinks(Selected);
            OnSelectedChanged();
        }
    }

    int CategoryRank(string c) => config.CategoryOrder.IndexOf(c) is var i && i >= 0 ? i : int.MaxValue;

    void RebuildCategoryFilters()
    {
        var hidden = store.Edits.HiddenListCategories ?? config.HiddenCategories;
        var names = Rows.Select(r => r.Category).Distinct().OrderBy(CategoryRank).ThenBy(c => c).ToList();
        if (!names.SequenceEqual(CategoryFilters.Select(c => c.Name)))
        {
            CategoryFilters.Clear();
            foreach (var n in names) CategoryFilters.Add(new CategoryFilterItem(n, !hidden.Contains(n), OnCategoryFilterChanged));
        }
        foreach (var f in CategoryFilters) f.Count = Rows.Count(r => r.Category == f.Name);

        CategoryNames.Clear();
        foreach (var n in names.Union(config.CategoryOrder).Distinct()) CategoryNames.Add(n);
    }

    void UpdateCounts()
    {
        var visible = Rows.Where(r => IsCategoryVisible(r.Category)).ToList();
        int Count(ResolveStatus s) => visible.Count(r => r.Status == s);
        ResolvedLabel = $"判明 {Count(ResolveStatus.Resolved)}";
        UnresolvedLabel = $"作者不明 {Count(ResolveStatus.Unresolved)}";
        UnrecordedLabel = $"未記録 {Count(ResolveStatus.Unrecorded)}";
        ExcludedLabel = $"除外 {Count(ResolveStatus.Excluded)}";
        MaterialsTabLabel = $"素材 {Rows.Count(r => r.IsIncluded)} / {Rows.Count}";
    }

    void ApplyCast(PipelineResult result)
    {
        var byName = CastRows.ToDictionary(c => c.CharacterName);
        if (result.Cast.Select(c => c.Member.CharacterName).SequenceEqual(CastRows.Select(c => c.CharacterName)))
        {
            foreach (var e in result.Cast) byName[e.Member.CharacterName].Update(e);
        }
        else
        {
            CastRows.Clear();
            foreach (var e in result.Cast) CastRows.Add(new CastRow(e, OnCastEdited));
        }
        CastNeedsInput = result.Cast.Count(c => c.NeedsInput);
        CastTabLabel = $"キャラクター {result.Cast.Count}";
    }

    void ApplyCredit(PipelineResult result)
    {
        var keep = SelectedCreditTab;
        CreditTabs.Clear();
        foreach (var t in result.Texts)
        {
            var max = t.Profile.MaxLength;
            var total = t.Profile.TotalMaxLength;
            var hasCommon = t.Prefix.Length > 0;
            var credit = $"クレジット {t.Length:N0}{(max is { } m ? " / " + m.ToString("N0") : "")}";
            CreditTabs.Add(new CreditTab
            {
                IsCredit = true,
                Name = t.Profile.Name,
                Text = t.Text,
                CopyText = t.Combined,
                HasCommon = hasCommon,
                Summary = $"{t.TotalLength:N0}{(total is { } tm ? " / " + tm.ToString("N0") : "")} 文字",
                Detail = (hasCommon ? PrefixDetail(t) + $" ＋ 区切り {t.SeparatorLength} ＋ {credit}" : credit)
                         + (t.Shortened.Count > 0 ? "　自動短縮: " + string.Join("、", t.Shortened) : ""),
                MeterLength = total is null ? t.Length : t.TotalLength,
                MeterMax = total ?? max,
            });
        }
        var idCount = result.IdList.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        CreditTabs.Add(new CreditTab
        {
            Name = "親作品ID",
            Text = result.IdList,
            CopyText = result.IdList,
            Summary = $"{idCount} 件",
            Detail = "スペース区切り。載せない素材の ID は含みません",
            IsMono = true,
        });
        SelectedCreditTab = Math.Clamp(keep, 0, CreditTabs.Count - 1);
    }

    // ---- 設定画面
    public string ConfigPath => store.ConfigPath;

    /// <summary>設定画面用。edits.json を重ねていない config.json そのものを編集する</summary>
    public SettingsViewModel CreateSettings() => new(
        store.LoadRaw(),
        Rows.Select(r => r.Category),
        // クレジットに載る素材の作者（配布元ルールが無い作者も設定画面に並べる）
        Rows.Where(r => r.Status is ResolveStatus.Resolved or ResolveStatus.Unresolved).Select(r => r.Author!).Where(a => a is not null),
        EagleNotesByAuthor());

    /// <summary>
    /// 今のプロジェクトの素材の Eagle のメモを作者ごとに（設定画面の配布元ルールに読み取り専用で出す）。
    /// Eagle の内容は写さず、開くたびに読み直す
    /// </summary>
    Dictionary<string, IReadOnlyList<string>> EagleNotesByAuthor() =>
        Rows.SelectMany(r => r.Members)
            .Where(m => m.Author is not null && !string.IsNullOrWhiteSpace(m.EagleNote))
            .GroupBy(m => m.Author!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(m => m.EagleNote!.Trim()).Distinct().ToList(), StringComparer.OrdinalIgnoreCase);

    /// <summary>設定画面の内容を config.json に保存し、読み直す（シーンの扱いが変わることがあるので ymmp も読み直す）</summary>
    public async Task ApplySettingsAsync(SettingsViewModel settings)
    {
        var first = !File.Exists(store.OriginalConfigPath);
        try
        {
            store.SaveConfig(settings.ToConfig());
        }
        catch (Exception ex)
        {
            Notify("設定を保存できませんでした: " + ex.Message);
            return;
        }
        config = store.Load();
        if (ProjectPath is not null) await LoadAsync(ProjectPath, rescan: true);
        Notify(first ? "設定を保存しました（元のコメント付きの設定は config.original.json に残しています）" : "設定を保存しました");
    }

    // ---- 編集
    /// <summary>一覧のチェック: 載る → このプロジェクトで載せない / 載らない → 載せる</summary>
    void ToggleInclude(MaterialRow row)
    {
        if (!row.CanToggle) return;
        touched.Add(row.UnitKey);
        SetDecision(row, row.IsIncluded ? ProjectDecision.Exclude : ProjectDecision.Include);
    }

    /// <summary>一覧で分類・作品名・作者を直接編集した（全プロジェクト共通の上書き。空欄で自動判定に戻す）</summary>
    void OnRowEdited(MaterialRow row, RowField field, string value)
    {
        var current = store.Edits.Overrides.GetValueOrDefault(row.OverrideKey);
        var ov = new MaterialOverride
        {
            Author = current?.Author,
            Title = current?.Title,
            Category = current?.Category,
            ContentIds = current?.ContentIds,
            Exclude = current?.Exclude,
        };
        switch (field)
        {
            case RowField.Category: ov.Category = Blank(value); break;
            case RowField.Title: ov.Title = Blank(value); break;
            case RowField.Author: ov.Author = Blank(value); break;
        }
        store.SetOverride(row.OverrideKey, ov);
        touched.Add(row.UnitKey);
        // 一覧の編集確定中に一覧を更新すると例外になるので、確定処理が終わってから反映する
        Application.Current.Dispatcher.BeginInvoke(() => SaveAndRefresh(Blank(value) is null ? "自動判定に戻しました" : "上書きを保存しました"),
            DispatcherPriority.Background);
    }

    void OnCastEdited(CastRow row, Action<CastOverride> change)
    {
        var current = store.Edits.Cast.GetValueOrDefault(row.CharacterName);
        var ov = new CastOverride
        {
            Engine = current?.Engine,
            VoiceName = current?.VoiceName,
            Exclude = current?.Exclude,
            CreditText = current?.CreditText,
            ContentIds = current?.ContentIds,
        };
        change(ov);
        store.SetCast(row.CharacterName, ov);
        Application.Current.Dispatcher.BeginInvoke(() => SaveAndRefresh("キャラクターの設定を保存しました"), DispatcherPriority.Background);
    }

    void LoadEditFields()
    {
        var ov = Selected is null ? null : store.Edits.Overrides.GetValueOrDefault(Selected.OverrideKey);
        EditAuthor = ov?.Author ?? "";
        EditTitle = ov?.Title ?? "";
        EditCategory = ov?.Category ?? "";
        EditIds = ov?.ContentIds is { } ids ? string.Join(" ", ids) : "";
        EditExclude = ov?.Exclude == true;
        EditUrl = ov?.Url ?? "";
        OnPropertyChanged(nameof(EditUrlHelp));
    }

    void SaveEdit()
    {
        if (Selected is null) return;
        var ids = EditIds.Split([' ', '　', ',', '、'], StringSplitOptions.RemoveEmptyEntries).ToList();
        var invalid = ids.Where(i => !ContentIds.IsContentId(i)).ToList();
        if (invalid.Count > 0)
        {
            Notify("作品ID の形式が違います（sm/nc/im/td + 数字）: " + string.Join(" ", invalid));
            return;
        }
        var url = Blank(EditUrl);
        if (url is not null && CreditBuilder.SiteUrl(url) is null)
        {
            Notify("URL は http:// か https:// から始めてください: " + url);
            return;
        }
        store.SetOverride(Selected.OverrideKey, new MaterialOverride
        {
            Author = Blank(EditAuthor),
            Title = Blank(EditTitle),
            Category = Blank(EditCategory),
            ContentIds = ids.Count > 0 ? ids : null,
            Exclude = EditExclude ? true : null,
            Url = url,
        });
        touched.Add(Selected.UnitKey);
        var reflected = url is not null && EditReflectUrl ? ReflectUrlToRule(Blank(EditAuthor) ?? Selected.Author, url) : null;
        SaveAndRefresh(reflected is null ? "上書きを保存しました" : "上書きを保存しました。" + reflected);
    }

    /// <summary>URL を配布元ルールに入れて config.json に保存する。結果の説明を返す（反映しなかったら理由）</summary>
    string ReflectUrlToRule(string? author, string url)
    {
        if (author is null) return "作者が分からないため、配布元ルールには反映していません（作者も入力してください）";
        try
        {
            var raw = store.LoadRaw();
            if (SourceUrlReflector.Reflect(raw, author, url) is not { } r) return "";
            store.SaveConfig(raw);
            var parts = new List<string>();
            if (r.CreatedRule) parts.Add($"配布元ルール「{author}」を作成");
            if (r.AddedDomain is { } d) parts.Add($"ドメイン {d} を追加");
            if (r.SetUrl) parts.Add($"クレジットに出す URL を {r.Rule.Url} に設定");
            if (r.SkippedSharedHost) parts.Add("多くの作者が使うサイトのためドメインは追加していません");
            return parts.Count == 0 ? "配布元ルールは変更ありません" : string.Join("、", parts) + "しました";
        }
        catch (Exception ex)
        {
            return "配布元ルールに反映できませんでした: " + ex.Message;
        }
    }

    void ClearEdit()
    {
        if (Selected is null) return;
        store.SetOverride(Selected.OverrideKey, null);
        touched.Add(Selected.UnitKey);
        SaveAndRefresh("上書きを解除しました");
    }

    void SetDecision(MaterialRow? row, ProjectDecision decision)
    {
        if (row is null || ProjectPath is null || row.Decision == decision) return;
        store.SetDecision(ProjectPath, row.OverrideKey, decision);
        touched.Add(row.UnitKey);
        SaveAndRefresh(decision switch
        {
            ProjectDecision.Include => $"「{row.Title}」をこのプロジェクトで載せるようにしました",
            ProjectDecision.Exclude => $"「{row.Title}」をこのプロジェクトで載せないようにしました",
            _ => "自動判定に戻しました",
        });
    }

    async void SaveAndRefresh(string message)
    {
        if (!TrySaveEdits() || ProjectPath is null) return;
        try
        {
            config = store.Load();
            await LoadAsync(ProjectPath, rescan: false);
            Notify(message);
        }
        catch (Exception ex)
        {
            Notify("更新に失敗しました: " + ex.Message);
        }
    }

    bool TrySaveEdits()
    {
        try
        {
            store.SaveEdits();
            return true;
        }
        catch (Exception ex)
        {
            Notify("保存に失敗しました: " + ex.Message);
            return false;
        }
    }

    /// <summary>"--config 設定.json" で設定ファイルの場所を変えられる（既定は %APPDATA%\YMM4MaterialManager）</summary>
    static string? ConfigPathFromArgs()
    {
        var args = Environment.GetCommandLineArgs();
        var i = Array.IndexOf(args, "--config");
        return i >= 0 && i + 1 < args.Length ? Path.GetFullPath(args[i + 1]) : null;
    }

    static string? Blank(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // ---- 外部連携
    static readonly Dictionary<string, string> SiteNames = new()
    {
        ["sm"] = "ニコニコ動画",
        ["nc"] = "ニコニ・コモンズ",
        ["im"] = "ニコニコ静画",
        ["td"] = "ニコニ立体",
    };

    /// <summary>選択中の素材の「確認・リンク」を作る（配布ページ → ダウンロード元 → Eagle → フォルダ）</summary>
    void BuildLinks(MaterialRow? row)
    {
        SelectedLinks.Clear();
        if (row is null) return;
        foreach (var id in row.IdList)
        {
            if (ContentIds.Url(id) is not { } url) continue;
            SelectedLinks.Add(new LinkItem
            {
                Icon = PackIconKind.Earth,
                Text = $"{id} の配布ページ",
                Guide = $"{SiteNames.GetValueOrDefault(id[..2], "配布サイト")}で作者と利用規約を確認",
                Kind = LinkKind.Web,
                Target = url,
            });
        }
        if (row.EagleUrl is { } eagleUrl && Uri.TryCreate(eagleUrl, UriKind.Absolute, out var u))
        {
            SelectedLinks.Add(new LinkItem
            {
                Icon = PackIconKind.Earth,
                Text = u.Host,
                Guide = "ダウンロード元（Eagle に記録された URL）",
                Kind = LinkKind.Web,
                Target = eagleUrl,
            });
        }
        if (row.EagleId is { } eagleId)
        {
            SelectedLinks.Add(new LinkItem
            {
                Icon = PackIconKind.ImageSearchOutline,
                Text = "Eagle で表示",
                Guide = row.EagleUrl is null
                    ? "Eagle に URL を記録すると、次回から配布元を自動で判定できます"
                    : "Eagle ライブラリでこの素材を選択",
                Kind = LinkKind.Eagle,
                Target = "eagle://item/" + eagleId,
            });
        }
        if (row.LocalPath is { } local)
        {
            SelectedLinks.Add(new LinkItem
            {
                Icon = PackIconKind.FolderOpenOutline,
                Text = "エクスプローラーで表示",
                Guide = Path.GetFileName(row.Members.Count > 1 ? row.Primary.UnitKey : local),
                Kind = LinkKind.Explorer,
                Target = local,
            });
        }
    }

    void OpenLink(LinkItem link)
    {
        if (link.Kind != LinkKind.Explorer) { Shell(link.Target); return; }
        if (File.Exists(link.Target)) Process.Start("explorer.exe", $"/select,\"{link.Target}\"");
        else if (Directory.Exists(link.Target)) Process.Start("explorer.exe", $"\"{link.Target}\"");
        else Notify("ファイルが見つかりません: " + link.Target);
    }

    void Shell(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { Notify("開けませんでした: " + ex.Message); }
    }

    /// <summary>サムネイルは選択時だけ縮小して読む（Eagle のサムネイルがあればそれを使う）</summary>
    async Task LoadThumbnailAsync(MaterialRow? row)
    {
        Thumbnail = null;
        if (row is null) return;
        var file = await Task.Run(() => FindThumbnail(row));
        if (file is null || !ReferenceEquals(row, Selected)) return;
        var image = await Task.Run(() =>
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(file);
                bmp.DecodePixelWidth = 360;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch (Exception) { return null; }
        });
        if (ReferenceEquals(row, Selected)) Thumbnail = image;
    }

    static string? FindThumbnail(MaterialRow row)
    {
        foreach (var m in row.Members.Where(m => m.Source.Kind == MaterialKind.File))
        {
            var path = m.Source.Key;
            if (m.EagleId is not null && Path.GetDirectoryName(path) is { } dir && Directory.Exists(dir))
            {
                var thumb = Directory.EnumerateFiles(dir, "*_thumbnail.png").FirstOrDefault();
                if (thumb is not null) return thumb;
            }
            if (ThumbnailExt.Contains(Path.GetExtension(path).ToLowerInvariant()) && File.Exists(path)) return path;
        }
        return null;
    }
}
