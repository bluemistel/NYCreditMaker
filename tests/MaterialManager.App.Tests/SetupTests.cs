using MaterialManager.App.ViewModels;
using MaterialManager.Core;

namespace MaterialManager.App.Tests;

/// <summary>初回設定とプロジェクト設定</summary>
public sealed class SetupTests
{
    [Fact]
    public void 初回設定は表記方式ごとに今の書式で例を出す()
    {
        var settings = new SettingsViewModel(DefaultConfig.Create());
        var setup = new SetupViewModel(settings);

        var examples = setup.DisplayChoices.ToDictionary(c => c.Key, c => c.Example);
        Assert.Equal(SettingsViewModel.DisplayOptions.Count, examples.Count);
        Assert.Contains("・教室の前の方（日中）_nc295951@みんちりえ", examples["individual"]);
        Assert.Contains("ほか@みんちりえ", examples["summary"]);
        Assert.Contains("・nc295951 nc267767", examples["idsOnly"]);
        Assert.DoesNotContain("画像", examples["individual"]);

        // 出力先の記号・書式を変えると例も変わる
        settings.Outputs[0].AuthorPrefix = "＠";
        settings.Bullet = "■";
        Assert.Contains("■教室の前の方（日中）_nc295951＠みんちりえ", setup.DisplayChoices.First(c => c.Key == "individual").Example);
    }

    [Fact]
    public void 初回設定の手順を進めて戻れる()
    {
        var setup = new SetupViewModel(new SettingsViewModel(DefaultConfig.Create()));
        Assert.True(setup.IsFirst);
        Assert.False(setup.BackCommand.CanExecute(null));

        for (var i = 0; i < 10; i++) setup.NextCommand.Execute(null);
        Assert.True(setup.IsLast);
        Assert.Equal("5 / 5", setup.StepLabel);
        Assert.False(setup.NextCommand.CanExecute(null));

        setup.BackCommand.Execute(null);
        Assert.Equal(3, setup.StepIndex);
    }

    [Fact]
    public void 初回設定で選んだ表記方式が設定に入る()
    {
        var settings = new SettingsViewModel(DefaultConfig.Create());
        _ = new SetupViewModel(settings);
        settings.DefaultDisplay = "idsOnly";
        Assert.Equal(DisplayMode.IdsOnly, settings.ToConfig().DefaultDisplay);
    }

    static ScanResult Scan()
    {
        var scan = new ScanResult { ProjectPath = @"C:\動画\作品.ymmp" };
        scan.Timelines.AddRange(
        [
            new TimelineInfo("メイン", true, IsMain: true, UsedFromMain: true),
            new TimelineInfo("ED", true, UsedFromMain: true),
            new TimelineInfo("サムネイル", false),
            new TimelineInfo("流用の残り", true),
            new TimelineInfo("共通ロゴ", true),
        ]);
        var m = new ScannedMaterial { Kind = MaterialKind.File, Key = @"C:\素材\a.png" };
        m.Timelines.Add("サムネイル");
        scan.Materials.Add(m);
        return scan;
    }

    [Fact]
    public void プロジェクト設定はメインから使われていないシーンだけ選べる()
    {
        var setup = new ProjectSetupViewModel(@"C:\動画\作品.ymmp", Scan(), [], ["共通ロゴ"], ["流用の残り"], alwaysShow: false);

        var scenes = setup.Scenes.ToDictionary(s => s.Name);
        Assert.True(scenes["メイン"].IsLocked && scenes["メイン"].IsChecked);
        Assert.True(scenes["ED"].IsLocked);
        Assert.True(scenes["共通ロゴ"].IsLocked && scenes["共通ロゴ"].IsChecked);
        Assert.False(scenes["サムネイル"].IsLocked);
        Assert.False(scenes["サムネイル"].IsChecked);
        Assert.Equal(1, scenes["サムネイル"].MaterialCount);
        Assert.True(scenes["流用の残り"].IsChecked);
        Assert.True(setup.HasOptionalScenes);

        scenes["サムネイル"].IsChecked = true;
        scenes["流用の残り"].IsChecked = false;
        Assert.Equal(["サムネイル"], setup.SelectedTimelines);
    }

    [Fact]
    public void プロジェクト設定は要入力のキャラクターを知らせる()
    {
        var cast = new List<CastEntry>
        {
            new(new CastMember("ささら", "CeVIO AI", "さとうささら", 3), "CeVIO AI", "さとうささら", false, false),
            new(new CastMember("かのん", "", "", 2, IsCustomVoice: true), "", "かのん", false, false),
            new(new CastMember("ひまり", "", "", 1, IsCustomVoice: true), "", "ひまり", false, true, CreditText: "VOICEVOX:冥鳴ひまり"),
        };

        var setup = new ProjectSetupViewModel(@"C:\動画\作品.ymmp", Scan(), cast, [], [], alwaysShow: true);

        Assert.True(setup.HasNeedsInput);
        Assert.Equal(["かのん"], setup.NeedsInput);
        Assert.Equal("要入力 1", setup.NeedsInputBadge);
        Assert.Equal("キャラクター 3 人", setup.CastSummary);
        Assert.True(setup.AlwaysShow);
        Assert.Equal("作品.ymmp", setup.ProjectName);
    }
}
