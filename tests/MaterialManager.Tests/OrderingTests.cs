using MaterialManager.Core;

namespace MaterialManager.Tests;

/// <summary>一覧の ↑↓ による手動の並べ替え（クレジット文の並びにも反映）</summary>
public sealed class OrderingTests
{
    static readonly OutputProfile Profile = new() { Name = "YT", File = "yt.txt" };

    static ResolvedMaterial Material(string key, string category, string title, string? author, string id)
    {
        var m = new ResolvedMaterial
        {
            Source = new ScannedMaterial { Kind = MaterialKind.File, Key = key, UseCount = 1 },
            Category = category,
            Title = title,
            Author = author,
            Status = author is null ? ResolveStatus.Unresolved : ResolveStatus.Resolved,
            UnitKey = key,
            OverrideKey = key,
        };
        m.ContentIds.Add(id);
        return m;
    }

    static readonly List<ResolvedMaterial> Materials =
    [
        Material("a1", "画像", "素材A1", "配布元A", "nc9999991"),
        Material("a2", "画像", "素材A2", "配布元A", "nc9999992"),
        Material("b1", "画像", "素材B1", "配布元B", "nc9999993"),
        Material("c1", "動画", "素材C1", "配布元C", "nc9999994"),
    ];

    static (CreditBuilder Builder, List<CreditOrderItem> Order, string Text) Build(params string[] order)
    {
        var config = new CreditConfig { CategoryOrder = ["画像", "動画"] };
        config.Projects.Add(new ProjectRule { ProjectPattern = "p.ymmp", Order = [.. order] });
        var builder = new CreditBuilder(config);
        var lines = builder.BuildLines(Materials, "p.ymmp");
        return (builder, builder.CreditOrder(lines), builder.BuildText(lines, [], Profile).Text);
    }

    static string Keys(List<CreditOrderItem> order) => string.Join(",", order.SelectMany(o => o.Keys));

    [Fact]
    public void 自動の並びは素材の多い制作者順で一覧とクレジット文が同じ順()
    {
        var (_, order, text) = Build();
        Assert.Equal("a1,a2,b1,c1", Keys(order));
        Assert.True(text.IndexOf("素材A2") < text.IndexOf("素材B1"));
    }

    [Fact]
    public void 同じ制作者の中では行どうしを入れ替える()
    {
        var (_, order, _) = Build();
        var moved = CreditOrdering.Move(order, "a2", -1)!;
        Assert.Equal(["a2", "a1", "b1", "c1"], moved);

        var (_, after, text) = Build([.. moved]);
        Assert.Equal("a2,a1,b1,c1", Keys(after));
        Assert.True(text.IndexOf("素材A2") < text.IndexOf("素材A1"));
    }

    [Fact]
    public void 隣が別の制作者ならまとまりごと入れ替える()
    {
        var (_, order, _) = Build();
        // 配布元B の行を上へ → 配布元A のまとまり（2行）の前に出る
        var moved = CreditOrdering.Move(order, "b1", -1)!;
        Assert.Equal(["b1", "a1", "a2", "c1"], moved);

        var (_, after, text) = Build([.. moved]);
        Assert.Equal("b1,a1,a2,c1", Keys(after));
        Assert.True(text.IndexOf("素材B1") < text.IndexOf("素材A1"));
    }

    [Fact]
    public void 分類をまたいでは動かせない()
    {
        var (_, order, _) = Build();
        Assert.False(CreditOrdering.CanMove(order, "c1", -1));
        Assert.False(CreditOrdering.CanMove(order, "b1", 1));
        Assert.False(CreditOrdering.CanMove(order, "a1", -1));
        Assert.True(CreditOrdering.CanMove(order, "a2", 1));
        Assert.Null(CreditOrdering.Move(order, "c1", -1));
    }

    [Fact]
    public void 手動の並びに無い新しい素材は分類の末尾に並ぶ()
    {
        // 並べ替えたあとに増えた素材（a2 は順位なし）
        var (_, order, _) = Build("b1", "a1", "c1");
        Assert.Equal("b1,a1,a2,c1", Keys(order));
    }

    [Fact]
    public void キャストも手動で並べられ同じソフトのキャラクターはまとまる()
    {
        var config = new CreditConfig();
        config.Projects.Add(new ProjectRule { ProjectPattern = "p.ymmp", CastOrder = ["かのん", "つづみ", "ささら"] });
        var builder = new CreditBuilder(config);
        var cast = builder.OrderCast(builder.ResolveCast(
        [
            new CastMember("ささら", "CeVIO AI", "さとうささら", 3),
            new CastMember("かのん", "A.I.VOICE2", "唯世かのん", 2),
            new CastMember("つづみ", "CeVIO AI", "すずきつづみ", 1),
        ]), "p.ymmp");

        Assert.Equal(["かのん", "つづみ", "ささら"], cast.Select(c => c.Member.CharacterName));
        Assert.Equal(["A.I.VOICE2 唯世かのん", "CeVIO AI すずきつづみ/さとうささら"], CreditBuilder.BuildCast(cast));

        // ささらを上へ → 同じ CeVIO AI のつづみと入れ替え。かのんの上へは、まとまりごと入れ替え
        var order = CreditBuilder.CastOrder(cast);
        Assert.Equal(["かのん", "ささら", "つづみ"], CreditOrdering.Move(order, "ささら", -1));
        Assert.Equal(["つづみ", "ささら", "かのん"], CreditOrdering.Move(order, "つづみ", -1));
    }

    [Fact]
    public void 並び順はプロジェクトごとに保存され空にすると自動に戻る()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mm-order-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ConfigStore(Path.Combine(dir, "config.json"));
            store.EnsureCreated(Path.Combine(dir, DefaultConfig.FileName));
            store.SetOrder(@"C:\動画\作品1.ymmp", ["b1", "a1"]);
            store.SetCastOrder(@"C:\動画\作品1.ymmp", ["かのん"]);
            store.SaveEdits();

            var reloaded = new ConfigStore(store.ConfigPath);
            var config = reloaded.Load();
            Assert.True(reloaded.HasOrder(@"C:\動画\作品1.ymmp"));
            Assert.Equal(["b1", "a1"], config.Projects.Single().Order);
            Assert.False(reloaded.HasOrder(@"C:\動画\作品2.ymmp"));

            reloaded.SetOrder(@"C:\動画\作品1.ymmp", []);
            reloaded.SetCastOrder(@"C:\動画\作品1.ymmp", []);
            Assert.False(reloaded.HasOrder(@"C:\動画\作品1.ymmp"));
            Assert.Empty(reloaded.Edits.Projects);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
