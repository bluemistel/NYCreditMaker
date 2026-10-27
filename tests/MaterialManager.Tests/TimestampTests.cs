using MaterialManager.Core;

namespace MaterialManager.Tests;

/// <summary>タイムスタンプの入力補助（ニコニコは #mm:ss、YouTube は mm:ss で共通記入欄の後に入れる）</summary>
public sealed class TimestampTests
{
    [Theory]
    [InlineData("0:00:01", 0, 0, 1)]
    [InlineData("1:02:03", 1, 2, 3)]
    [InlineData("2:30", 0, 2, 30)]
    [InlineData("45", 0, 0, 45)]
    [InlineData(" 0：01：00 ", 0, 1, 0)]
    public void 時刻は時分秒_分秒_秒のどれでも読める(string text, int h, int m, int s) =>
        Assert.Equal(new TimeSpan(h, m, s), Timestamps.Parse(text));

    [Theory]
    [InlineData("")]
    [InlineData("1:60")]
    [InlineData("a:00")]
    [InlineData("1:2:3:4")]
    public void 読めない時刻はnull(string text) => Assert.Null(Timestamps.Parse(text));

    [Fact]
    public void 出力先ごとの書き方にする()
    {
        Assert.Equal("#00:01", Timestamps.Format(TimeSpan.FromSeconds(1), TimestampStyle.Niconico));
        Assert.Equal("#62:03", Timestamps.Format(new TimeSpan(1, 2, 3), TimestampStyle.Niconico));
        Assert.Equal("00:01", Timestamps.Format(TimeSpan.FromSeconds(1), TimestampStyle.YouTube));
        Assert.Equal("1:02:03", Timestamps.Format(new TimeSpan(1, 2, 3), TimestampStyle.YouTube));
    }

    [Fact]
    public void 初期値は3行で読めない行は概要欄に入れない()
    {
        var entries = Timestamps.Defaults();
        Assert.Equal(["0:00:00", "0:01:00", "0:02:00"], entries.Select(e => e.Time));
        Assert.Equal("#00:00 チャプター1\n#01:00 チャプター2\n#02:00 チャプター3", Timestamps.Render(entries, TimestampStyle.Niconico));
        Assert.Equal("00:00 チャプター1\n01:00 チャプター2\n02:00 チャプター3", Timestamps.Render(entries, TimestampStyle.YouTube));

        entries.Add(new TimestampEntry { Time = "abc", Label = "読めない" });
        Assert.DoesNotContain("読めない", Timestamps.Render(entries, TimestampStyle.YouTube));
    }

    [Fact]
    public void YouTubeのチャプターの条件を確認する()
    {
        // 初期値はそのまま YouTube のチャプターの条件を満たす
        Assert.Empty(Timestamps.Check(Timestamps.Defaults()));
        Assert.Contains(Timestamps.Check([new() { Time = "0:01" }, new() { Time = "1:00" }, new() { Time = "2:00" }]), p => p.Contains("0:00:00"));

        Assert.Empty(Timestamps.Check([new() { Time = "0:00" }, new() { Time = "1:00" }, new() { Time = "2:00" }]));
        Assert.Contains(Timestamps.Check([new() { Time = "0:00" }, new() { Time = "1:00" }]), p => p.Contains("3つ以上"));
        Assert.Contains(Timestamps.Check([new() { Time = "0:00" }, new() { Time = "0:05" }, new() { Time = "1:00" }]), p => p.Contains("10秒"));
        Assert.Contains(Timestamps.Check([new() { Time = "0:00" }, new() { Time = "2:00" }, new() { Time = "1:00" }]), p => p.Contains("順に"));
    }

    [Fact]
    public void 有効にすると共通記入欄の後に入り合計文字数と短縮に含める()
    {
        var builder = new CreditBuilder(new CreditConfig());
        List<CreditLine> lines = [new() { Category = "画像", Title = "素材名1", Author = "素材配布元A", ContentIds = ["nc9999999"] }];
        var nico = new OutputProfile { Name = "ニコニコ", File = "n.txt" };
        var youtube = new OutputProfile { Name = "YouTube", File = "y.txt" };

        var n = builder.BuildText(lines, [], nico, "動画の説明", Timestamps.Defaults());
        var y = builder.BuildText(lines, [], youtube, "", Timestamps.Defaults());

        Assert.StartsWith("動画の説明\n\n#00:00 チャプター1\n#01:00 チャプター2\n#02:00 チャプター3\n\nクレジット表記", n.Combined);
        Assert.StartsWith("00:00 チャプター1\n", y.Combined);
        Assert.Equal(n.CommonLength + n.SeparatorLength + n.TimestampLength + n.SeparatorLength + n.Length, n.TotalLength);

        // 無効（null）なら入れない
        Assert.Equal("", builder.BuildText(lines, [], nico, "動画の説明").TimestampText);
    }

    [Fact]
    public void プロジェクトごとに保存し保存が無ければ初期値()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mm-ts-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ConfigStore(Path.Combine(dir, "config.json"));
            store.EnsureCreated(Path.Combine(dir, DefaultConfig.FileName));
            var project = @"C:\動画\作品1.ymmp";
            var (enabled, entries) = store.GetTimestamps(project);
            Assert.False(enabled);
            Assert.Equal(3, entries.Count);

            store.SetTimestamps(project, true, [new() { Time = " 0:00 ", Label = " オープニング " }]);
            store.SaveEdits();
            var reloaded = new ConfigStore(store.ConfigPath);
            var config = reloaded.Load();
            var saved = reloaded.GetTimestamps(project);
            Assert.True(saved.Enabled);
            Assert.Equal("0:00", saved.Entries.Single().Time);
            Assert.Equal("オープニング", saved.Entries.Single().Label);
            Assert.True(config.Projects.Single().TimestampsEnabled);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
