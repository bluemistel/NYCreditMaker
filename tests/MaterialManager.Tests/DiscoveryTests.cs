using System.Text.Json;
using MaterialManager.Core;

namespace MaterialManager.Tests;

/// <summary>設定に書かなくても、ymmp から YMM4 のフォルダ・編集ソフトの行・立ち絵のまとめ方を見つけられること</summary>
public sealed class DiscoveryTests : IDisposable
{
    const string ImageItem = "YukkuriMovieMaker.Project.Items.ImageItem, YukkuriMovieMaker";
    const string VoiceItem = "YukkuriMovieMaker.Project.Items.VoiceItem, YukkuriMovieMaker";
    const string AnimationTachie = "YukkuriMovieMaker.Plugin.Tachie.AnimationTachie.CharacterParameter, YukkuriMovieMaker.Plugin.Tachie.AnimationTachie";
    const string PsdTachie = "YukkuriMovieMaker.Plugin.Tachie.Psd.PsdTachieCharacterParameter, YukkuriMovieMaker.Plugin.Tachie.Psd";

    readonly string dir = Path.Combine(Path.GetTempPath(), "mm-discovery-" + Guid.NewGuid().ToString("N"));
    readonly string ymm4;
    readonly string tachie;

    public DiscoveryTests()
    {
        // 偽の YMM4（exe と、使用素材一覧の設定に編集ソフトの登録）
        ymm4 = Path.Combine(dir, "YMM4_Lite");
        Directory.CreateDirectory(Path.Combine(ymm4, "Resources", "Transition"));
        File.WriteAllText(Path.Combine(ymm4, "YukkuriMovieMaker.exe"), "");
        var settingDir = Path.Combine(ymm4, "user", "setting", "4.0.0.0");
        Directory.CreateDirectory(settingDir);
        File.WriteAllText(Path.Combine(settingDir, "YukkuriMovieMaker.Settings.TimelineResourceSettings.json"), JsonSerializer.Serialize(new
        {
            Items = new object[]
            {
                new
                {
                    Default = new { Key = "app://ゆっくりMovieMaker4", Name = "ゆっくりMovieMaker4", Author = "饅頭遣い", ContentId = new { Id = "nc236011" } },
                    // 名前だけ書き換えた状態（作者・ID は既定値で補う）
                    Name = "ゆっくりMovieMaker4 Lite",
                },
            },
        }));
        tachie = Path.Combine(dir, "立ち絵");
    }

    public void Dispose() => Directory.Delete(dir, recursive: true);

    string WriteProject(object[] characters, object[] items)
    {
        var path = Path.Combine(dir, "test.ymmp");
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            Timelines = new object[] { new { ID = "main", Name = "メイン", Items = items } },
            Characters = characters,
        }));
        return path;
    }

    static Dictionary<string, object> Image(string path) => new() { ["$type"] = ImageItem, ["FilePath"] = path, ["Layer"] = 0 };
    static Dictionary<string, object> Voice(string character) => new() { ["$type"] = VoiceItem, ["CharacterName"] = character, ["Layer"] = 1 };

    static CreditConfig Config() => new() { Ymm4Directory = "", AutoDetectYmm4 = false };

    [Fact]
    public void ymmpが参照するYMM4同梱素材からYMM4を見つけ_同梱素材を除外し_編集ソフトの行を作る()
    {
        var wipe = Path.Combine(ymm4, "Resources", "Transition", "ワイプ横.png");
        var ymmp = WriteProject([], [Image(wipe)]);

        var r = CreditPipeline.Run(Config(), ymmp);

        Assert.Equal(ymm4, r.Environment.Ymm4Directory);
        var m = r.Materials.Single(x => x.Source.Key == wipe);
        Assert.Equal(ResolveStatus.Excluded, m.Status);
        Assert.Equal("除外パス", m.ExcludeReason);
        Assert.Contains("編集ソフト\n・ゆっくりMovieMaker4 Lite(nc236011)@饅頭遣い", r.Texts[0].Text);
        Assert.Contains("nc236011", r.IdList);
    }

    [Fact]
    public void 編集ソフトの行は設定で外せる()
    {
        var ymmp = WriteProject([], [Image(Path.Combine(ymm4, "Resources", "Transition", "ワイプ横.png"))]);
        var config = Config();
        config.IncludeApplication = false;

        var r = CreditPipeline.Run(config, ymmp);
        Assert.DoesNotContain("編集ソフト", r.Texts[0].Text);
    }

    [Fact]
    public void キャラクターが複数なら立ち絵の共通の親フォルダを推定し_おまけ画像も同じ立ち絵にまとめる()
    {
        var a = Path.Combine(tachie, "キャラA配布フォルダ", "キャラA立ち絵");
        var b = Path.Combine(tachie, "キャラB", "キャラB.psd");
        var bonus = Path.Combine(tachie, "キャラA配布フォルダ", "おまけ", "笑顔.png");
        var ymmp = WriteProject(
            [
                new { Name = "A", Voice = new { API = "CeVIO AI", Arg = "A" }, TachieCharacterParameter = new Dictionary<string, object> { ["$type"] = AnimationTachie, ["Directory"] = a } },
                new { Name = "B", Voice = new { API = "CeVIO AI", Arg = "B" }, TachieCharacterParameter = new Dictionary<string, object> { ["$type"] = PsdTachie, ["FilePath"] = b } },
            ],
            [Voice("A"), Voice("B"), Image(bonus)]);

        var r = CreditPipeline.Run(Config(), ymmp);

        Assert.Equal([tachie], r.Environment.Context.TachieRoots);
        var m = r.Materials.Single(x => x.Source.Key == bonus);
        Assert.Equal("立ち絵", m.Category);
        Assert.Equal(Path.Combine(tachie, "キャラA配布フォルダ"), m.UnitKey);
    }

    [Fact]
    public void キャラクターが1人ならその立ち絵フォルダを1件とする()
    {
        var a = Path.Combine(tachie, "キャラA立ち絵");
        var part = Path.Combine(a, "目", "01.png");
        var other = Path.Combine(tachie, "別の画像.png");
        var ymmp = WriteProject(
            [new { Name = "A", Voice = new { API = "CeVIO AI", Arg = "A" }, TachieCharacterParameter = new Dictionary<string, object> { ["$type"] = AnimationTachie, ["Directory"] = a } }],
            [Voice("A"), Image(part), Image(other)]);

        var r = CreditPipeline.Run(Config(), ymmp);

        Assert.Empty(r.Environment.Context.TachieRoots);
        Assert.Equal([a], r.Environment.Context.TachieUnits);
        Assert.Equal(a, r.Materials.Single(x => x.Source.Key == part).UnitKey);
        // 立ち絵フォルダの外の画像は立ち絵扱いしない
        Assert.Equal("画像", r.Materials.Single(x => x.Source.Key == other).Category);
    }
}
