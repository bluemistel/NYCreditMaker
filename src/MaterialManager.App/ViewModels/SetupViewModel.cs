using MaterialDesignThemes.Wpf;
using MaterialManager.Core;

namespace MaterialManager.App.ViewModels;

/// <summary>初回設定の表記方式の選択肢（例文付き）</summary>
public sealed record DisplayChoice(string Key, string Label, string Example);

/// <summary>
/// 初回設定（表記方式 → 分類 → 書式 → 出力先 → 固定項目 → フォルダ）。
/// 設定画面と同じ SettingsViewModel を順に見せるだけなので、完了したら設定画面の保存と同じ処理で保存する。
/// </summary>
public sealed class SetupViewModel : ObservableObject
{
    int stepIndex;

    public SetupViewModel(SettingsViewModel settings)
    {
        Settings = settings;
        // 以前の既定の書式（素材名_ID）のままなら、作品IDのリンクになる今の既定（素材名(ID)）にする。
        // 前の版で作った設定ファイルや、exe の横に残った古い default-config.json から作った設定が対象
        var defaults = new FormatSettings();
        if (settings.ItemFormat == FormatSettings.LegacyItem) settings.ItemFormat = defaults.Item;
        if (settings.GroupItem == FormatSettings.LegacyGroupItem) settings.GroupItem = defaults.GroupItem;
        NextCommand = new RelayCommand(() => StepIndex++, () => !IsLast);
        BackCommand = new RelayCommand(() => StepIndex--, () => !IsFirst);
        // 書式・記号を変えたら表記方式の例文も変わる
        settings.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SettingsViewModel.Preview)) OnPropertyChanged(nameof(DisplayChoices)); };
    }

    public SettingsViewModel Settings { get; }

    public IReadOnlyList<SettingsPage> Steps { get; } =
    [
        new(PackIconKind.FormatListText, "表記方式", "素材をクレジットにどう書くか"),
        new(PackIconKind.FormatListBulleted, "分類", "並び順と、概要欄に出す分類"),
        new(PackIconKind.TextBoxOutline, "書式", "見出し・行頭記号・1行の形"),
        new(PackIconKind.ExportVariant, "出力先", "ニコニコ・YouTube の文字数と記号"),
        new(PackIconKind.ClipboardTextOutline, "固定項目", "毎回載せる外部ツール（テンプレートなど）"),
        new(PackIconKind.FolderOpenOutline, "フォルダ", "YMM4・立ち絵（自動で見つからないときだけ）"),
    ];

    public int StepIndex
    {
        get => stepIndex;
        set
        {
            if (!Set(ref stepIndex, Math.Clamp(value, 0, Steps.Count - 1))) return;
            OnPropertyChanged(nameof(IsFirst));
            OnPropertyChanged(nameof(IsLast));
            OnPropertyChanged(nameof(StepLabel));
            OnPropertyChanged(nameof(CurrentStep));
        }
    }

    public bool IsFirst => StepIndex == 0;
    public bool IsLast => StepIndex == Steps.Count - 1;
    public SettingsPage CurrentStep => Steps[StepIndex];
    public string StepLabel => $"{StepIndex + 1} / {Steps.Count}";

    public RelayCommand NextCommand { get; }
    public RelayCommand BackCommand { get; }

    /// <summary>表記方式ごとの例（今の書式・最初の出力先の記号で作る）</summary>
    public IReadOnlyList<DisplayChoice> DisplayChoices =>
        SettingsViewModel.DisplayOptions.Select(o => new DisplayChoice(o.Key, o.Label, Example(o.Mode!.Value))).ToList();

    string Example(DisplayMode mode)
    {
        var config = Settings.ToConfig();
        config.DefaultDisplay = mode;
        config.Sources = [];
        config.Format.Header = "";
        List<CreditLine> lines =
        [
            // 実在の素材名・配布元は使わない
            new() { Category = "画像", Title = "素材名1", Author = "素材配布元A", ContentIds = ["nc9999999"], Url = "https://example.com/sozai1.html" },
            new() { Category = "画像", Title = "素材名2", Author = "素材配布元A", ContentIds = ["nc9999998"], Url = "https://example.com/sozai2.html" },
            new() { Category = "画像", Title = "素材名3", Author = "素材配布元B", Url = "https://example.net/sozai3.html" },
        ];
        var profile = new OutputProfile { Name = "例", File = "", AuthorPrefix = Settings.Outputs.FirstOrDefault()?.AuthorPrefix ?? "@" };
        var text = new CreditBuilder(config).BuildText(lines, [], profile).Text;
        // 先頭の分類の見出しは選択肢ごとに同じなので省く
        return string.Join("\n", text.Split('\n').Skip(1));
    }
}
