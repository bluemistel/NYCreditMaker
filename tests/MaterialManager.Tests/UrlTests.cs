using MaterialManager.Core;

namespace MaterialManager.Tests;

/// <summary>表記方式「制作者［URL］」「制作者＋URL」と、素材の URL の上書き・配布元ルールへの反映</summary>
public sealed class UrlTests
{
    static readonly OutputProfile Profile = new() { Name = "YT", File = "yt.txt" };

    static CreditLine Line(string title, string author, string? url) =>
        new() { Category = "画像", Title = title, Author = author, Url = url };

    [Fact]
    public void 制作者とURLを1行で出しURLはサイトのトップにする()
    {
        var config = new CreditConfig { DefaultDisplay = DisplayMode.AuthorUrl };
        var text = new CreditBuilder(config).BuildText(
            [Line("素材名1", "素材配布元A", "https://www.example.com/photo/12345.html"), Line("素材名2", "素材配布元A", null)], [], Profile).Text;

        Assert.Contains("画像\n・素材配布元A［ https://www.example.com ］", text);
        Assert.DoesNotContain("素材名1", text);
    }

    [Fact]
    public void 制作者の次の行にURLを出し配布元ルールのURLを優先する()
    {
        var config = new CreditConfig
        {
            Sources = [new SourceRule { Name = "素材配布元B", Display = DisplayMode.AuthorUrlLines, Url = "https://example.net/" }],
        };
        var text = new CreditBuilder(config).BuildText([Line("素材名3", "素材配布元B", "https://other.example.org/a.html")], [], Profile).Text;

        Assert.Contains("・素材配布元B\nhttps://example.net/", text);
    }

    [Fact]
    public void URLが分からなければ制作者名だけにする()
    {
        var config = new CreditConfig { DefaultDisplay = DisplayMode.AuthorUrl };
        var text = new CreditBuilder(config).BuildText([Line("素材名1", "素材配布元C", null)], [], Profile).Text;
        Assert.Contains("画像\n・素材配布元C", text);
        Assert.DoesNotContain("［", text);
    }

    [Fact]
    public void 文字数が足りなければURLを外して制作者名だけにする()
    {
        var config = new CreditConfig { DefaultDisplay = DisplayMode.AuthorUrl };
        var profile = new OutputProfile { Name = "N", File = "n.txt", MaxLength = 15 };
        var t = new CreditBuilder(config).BuildText([Line("素材名1", "素材配布元A", "https://example.com/a")], [], profile);

        Assert.DoesNotContain("example.com", t.Text);
        Assert.Contains("画像/素材配布元A→作者名のみ", t.Shortened);
    }

    [Fact]
    public void URLを配布元ルールに反映するとドメインとクレジットのURLが入る()
    {
        var config = new CreditConfig();

        var r = SourceUrlReflector.Reflect(config, "素材配布元A", "https://www.example.com/photo/1.html")!;

        Assert.True(r.CreatedRule);
        Assert.Equal("example.com", r.AddedDomain);
        Assert.Equal(["example.com"], config.Sources.Single().Domains);
        Assert.Equal("https://www.example.com", config.Sources.Single().Url);

        // 2回目: 同じドメインは足さず、手で決めた URL は上書きしない
        config.Sources.Single().Url = "https://example.com/top";
        var again = SourceUrlReflector.Reflect(config, "素材配布元A", "https://sub.example.com/2.html")!;
        Assert.False(again.CreatedRule);
        Assert.Null(again.AddedDomain);
        Assert.False(again.SetUrl);
        Assert.Equal("https://example.com/top", config.Sources.Single().Url);
    }

    [Fact]
    public void 別名で登録済みのルールに反映し多くの作者が使うサイトのドメインは追加しない()
    {
        var config = new CreditConfig { Sources = [new SourceRule { Name = "素材配布元B", Aliases = ["配布元B"] }] };

        var r = SourceUrlReflector.Reflect(config, "配布元B", "https://booth.pm/ja/items/123")!;

        Assert.False(r.CreatedRule);
        Assert.True(r.SkippedSharedHost);
        Assert.Empty(config.Sources.Single().Domains);
        // 共有サイトでは作者のページそのものをクレジットの URL にする
        Assert.Equal("https://booth.pm/ja/items/123", config.Sources.Single().Url);

        // 作者ごとのサブドメインは追加する
        Assert.Equal("haifumoto.booth.pm", SourceUrlReflector.Reflect(config, "配布元B", "https://haifumoto.booth.pm/")!.AddedDomain);
        Assert.Null(SourceUrlReflector.Reflect(config, "配布元B", "ftp://example.com/x"));
    }

    [Theory]
    [InlineData("https://www.ac-illust.com/main/detail.php?id=1")]
    [InlineData("https://www.photo-ac.com/main/detail.php?id=1")]
    [InlineData("https://video-ac.com/video/1")]
    [InlineData("https://opentracks.com/ja/music/1")]
    [InlineData("https://pixabay.com/ja/photos/1/")]
    public void AC系や投稿サイトのドメインは作者のルールに追加しない(string url)
    {
        var config = new CreditConfig();
        var r = SourceUrlReflector.Reflect(config, "作者X", url)!;
        Assert.True(r.SkippedSharedHost);
        Assert.Empty(config.Sources.Single().Domains);
    }

    [Fact]
    public void サイト名のルールに反映するときはサイトのトップをURLにする()
    {
        // 既定の「イラストAC」はサイト自体を作者として載せるルール（ドメイン ac-illust.com を持つ）
        var config = DefaultConfig.Create();
        var r = SourceUrlReflector.Reflect(config, "イラストAC", "https://www.ac-illust.com/main/detail.php?id=123")!;

        Assert.Null(r.AddedDomain);
        Assert.Equal("https://www.ac-illust.com", config.Sources.Single(s => s.Name == "イラストAC").Url);
    }
}
