using System.Collections.ObjectModel;
using System.IO;
using MaterialManager.Core;

namespace MaterialManager.App.ViewModels;

/// <summary>プロジェクト設定のシーン1つ分</summary>
public sealed class SceneOption : ObservableObject
{
    bool isChecked;

    public required string Name { get; init; }
    /// <summary>メインからたどれる・全プロジェクトで使用扱い、など変えられないもの</summary>
    public bool IsLocked { get; init; }
    public bool IsChecked { get => isChecked; set => Set(ref isChecked, value); }
    /// <summary>なぜ使用扱いか（メイン、メインから使用 など）</summary>
    public required string Note { get; init; }
    /// <summary>このシーンにある素材の数（含めるか決める目安）</summary>
    public int MaterialCount { get; init; }
    public string MaterialCountText => $"素材 {MaterialCount} 件";
}

/// <summary>
/// プロジェクトを初めて開いたときに出す確認画面。
/// メインから呼ばれていないシーンを素材に含めるか選び、キャラクターに未入力の項目があれば知らせる。
/// </summary>
public sealed class ProjectSetupViewModel : ObservableObject
{
    bool alwaysShow;

    /// <param name="globalTimelines">全プロジェクトで使用扱いにするシーン（設定 &gt; 一般）</param>
    /// <param name="projectTimelines">このプロジェクトで前に選んだシーン</param>
    public ProjectSetupViewModel(string projectPath, ScanResult scan, IEnumerable<CastEntry> cast,
        IReadOnlyCollection<string> globalTimelines, IReadOnlyCollection<string> projectTimelines, bool alwaysShow)
    {
        ProjectName = Path.GetFileName(projectPath);
        this.alwaysShow = alwaysShow;

        foreach (var t in scan.Timelines)
        {
            var count = scan.Materials.Count(m => m.Timelines.Contains(t.Name));
            var (locked, note) = t switch
            {
                { IsMain: true } => (true, "メイン"),
                { UsedFromMain: true } => (true, "メインから使用"),
                _ when globalTimelines.Contains(t.Name) => (true, "全プロジェクトで使用（設定 > 一般）"),
                _ => (false, "メインから使われていません"),
            };
            Scenes.Add(new SceneOption
            {
                Name = t.Name,
                IsLocked = locked,
                IsChecked = locked || projectTimelines.Contains(t.Name),
                Note = note,
                MaterialCount = count,
            });
        }

        var entries = cast.ToList();
        CastCount = entries.Count;
        NeedsInput = entries.Where(e => e.NeedsInput).Select(e => e.Member.CharacterName).ToList();
    }

    public string ProjectName { get; }
    public ObservableCollection<SceneOption> Scenes { get; } = [];
    /// <summary>選べるシーン（メインから使われていないシーン）があるか</summary>
    public bool HasOptionalScenes => Scenes.Any(s => !s.IsLocked);

    public int CastCount { get; }
    /// <summary>合成音声ソフトが分からず入力が必要なキャラクター</summary>
    public IReadOnlyList<string> NeedsInput { get; }
    public bool HasNeedsInput => NeedsInput.Count > 0;
    public string NeedsInputBadge => $"要入力 {NeedsInput.Count}";
    public string NeedsInputText => string.Join("、", NeedsInput);
    public string CastSummary => CastCount == 0 ? "セリフのあるキャラクターはいません" : $"キャラクター {CastCount} 人";

    /// <summary>プロジェクトを開くたびにこの画面を出す</summary>
    public bool AlwaysShow { get => alwaysShow; set => Set(ref alwaysShow, value); }

    /// <summary>閉じたあとキャラクタータブを開く</summary>
    public bool OpenCastTab { get; set; }

    /// <summary>このプロジェクトで含めるシーン（変えられないものは除く）</summary>
    public List<string> SelectedTimelines => Scenes.Where(s => !s.IsLocked && s.IsChecked).Select(s => s.Name).Distinct().ToList();
}
