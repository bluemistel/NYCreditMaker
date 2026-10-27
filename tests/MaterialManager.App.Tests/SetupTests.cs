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
        Assert.Contains("・素材名1(nc9999999)@素材配布元A", examples["individual"]);
        Assert.Contains("ほか@素材配布元A", examples["summary"]);
        Assert.Contains("・nc9999999 nc9999998", examples["idsOnly"]);
        Assert.DoesNotContain("画像", examples["individual"]);
        // 実在の素材名・配布元を例に使わない
        Assert.All(examples.Values, e => Assert.DoesNotContain("みんちりえ", e));

        // 出力先の記号・書式を変えると例も変わる
        settings.Outputs[0].AuthorPrefix = "＠";
        settings.Bullet = "■";
        Assert.Contains("■素材名1(nc9999999)＠素材配布元A", setup.DisplayChoices.First(c => c.Key == "individual").Example);
    }

    [Fact]
    public void 以前の既定の書式は初回設定で括弧形式に置き換わり例文にも反映される()
    {
        var raw = DefaultConfig.Create();
        raw.Format.Item = FormatSettings.LegacyItem;
        raw.Format.GroupItem = FormatSettings.LegacyGroupItem;
        var settings = new SettingsViewModel(raw);

        var setup = new SetupViewModel(settings);

        Assert.Equal("{title}({ids}){at}{author}", settings.ItemFormat);
        Assert.Equal("{title}({ids})", settings.GroupItem);
        var examples = setup.DisplayChoices.ToDictionary(c => c.Key, c => c.Example);
        Assert.Contains("・素材名1(nc9999999)@素材配布元A", examples["individual"]);
        Assert.Contains("・素材名1(nc9999999)\n", examples["grouped"]);
        Assert.All(examples.Values, e => Assert.DoesNotContain("_nc", e));
        Assert.Equal("{title}({ids}){at}{author}", settings.ToConfig().Format.Item);
    }

    [Fact]
    public void 制作者とURLの表記方式の例と設定の書き戻し()
    {
        var settings = new SettingsViewModel(DefaultConfig.Create());
        var examples = new SetupViewModel(settings).DisplayChoices.ToDictionary(c => c.Key, c => c.Example);
        Assert.Contains("・素材配布元A［ https://example.com ］", examples["authorUrl"]);
        Assert.Contains("・素材配布元B\nhttps://example.net", examples["authorUrlLines"]);

        Assert.Contains("・素材配布元F［ https://example.com ］", settings.Preview);
        Assert.Contains("・素材配布元G\nhttps://example.net", settings.Preview);

        settings.Sources[0].Url = " https://example.org/ ";
        settings.AuthorUrlLinesFormat = "{author}\r\n→ {url}";
        var config = settings.ToConfig();
        Assert.Equal("https://example.org/", config.Sources[0].Url);
        Assert.Equal("{author}\n→ {url}", config.Format.AuthorUrlLines);

        // 配布元ルールの「分類ごとの表記方式」でも名前で指定できる
        settings.Sources[0].DisplayByCategoryText = "画像: 制作者＋改行＋URL\n動画: authorUrl";
        var rule = settings.ToConfig().Sources[0];
        Assert.Equal(DisplayMode.AuthorUrlLines, rule.DisplayByCategory["画像"]);
        Assert.Equal(DisplayMode.AuthorUrl, rule.DisplayByCategory["動画"]);
    }

    [Fact]
    public void 自分で変えた書式は初回設定でもそのまま()
    {
        var raw = DefaultConfig.Create();
        raw.Format.Item = "{title}「{ids}」{at}{author}";
        var settings = new SettingsViewModel(raw);
        _ = new SetupViewModel(settings);
        Assert.Equal("{title}「{ids}」{at}{author}", settings.ItemFormat);
    }

    [Fact]
    public void 初回設定の手順を進めて戻れる()
    {
        var setup = new SetupViewModel(new SettingsViewModel(DefaultConfig.Create()));
        Assert.True(setup.IsFirst);
        Assert.False(setup.BackCommand.CanExecute(null));

        for (var i = 0; i < 10; i++) setup.NextCommand.Execute(null);
        Assert.True(setup.IsLast);
        Assert.Equal("6 / 6", setup.StepLabel);
        Assert.False(setup.NextCommand.CanExecute(null));

        setup.BackCommand.Execute(null);
        Assert.Equal(4, setup.StepIndex);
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
