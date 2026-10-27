using System.Text.Json;
using MaterialManager.Core;

namespace MaterialManager.Tests;

/// <summary>一時フォルダに小さな ymmp と Eagle ライブラリを作って、走査→判定→出力を確かめる</summary>
public sealed class PipelineTests : IDisposable
{
    const string ImageItem = "YukkuriMovieMaker.Project.Items.ImageItem, YukkuriMovieMaker";
    const string SceneItem = "YukkuriMovieMaker.Project.Items.SceneItem, YukkuriMovieMaker";
    const string VoiceItem = "YukkuriMovieMaker.Project.Items.VoiceItem, YukkuriMovieMaker";

    readonly string dir = Path.Combine(Path.GetTempPath(), "mm-test-" + Guid.NewGuid().ToString("N"));
    readonly string ymmp;
    readonly string lib;

    public PipelineTests()
    {
        Directory.CreateDirectory(dir);
        lib = Path.Combine(dir, "素材.library");
        Directory.CreateDirectory(lib);
        File.WriteAllText(Path.Combine(lib, "metadata.json"), """{"folders":[{"id":"F1","name":"BGM","children":[{"id":"F2","name":"蒲鉾さちこ様","children":[]}]}]}""");
        AddEagle("AAA", "教室@みんちりえ", "", "", [], []);
        AddEagle("BBB", "淡い星の背景  OKUMONO (4)", "https://sozaino.site/x.png", "", [], []);
        AddEagle("CCC", "冬の訪れ", "", "", [], ["F2"]);

        var items = new object[]
        {
            Item(EagleFile("AAA", "教室@みんちりえ.png"), 0),
            Item(EagleFile("BBB", "淡い星の背景  OKUMONO (4).png"), 1),
            Item(Path.Combine(dir, "98765.png"), 2),
            Item(Path.Combine(dir, "hidden_im1111111@誰か.png"), 3, hidden: true),
            new Dictionary<string, object> { ["$type"] = SceneItem, ["SceneId"] = "s1", ["Layer"] = 4 },
            new Dictionary<string, object> { ["$type"] = "YukkuriMovieMaker.Project.Items.AudioItem, YukkuriMovieMaker", ["FilePath"] = EagleFile("CCC", "冬の訪れ.mp3"), ["Layer"] = 5 },
            new Dictionary<string, object> { ["$type"] = VoiceItem, ["CharacterName"] = "ささら", ["Layer"] = 6 },
            new Dictionary<string, object> { ["$type"] = VoiceItem, ["CharacterName"] = "かのん", ["Layer"] = 7 },
        };
        var project = new
        {
            Timelines = new object[]
            {
                new { ID = "main", Name = "メイン", Items = items },
                new { ID = "s1", Name = "シーン1", Items = new[] { Item(Path.Combine(dir, "nc123456_使う素材@作者A.png"), 0) } },
                new { ID = "s2", Name = "シーン2", Items = new[] { Item(Path.Combine(dir, "im7654321_流用の残り@作者B.png"), 0) } },
            },
            Characters = new object[]
            {
                new { Name = "ささら", Voice = new { API = "CeVIO AI", Arg = "さとうささら" }, CustomVoiceIsEnabled = false },
                // カスタムボイス: YMM4 の音声設定（CeVIO AI）は生成元とは限らない
                new { Name = "かのん", Voice = new { API = "CeVIO AI", Arg = "すずきつづみ" }, CustomVoiceIsEnabled = true },
                new { Name = "出番なし", Voice = new { API = "VOICEVOX", Arg = "x" }, CustomVoiceIsEnabled = false },
            },
        };
        ymmp = Path.Combine(dir, "test.ymmp");
        File.WriteAllText(ymmp, JsonSerializer.Serialize(project));
    }

    public void Dispose() => Directory.Delete(dir, recursive: true);

    static Dictionary<string, object> Item(string path, int layer, bool hidden = false) =>
        new() { ["$type"] = ImageItem, ["FilePath"] = path, ["Layer"] = layer, ["IsHidden"] = hidden };

    string EagleFile(string id, string name) => Path.Combine(lib, "images", id + ".info", name);

    void AddEagle(string id, string name, string url, string annotation, string[] tags, string[] folders)
    {
        var d = Path.Combine(lib, "images", id + ".info");
        Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(d, "metadata.json"), JsonSerializer.Serialize(new { id, name, url, annotation, tags, folders }));
    }

    CreditConfig Config() => new()
    {
        // この PC の YMM4 を拾わないよう、関連付け・起動中のプロセスからは探さない
        Ymm4Directory = "",
        AutoDetectYmm4 = false,
        Sources =
        [
            new SourceRule { Name = "OKUMONO", Domains = ["sozaino.site"], TitleStrip = [@"\s*OKUMONO(\s*\(\d+\))?\s*$"], Display = DisplayMode.Summary },
            new SourceRule { Name = "みんちりえ" },
        ],
        Outputs = [new OutputProfile { Name = "YT", File = "yt.txt", AuthorPrefix = "＠" }],
    };

    static ResolvedMaterial Find(PipelineResult r, string fileNamePart) =>
        r.Materials.Single(m => Path.GetFileName(m.Source.Key).Contains(fileNamePart));

    [Fact]
    public void Eagleの無い素材に手で入れたURLで配布元ルールのドメインと照合する()
    {
        var config = Config();
        var file = Path.Combine(dir, "98765.png");
        config.Overrides[file] = new MaterialOverride { Url = "https://www.example.com/photo/nc9999999.html" };
        config.Sources.Add(new SourceRule { Name = "素材配布元A", Domains = ["example.com"] });

        var m = Find(CreditPipeline.Run(config, ymmp), "98765");

        Assert.Equal("素材配布元A", m.Author);
        Assert.Equal("https://www.example.com/photo/nc9999999.html", m.Url);
        Assert.Contains("URL:上書き", m.Evidence);
        Assert.Contains("nc9999999", m.ContentIds);
    }

    [Fact]
    public void プロジェクトごとに選んだシーンの素材は使用扱いになりメインからの使用と区別できる()
    {
        var config = Config();
        config.Projects.Add(new ProjectRule { ProjectPattern = ymmp, AlwaysUsedTimelines = ["シーン2"] });

        var r = CreditPipeline.Run(config, ymmp);

        Assert.Equal(ResolveStatus.Resolved, Find(r, "流用の残り").Status);
        Assert.Contains("im7654321", r.IdList);
        var scenes = r.Scan.Timelines.ToDictionary(t => t.Name);
        Assert.True(scenes["メイン"].IsMain);
        Assert.True(scenes["シーン1"].UsedFromMain);
        Assert.True(scenes["シーン2"].IsUsed);
        Assert.False(scenes["シーン2"].UsedFromMain);

        // 別のプロジェクトには効かない
        Assert.Empty(config.AlwaysUsedTimelinesFor(Path.Combine(dir, "other.ymmp")));
    }

    [Fact]
    public void メインから呼ばれないシーンと非表示アイテムは未使用として除外される()
    {
        var r = CreditPipeline.Run(Config(), ymmp);

        Assert.Equal(ResolveStatus.Resolved, Find(r, "使う素材").Status);
        Assert.StartsWith("未使用(シーン2)", Find(r, "流用の残り").ExcludeReason);
        Assert.Equal(ResolveStatus.Excluded, Find(r, "hidden").Status);
        Assert.DoesNotContain("im7654321", r.IdList);
        Assert.DoesNotContain("im1111111", r.IdList);
        Assert.Contains("nc123456", r.IdList);
    }

    [Fact]
    public void EagleのURL_名前の作者_様付きフォルダから作者を判定する()
    {
        var r = CreditPipeline.Run(Config(), ymmp);

        var okumono = Find(r, "淡い星");
        Assert.Equal("OKUMONO", okumono.Author);
        Assert.Equal("淡い星の背景", okumono.Title);
        Assert.Equal("みんちりえ", Find(r, "教室").Author);
        Assert.Equal("蒲鉾さちこ", Find(r, "冬の訪れ").Author);
        Assert.Equal(ResolveStatus.Unrecorded, Find(r, "98765").Status);
    }

    [Fact]
    public void 出力先ごとの記号で作者名を区切り_未記録は載らない()
    {
        var text = CreditPipeline.Run(Config(), ymmp).Texts[0].Text;

        Assert.Contains("・教室＠みんちりえ", text);
        Assert.Contains("・使う素材(nc123456)＠作者A", text);
        Assert.DoesNotContain("98765", text);
        Assert.DoesNotContain("@", text, StringComparison.Ordinal);
    }

    [Fact]
    public void 見出し表記では作者の下に素材が並び_分類の末尾に置かれる()
    {
        var config = Config();
        config.Sources.Add(new SourceRule { Name = "作者A", Display = DisplayMode.Grouped });
        var text = CreditPipeline.Run(config, ymmp).Texts[0].Text;

        Assert.Contains("作者A\n・使う素材(nc123456)", text);
        var image = text[text.IndexOf("画像\n", StringComparison.Ordinal)..];
        Assert.EndsWith("作者A\n・使う素材(nc123456)", image.Split("\n\n")[0]);
    }

    [Fact]
    public void 文字数を超えると短縮するが_allowShortenがfalseの作者は残す()
    {
        var config = Config();
        config.Sources.Add(new SourceRule { Name = "作者A", AllowShorten = false });
        config.Outputs = [new OutputProfile { Name = "短い", File = "x.txt", MaxLength = 10 }];
        var t = CreditPipeline.Run(config, ymmp).Texts[0];

        Assert.Contains("・使う素材(nc123456)@作者A", t.Text);
        Assert.DoesNotContain(t.Shortened, s => s.Contains("作者A"));
    }

    [Fact]
    public void アプリの編集_上書きとプロジェクト単位の採用除外が反映される()
    {
        var configPath = Path.Combine(dir, "config.json");
        Config().Save(configPath);
        var store = new ConfigStore(configPath);
        store.Load();

        var before = CreditPipeline.Run(store.Load(), ymmp);
        var unrecorded = Find(before, "98765");
        var used = Find(before, "使う素材");

        store.SetOverride(unrecorded.OverrideKey, new MaterialOverride { Author = "写真の人" });
        store.SetDecision(ymmp, used.OverrideKey, ProjectDecision.Exclude);
        store.SaveEdits();

        // 保存したものを読み直しても反映される
        var reloaded = new ConfigStore(configPath);
        var after = CreditPipeline.Run(reloaded.Load(), ymmp);
        Assert.Equal("写真の人", Find(after, "98765").Author);
        Assert.Equal(ResolveStatus.Resolved, Find(after, "98765").Status);
        Assert.Equal("プロジェクトで除外", Find(after, "使う素材").ExcludeReason);
        Assert.DoesNotContain("nc123456", after.IdList);

        // 未使用シーンの素材も「載せる」で出力できる
        reloaded.SetDecision(ymmp, Find(after, "流用の残り").OverrideKey, ProjectDecision.Include);
        reloaded.SaveEdits();
        var included = CreditPipeline.Run(new ConfigStore(configPath).Load(), ymmp);
        Assert.Equal(ResolveStatus.Resolved, Find(included, "流用の残り").Status);
        Assert.Contains("im7654321", included.IdList);
    }

    [Fact]
    public void カスタムボイスは合成音声ソフト不明になり_キャラクターの上書きで埋まる()
    {
        var r = CreditPipeline.Run(Config(), ymmp);
        Assert.Equal(["ささら", "かのん"], r.Cast.Select(c => c.Member.CharacterName));
        var kanon = r.Cast.Single(c => c.Member.CharacterName == "かのん");
        Assert.True(kanon.NeedsInput);
        Assert.Equal("かのん", kanon.DisplayName);

        var config = Config();
        config.Cast["かのん"] = new CastOverride { Engine = "A.I.VOICE2", VoiceName = "唯世かのん" };
        config.Cast["ささら"] = new CastOverride { Exclude = true };
        var text = CreditPipeline.Run(config, ymmp).Texts[0].Text;
        Assert.Contains("キャスト\n・A.I.VOICE2 唯世かのん\n\n", text);
        Assert.DoesNotContain("さとうささら", text);
    }

    [Fact]
    public void 共通記入欄はクレジット文の前に付き_合計が概要欄の上限に収まるよう短縮される()
    {
        var config = Config();
        config.Sources.Add(new SourceRule { Name = "作者A" });
        config.Outputs = [new OutputProfile { Name = "N", File = "n.txt", MaxLength = 1000, TotalMaxLength = 120 }];
        var full = CreditPipeline.Run(config, ymmp).Texts[0];
        Assert.Equal(full.Length, full.TotalLength);

        config.Projects.Add(new ProjectRule { ProjectPattern = ymmp, CommonText = new string('説', 60) });
        var t = CreditPipeline.Run(config, ymmp).Texts[0];
        Assert.StartsWith(new string('説', 60) + "\n\nクレジット表記", t.Combined);
        Assert.Equal(t.CommonLength + 2 + t.Length, t.TotalLength);
        Assert.True(t.TotalLength <= 120 || t.Shortened.Count > 0);
        Assert.True(t.Length < full.Length);
    }

    [Fact]
    public void キャラクターの上書きと共通記入欄はedits_jsonに保存される()
    {
        var configPath = Path.Combine(dir, "config.json");
        Config().Save(configPath);
        var store = new ConfigStore(configPath);
        store.Load();
        store.SetCast("かのん", new CastOverride { Engine = "VoiSona Talk" });
        store.SetCommonText(ymmp, "動画の説明");
        store.SaveEdits();

        var r = CreditPipeline.Run(new ConfigStore(configPath).Load(), ymmp);
        Assert.Equal("VoiSona Talk", r.Cast.Single(c => c.Member.CharacterName == "かのん").Engine);
        Assert.Equal("動画の説明", r.CommonText);
        Assert.StartsWith("動画の説明\n\n", r.Texts[0].Combined);
    }
}
