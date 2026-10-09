using MaterialManager.Core;

namespace MaterialManager.Tests;

/// <summary>出力先ごとの文字数の数え方（ニコニコは改行を &lt;br&gt; に変換してから数える）</summary>
public sealed class CharacterCountTests
{
    static OutputProfile Nico => new CreditConfig().Outputs.Single(o => o.Name == "ニコニコ");
    static OutputProfile YouTube => new CreditConfig().Outputs.Single(o => o.Name == "YouTube");

    [Fact]
    public void ニコニコは改行を4文字として数える()
    {
        // 改行を1文字として 1156 文字、改行 64 個の概要欄が、ニコニコの投稿画面では 1348 文字と表示された
        var text = string.Join("\n", Enumerable.Repeat("あ", 65)) + new string('い', 1156 - 65 - 64);
        Assert.Equal(1156, CreditBuilder.Count(text));
        Assert.Equal(1348, Nico.Count(text));
        Assert.Equal(1156, YouTube.Count(text));
    }

    [Fact]
    public void ニコニコはアンパサンドと山括弧を文字参照として数える()
    {
        // 投稿画面で & < > は &amp; &lt; &gt; に変換されていた
        Assert.Equal(5 + 1 + 4 + 1 + 4, Nico.Count("&、<、>"));
        Assert.Equal(5, YouTube.Count("&、<、>"));
        Assert.Equal("ふたば(はし＆たち)".Length, Nico.Count("ふたば(はし＆たち)"));
    }

    [Fact]
    public void CRLFも改行1つとして数える()
    {
        Assert.Equal(Nico.Count("a\nb\n"), Nico.Count("a\r\nb\r\n"));
        Assert.Equal(10, Nico.Count("a\r\nb\r\n"));
        Assert.Equal(4, YouTube.Count("a\r\nb\r\n"));
    }

    [Fact]
    public void 数え方が未指定なら出力先の名前から決める()
    {
        Assert.True(new OutputProfile { Name = "ニコニコ動画", File = "a.txt" }.EffectiveCountAsHtml);
        Assert.True(new OutputProfile { Name = "N", File = "credit_nico.txt" }.EffectiveCountAsHtml);
        Assert.False(new OutputProfile { Name = "YouTube", File = "yt.txt" }.EffectiveCountAsHtml);
        Assert.False(new OutputProfile { Name = "ニコニコ", File = "a.txt", CountAsHtml = false }.EffectiveCountAsHtml);
    }

    [Fact]
    public void 共通記入欄と区切りも改行込みで上限に数える()
    {
        var config = new CreditConfig();
        var lines = Enumerable.Range(1, 30)
            .Select(i => new CreditLine { Category = "画像", Title = $"素材{i}", Author = "作者", ContentIds = [$"im{1000000 + i}"] })
            .ToList();
        var profile = new OutputProfile { Name = "ニコニコ", File = "n.txt", TotalMaxLength = 200 };
        var common = "1行目\n2行目\n3行目";

        var t = new CreditBuilder(config).BuildText(lines, [], profile, common);

        Assert.Equal(3 + 4 + 3 + 4 + 3, t.CommonLength);
        Assert.Equal(8, t.SeparatorLength);
        Assert.Equal(t.CommonLength + t.SeparatorLength + t.Length, t.TotalLength);
        Assert.True(t.TotalLength <= 200, $"合計 {t.TotalLength} 文字");
        Assert.NotEmpty(t.Shortened);
    }
}
