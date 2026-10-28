using System.Text.Json;

namespace MaterialManager.Core;

/// <summary>アプリ（一覧画面）から行った編集。手書きの config.json とは別ファイルに保存し、読み込み時に重ねる</summary>
public sealed class UserEdits
{
    /// <summary>素材キー → 上書き（config.json の overrides より優先）</summary>
    public Dictionary<string, MaterialOverride> Overrides { get; set; } = [];

    /// <summary>ymmp のフルパス → そのプロジェクトで載せる/載せない素材キー</summary>
    public Dictionary<string, ProjectDecisions> Projects { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>キャラクター名 → 合成音声ソフト・記載名・掲載の上書き（config.json の cast より優先）</summary>
    public Dictionary<string, CastOverride> Cast { get; set; } = [];

    /// <summary>一覧で非表示にしている分類（表示の絞り込みだけで、出力には影響しない）。null なら config の hiddenCategories を使う</summary>
    public List<string>? HiddenListCategories { get; set; }

    /// <summary>最近開いた ymmp（新しい順）</summary>
    public List<string> RecentProjects { get; set; } = [];

    /// <summary>プロジェクトを開くたびにプロジェクト設定（シーン・キャラクターの確認）を出す。false なら初回だけ</summary>
    public bool AlwaysShowProjectSetup { get; set; }
}

public sealed class ProjectDecisions
{
    public List<string> Include { get; set; } = [];
    public List<string> Exclude { get; set; } = [];
    /// <summary>作品単体の共通記入欄</summary>
    public string? CommonText { get; set; }
    /// <summary>メインから呼ばれていなくても素材に含めるシーン</summary>
    public List<string> AlwaysUsedTimelines { get; set; } = [];
    /// <summary>プロジェクト設定（シーン・キャラクターの確認）を済ませた</summary>
    public bool Reviewed { get; set; }
    /// <summary>手動で並べたクレジットの順（一覧の行キー）</summary>
    public List<string> Order { get; set; } = [];
    /// <summary>手動で並べたキャストの順（キャラクター名）</summary>
    public List<string> CastOrder { get; set; } = [];
    /// <summary>タイムスタンプ（チャプター）と、概要欄に入れるか</summary>
    public List<TimestampEntry> Timestamps { get; set; } = [];
    public bool TimestampsEnabled { get; set; }

    internal bool IsEmpty => Include.Count == 0 && Exclude.Count == 0 && string.IsNullOrEmpty(CommonText)
                             && AlwaysUsedTimelines.Count == 0 && !Reviewed && Order.Count == 0 && CastOrder.Count == 0
                             && Timestamps.Count == 0 && !TimestampsEnabled;
}

public enum ProjectDecision
{
    Auto,
    Include,
    Exclude,
}

/// <summary>
/// config.json（手書き、コメント可）と edits.json（アプリが書く）を管理する。
/// config.json はアプリから書き換えない（コメントを消さないため）。
/// </summary>
public sealed class ConfigStore
{
    public string ConfigPath { get; }
    public string EditsPath { get; }
    public UserEdits Edits { get; private set; } = new();

    public ConfigStore(string configPath)
    {
        ConfigPath = Path.GetFullPath(configPath);
        EditsPath = Path.Combine(Path.GetDirectoryName(ConfigPath)!, "edits.json");
    }

    public static string DefaultConfigPath => Path.Combine(
        // フォルダ名は改名前の名前のまま（以前の版の設定をそのまま使えるように）
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "YMM4MaterialManager", "config.json");

    /// <summary>exe と同じフォルダの default-config.json（初回起動時に作る。リポジトリには含めない）</summary>
    public static string DefaultTemplatePath => Path.Combine(AppContext.BaseDirectory, DefaultConfig.FileName);

    /// <summary>
    /// config.json が無ければ作る。元にするのは default-config.json で、それも無ければコードの既定値から書き出す。
    /// exe のフォルダに書き込めない場合は、既定値から直接 config.json を作る。作成したら true
    /// </summary>
    public bool EnsureCreated(string? defaultTemplatePath = null)
    {
        if (File.Exists(ConfigPath)) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        var template = defaultTemplatePath ?? DefaultTemplatePath;
        try
        {
            if (!File.Exists(template)) WriteDefaultTemplate(template);
            File.Copy(template, ConfigPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DefaultConfig.Create().Save(ConfigPath);
        }
        return true;
    }

    /// <summary>コードの既定値を default-config.json として書き出す（説明のコメント付き）</summary>
    public static void WriteDefaultTemplate(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, DefaultConfig.Header + JsonSerializer.Serialize(DefaultConfig.Create(), CreditConfig.JsonOptions));
    }

    /// <summary>config.json に edits.json を重ねた設定を返す</summary>
    public CreditConfig Load()
    {
        var config = CreditConfig.Load(ConfigPath);
        Edits = File.Exists(EditsPath)
            ? JsonSerializer.Deserialize<UserEdits>(File.ReadAllText(EditsPath), CreditConfig.JsonOptions) ?? new()
            : new();
        // 大文字小文字を区別しない辞書に入れ直す（JSON から読むと既定の比較子になるため）
        Edits.Projects = new(Edits.Projects, StringComparer.OrdinalIgnoreCase);

        foreach (var (key, ov) in Edits.Overrides) config.Overrides[key] = ov;
        foreach (var (name, ov) in Edits.Cast) config.Cast[name] = ov;
        foreach (var (path, d) in Edits.Projects)
            config.Projects.Add(new ProjectRule
            {
                ProjectPattern = path,
                Include = d.Include,
                Exclude = d.Exclude,
                CommonText = d.CommonText,
                AlwaysUsedTimelines = d.AlwaysUsedTimelines,
                Order = d.Order,
                CastOrder = d.CastOrder,
                Timestamps = d.Timestamps,
                TimestampsEnabled = d.TimestampsEnabled,
            });
        return config;
    }

    /// <summary>手書き時代のコメント付き config.json を残す先（最初にアプリが書き込む前に一度だけコピー）</summary>
    public string OriginalConfigPath => Path.Combine(Path.GetDirectoryName(ConfigPath)!, "config.original.json");

    /// <summary>edits.json を重ねていない config.json そのもの（設定画面の編集用）</summary>
    public CreditConfig LoadRaw() => CreditConfig.Load(ConfigPath);

    /// <summary>
    /// 設定画面の内容で config.json を書き換える。
    /// 書き込むとコメントは消えるので、初回だけ元のファイルを config.original.json に残す。
    /// </summary>
    public void SaveConfig(CreditConfig config)
    {
        if (File.Exists(ConfigPath) && !File.Exists(OriginalConfigPath))
            File.Copy(ConfigPath, OriginalConfigPath);
        // 書きかけで壊れないよう、一時ファイルに書いてから置き換える
        var temp = ConfigPath + ".tmp";
        config.Save(temp);
        File.Move(temp, ConfigPath, overwrite: true);
    }

    public void SaveEdits()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(EditsPath)!);
        File.WriteAllText(EditsPath, JsonSerializer.Serialize(Edits, CreditConfig.JsonOptions));
    }

    /// <summary>上書きを設定する。全項目が空なら削除</summary>
    public void SetOverride(string key, MaterialOverride? ov)
    {
        if (ov is null || (ov.Title is null && ov.Author is null && ov.Category is null && ov.ContentIds is null && ov.Exclude is null))
            Edits.Overrides.Remove(key);
        else
            Edits.Overrides[key] = ov;
    }

    public ProjectDecision GetDecision(string projectPath, string key)
    {
        if (!Edits.Projects.TryGetValue(projectPath, out var d)) return ProjectDecision.Auto;
        if (d.Include.Contains(key)) return ProjectDecision.Include;
        if (d.Exclude.Contains(key)) return ProjectDecision.Exclude;
        return ProjectDecision.Auto;
    }

    public void SetDecision(string projectPath, string key, ProjectDecision decision)
    {
        if (!Edits.Projects.TryGetValue(projectPath, out var d))
            Edits.Projects[projectPath] = d = new ProjectDecisions();
        d.Include.Remove(key);
        d.Exclude.Remove(key);
        if (decision == ProjectDecision.Include) d.Include.Add(key);
        if (decision == ProjectDecision.Exclude) d.Exclude.Add(key);
        if (d.IsEmpty) Edits.Projects.Remove(projectPath);
    }

    public string GetCommonText(string projectPath) =>
        Edits.Projects.TryGetValue(projectPath, out var d) ? d.CommonText ?? "" : "";

    public void SetCommonText(string projectPath, string text)
    {
        if (!Edits.Projects.TryGetValue(projectPath, out var d))
            Edits.Projects[projectPath] = d = new ProjectDecisions();
        d.CommonText = string.IsNullOrEmpty(text) ? null : text;
        if (d.IsEmpty) Edits.Projects.Remove(projectPath);
    }

    /// <summary>このプロジェクトで、メインから呼ばれていなくても素材に含めるシーン</summary>
    public List<string> GetProjectTimelines(string projectPath) =>
        Edits.Projects.TryGetValue(projectPath, out var d) ? [.. d.AlwaysUsedTimelines] : [];

    public void SetProjectTimelines(string projectPath, IEnumerable<string> timelines)
    {
        var d = Decisions(projectPath);
        d.AlwaysUsedTimelines = timelines.Distinct().ToList();
        if (d.IsEmpty) Edits.Projects.Remove(projectPath);
    }

    /// <summary>プロジェクト設定（シーン・キャラクターの確認）を済ませたか</summary>
    public bool IsReviewed(string projectPath) => Edits.Projects.TryGetValue(projectPath, out var d) && d.Reviewed;

    public void MarkReviewed(string projectPath) => Decisions(projectPath).Reviewed = true;

    /// <summary>手動で並べたクレジットの順。空にすると自動の並びに戻る</summary>
    public void SetOrder(string projectPath, IEnumerable<string> order)
    {
        Decisions(projectPath).Order = order.ToList();
        if (Edits.Projects[projectPath].IsEmpty) Edits.Projects.Remove(projectPath);
    }

    /// <summary>手動で並べたキャストの順。空にすると ymmp の登場順に戻る</summary>
    public void SetCastOrder(string projectPath, IEnumerable<string> order)
    {
        Decisions(projectPath).CastOrder = order.ToList();
        if (Edits.Projects[projectPath].IsEmpty) Edits.Projects.Remove(projectPath);
    }

    /// <summary>タイムスタンプ。保存されていなければ初期値（3行）</summary>
    public (bool Enabled, List<TimestampEntry> Entries) GetTimestamps(string projectPath) =>
        Edits.Projects.TryGetValue(projectPath, out var d) && d.Timestamps.Count > 0
            ? (d.TimestampsEnabled, d.Timestamps.Select(e => new TimestampEntry { Time = e.Time, Label = e.Label }).ToList())
            : (d?.TimestampsEnabled ?? false, Core.Timestamps.Defaults());

    public void SetTimestamps(string projectPath, bool enabled, IEnumerable<TimestampEntry> entries)
    {
        var d = Decisions(projectPath);
        d.TimestampsEnabled = enabled;
        d.Timestamps = entries.Select(e => new TimestampEntry { Time = e.Time.Trim(), Label = e.Label.Trim() }).ToList();
        if (d.IsEmpty) Edits.Projects.Remove(projectPath);
    }

    public bool HasOrder(string projectPath) => Edits.Projects.TryGetValue(projectPath, out var d) && d.Order.Count > 0;
    public bool HasCastOrder(string projectPath) => Edits.Projects.TryGetValue(projectPath, out var d) && d.CastOrder.Count > 0;

    ProjectDecisions Decisions(string projectPath)
    {
        if (!Edits.Projects.TryGetValue(projectPath, out var d))
            Edits.Projects[projectPath] = d = new ProjectDecisions();
        return d;
    }

    /// <summary>キャラクターの上書きを設定する。全項目が空なら削除</summary>
    public void SetCast(string characterName, CastOverride? ov)
    {
        if (ov is null || (ov.Engine is null && ov.VoiceName is null && ov.Exclude is null
                           && ov.CreditText is null && (ov.ContentIds is null || ov.ContentIds.Count == 0)))
            Edits.Cast.Remove(characterName);
        else
            Edits.Cast[characterName] = ov;
    }

    public void AddRecent(string projectPath)
    {
        Edits.RecentProjects.RemoveAll(p => p.Equals(projectPath, StringComparison.OrdinalIgnoreCase));
        Edits.RecentProjects.Insert(0, projectPath);
        if (Edits.RecentProjects.Count > 10) Edits.RecentProjects.RemoveRange(10, Edits.RecentProjects.Count - 10);
    }
}
