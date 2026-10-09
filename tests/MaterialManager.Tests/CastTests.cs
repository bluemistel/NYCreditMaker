using MaterialManager.Core;

namespace MaterialManager.Tests;

/// <summary>キャスト欄（規約の表記・キャラクター自体の作品ID）</summary>
public sealed class CastTests
{
    static readonly List<CastMember> Members =
    [
        new("ささら", "CeVIO AI", "さとうささら", 10),
        new("ひまり", "VOICEVOX", "冥鳴ひまり", 8),
        new("つづみ", "CeVIO AI", "すずきつづみ", 6),
        new("湊音", "CeVIO AI", "双葉湊音", 4),
    ];

    static CreditConfig Config() => new()
    {
        Cast =
        {
            ["ひまり"] = new CastOverride { CreditText = "VOICEVOX:冥鳴ひまり" },
            ["湊音"] = new CastOverride { ContentIds = ["nc310893"] },
        },
    };

    [Fact]
    public void 規約の表記があるキャラクターはその文をそのまま1行で載せる()
    {
        var cast = new CreditBuilder(Config()).BuildCast(Members);

        Assert.Equal(["CeVIO AI さとうささら/すずきつづみ/双葉湊音", "VOICEVOX:冥鳴ひまり"], cast);
    }

    [Fact]
    public void 規約の表記があれば合成音声ソフトが不明でも要入力にしない()
    {
        var config = new CreditConfig { Cast = { ["ボイス"] = new CastOverride { CreditText = "VOICEVOX:ずんだもん" } } };
        var entry = new CreditBuilder(config).ResolveCast([new CastMember("ボイス", "", "", 1, IsCustomVoice: true)]).Single();

        Assert.False(entry.NeedsInput);
    }

    [Fact]
    public void キャラクターの作品IDはクレジット文に出さず親作品IDの先頭に入れる()
    {
        var config = Config();
        var builder = new CreditBuilder(config);
        var entries = builder.ResolveCast(Members);
        var material = new ResolvedMaterial
        {
            Source = new ScannedMaterial { Kind = MaterialKind.File, Key = "C:\\x\\a.png", UseCount = 1 },
            Category = "画像",
            Title = "教室",
            Author = "みんちりえ",
            Status = ResolveStatus.Resolved,
            UnitKey = "C:\\x\\a.png",
            OverrideKey = "C:\\x\\a.png",
        };
        material.ContentIds.Add("nc295951");

        Assert.Equal("nc310893 nc295951", builder.BuildIdList([material], "p.ymmp", entries));

        var text = builder.BuildText(builder.BuildLines([material], "p.ymmp"), builder.BuildCast(Members), config.Outputs[0]).Text;
        Assert.DoesNotContain("nc310893", text, StringComparison.Ordinal);
    }

    [Fact]
    public void キャスト欄から外したキャラクターの作品IDは入れない()
    {
        var config = Config();
        config.Cast["湊音"].Exclude = true;
        var builder = new CreditBuilder(config);

        Assert.Equal("", builder.BuildIdList([], "p.ymmp", builder.ResolveCast(Members)));
    }

    [Fact]
    public void 規約の表記と作品IDだけでも上書きとして保存する()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mm-cast-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ConfigStore(Path.Combine(dir, "config.json"));
            store.SetCast("ひまり", new CastOverride { CreditText = "VOICEVOX:冥鳴ひまり" });
            store.SetCast("湊音", new CastOverride { ContentIds = ["nc310893"] });
            store.SetCast("ささら", new CastOverride { ContentIds = [] });

            Assert.Equal(["ひまり", "湊音"], store.Edits.Cast.Keys.Order());
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
