using MaterialManager.Core;

namespace MaterialManager.Tests;

/// <summary>初回起動時に default-config.json と config.json を作る処理</summary>
public sealed class ConfigStoreTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "mm-store-" + Guid.NewGuid().ToString("N"));

    public ConfigStoreTests() => Directory.CreateDirectory(dir);

    public void Dispose() => Directory.Delete(dir, recursive: true);

    [Fact]
    public void 既定の設定を書き出してからconfig_jsonを作る()
    {
        var template = Path.Combine(dir, "app", DefaultConfig.FileName);
        var store = new ConfigStore(Path.Combine(dir, "user", "config.json"));

        Assert.True(store.EnsureCreated(template));

        Assert.StartsWith("// ", File.ReadAllText(template));
        var config = store.Load();
        Assert.Equal(["効果音ラボ", "いらすとや", "イラストAC"], config.Sources.Select(s => s.Name));
        // 見た目の素材 → 音声 → エフェクト・プラグイン → 編集ソフト → その他。MMD は扱う人が少ないので既定に入れない
        Assert.Equal(["立ち絵", "画像", "動画", "音声", "BGM", "映像エフェクト", "音声エフェクト", "プラグイン", "編集ソフト", "その他"], config.CategoryOrder);
        Assert.Equal("", config.Ymm4Directory);
        Assert.Empty(config.SelfAuthors);
        Assert.Empty(config.TachieRoots);
        Assert.Empty(config.Works);

        // 2回目は何もしない
        Assert.False(store.EnsureCreated(template));
    }

    [Fact]
    public void 編集済みのdefault_config_jsonがあればそれを元にする()
    {
        var template = Path.Combine(dir, DefaultConfig.FileName);
        var custom = DefaultConfig.Create();
        custom.SelfAuthors = ["チームの名義"];
        custom.Save(template);

        var store = new ConfigStore(Path.Combine(dir, "user", "config.json"));
        store.EnsureCreated(template);

        Assert.Equal(["チームの名義"], store.Load().SelfAuthors);
    }

    [Fact]
    public void プロジェクト設定のシーンと確認済みを保存して読み込みで設定に重ねる()
    {
        var store = new ConfigStore(Path.Combine(dir, "user", "config.json"));
        store.EnsureCreated(Path.Combine(dir, DefaultConfig.FileName));
        var project = @"C:\動画\作品1.ymmp";
        Assert.False(store.IsReviewed(project));

        store.SetProjectTimelines(project, ["サムネイル", "サムネイル", "おまけ"]);
        store.MarkReviewed(project);
        store.SaveEdits();

        var reloaded = new ConfigStore(store.ConfigPath);
        var config = reloaded.Load();
        Assert.True(reloaded.IsReviewed(project.ToUpperInvariant()));
        Assert.Equal(["サムネイル", "おまけ"], reloaded.GetProjectTimelines(project));
        Assert.Equal(["サムネイル", "おまけ"], config.AlwaysUsedTimelinesFor(project));

        // シーンを空にしても確認済みの記録は残る
        reloaded.SetProjectTimelines(project, []);
        Assert.True(reloaded.IsReviewed(project));
    }

    [Fact]
    public void default_config_jsonを書けない場所でも既定値からconfig_jsonを作る()
    {
        // ファイルの代わりにフォルダがあって書き込めない状況
        var template = Path.Combine(dir, "readonly", DefaultConfig.FileName);
        Directory.CreateDirectory(template);
        var store = new ConfigStore(Path.Combine(dir, "user", "config.json"));

        Assert.True(store.EnsureCreated(template));
        Assert.Equal(3, store.Load().Sources.Count);
    }
}
