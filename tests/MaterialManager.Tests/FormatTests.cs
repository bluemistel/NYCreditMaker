using MaterialManager.Core;

namespace MaterialManager.Tests;

/// <summary>クレジット文の書式（分類の見出し・表記方式「作品IDのみ」）</summary>
public sealed class FormatTests
{
    static readonly OutputProfile Profile = new() { Name = "YT", File = "yt.txt" };

    static CreditLine Line(string category, string title, string? author, params string[] ids) =>
        new() { Category = category, Title = title, Author = author, ContentIds = [.. ids] };

    [Fact]
    public void 既定の書式は作品IDを括弧で囲み複数ならスペースで区切る()
    {
        // ニコニコの概要欄は「素材名_nc123」だと作品IDのリンクにならないため
        var f = new FormatSettings();
        Assert.Equal("素材名(nc9999999)@配布元", CreditBuilder.Fill(f.Item, "素材名", ["nc9999999"], "配布元", "@"));
        Assert.Equal("素材名(nc9999999 im9999998)@配布元", CreditBuilder.Fill(f.Item, "素材名", ["nc9999999", "im9999998"], "配布元", "@"));
        Assert.Equal("素材名@配布元", CreditBuilder.Fill(f.Item, "素材名", [], "配布元", "@"));
        Assert.Equal("素材名(nc9999999)", CreditBuilder.Fill(f.GroupItem, "素材名", ["nc9999999"], null, "@"));
    }

    [Fact]
    public void 分類の見出しに記号を付けられる()
    {
        var config = new CreditConfig { Format = { CategoryHeader = "■{category}" } };
        var text = new CreditBuilder(config).BuildText([Line("画像", "教室", "みんちりえ", "nc295951")], ["CeVIO AI ささら"], Profile).Text;

        Assert.Contains("■キャスト\n・CeVIO AI ささら", text);
        Assert.Contains("■画像\n・教室(nc295951)@みんちりえ", text);
    }

    [Fact]
    public void 作品IDのみは分類ごとに1行にまとめIDの無い素材は作者名だけ載せる()
    {
        var config = new CreditConfig { DefaultDisplay = DisplayMode.IdsOnly };
        List<CreditLine> lines =
        [
            Line("画像", "教室", "みんちりえ", "nc295951"),
            Line("画像", "廊下", "みんちりえ", "nc485831"),
            Line("画像", "マイク", "Sotheiフリー素材"),
            Line("画像", "背景", null, "nc267767"),
            Line("動画", "エフェクト", "OKUMONO", "nc481935"),
        ];

        var text = new CreditBuilder(config).BuildText(lines, [], Profile).Text;

        // IDは作品名順（廊下→教室）。作者不明の素材のIDも同じ行にまとめる
        Assert.Contains("画像\n・Sotheiフリー素材\n・nc485831 nc295951 nc267767", text);
        Assert.Contains("動画\n・nc481935", text);
        Assert.DoesNotContain("教室", text, StringComparison.Ordinal);
    }

    [Fact]
    public void 作品IDのみは配布元ごとにも指定でき短縮の対象にしない()
    {
        var config = new CreditConfig
        {
            Sources = [new SourceRule { Name = "みんちりえ", Display = DisplayMode.IdsOnly }],
        };
        List<CreditLine> lines =
        [
            Line("画像", "教室", "みんちりえ", "nc295951"),
            Line("画像", "廊下", "みんちりえ", "nc485831"),
            Line("画像", "マイク", "Sotheiフリー素材"),
        ];
        var profile = new OutputProfile { Name = "N", File = "n.txt", MaxLength = 5 };

        var t = new CreditBuilder(config).BuildText(lines, [], profile);

        Assert.Contains("・nc485831 nc295951", t.Text);
        Assert.Contains("・マイク@Sotheiフリー素材", t.Text);
        Assert.DoesNotContain(t.Shortened, s => s.Contains("みんちりえ"));
    }
}
