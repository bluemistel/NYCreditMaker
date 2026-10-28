using System.IO;
using MaterialManager.App.ViewModels;

namespace MaterialManager.App.Tests;

/// <summary>音声素材の試聴</summary>
[Collection(WpfCollection.Name)]
public sealed class AudioPlayerTests(WpfAppFixture wpf) : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "mm-audio-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }

    /// <summary>無音 1 秒の WAV（8kHz・8bit・モノラル）</summary>
    string Wav(string name)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name);
        const int rate = 8000;
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + rate); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate); w.Write((short)1); w.Write((short)8);
        w.Write("data"u8); w.Write(rate); w.Write(Enumerable.Repeat((byte)128, rate).ToArray());
        return path;
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(65.4, "1:05")]
    [InlineData(750, "12:30")]
    [InlineData(3723, "1:02:03")]
    public void 時間の表示(double seconds, string text) => Assert.Equal(text, AudioPlayer.Format(seconds));

    [Fact]
    public void 試聴できるのは存在する音声ファイルだけ()
    {
        var wav = Wav("音声.wav");
        File.WriteAllText(Path.Combine(dir, "画像.png"), "");
        Assert.True(AudioPlayer.CanPlay(wav));
        Assert.True(AudioPlayer.CanPlay(Path.ChangeExtension(wav, ".WAV")));
        Assert.False(AudioPlayer.CanPlay(Path.Combine(dir, "画像.png")));
        Assert.False(AudioPlayer.CanPlay(Path.Combine(dir, "無い.mp3")));
        Assert.False(AudioPlayer.CanPlay(null));
    }

    [Fact]
    public void 音声を選ぶと読み込み別の素材を選ぶと閉じる()
    {
        var wav = Wav("効果音.wav");
        var (loaded, name, time, closed, volume) = wpf.Run(() =>
        {
            var player = new AudioPlayer();
            player.Load(wav);
            var r = (player.IsAvailable, player.FileName, player.TimeText);
            player.Volume = 150;
            var v = player.Volume;
            player.Load(Path.Combine(dir, "画像.png"));
            var c = !player.IsAvailable;
            player.Close();
            return (r.IsAvailable, r.FileName, r.TimeText, c, v);
        });

        Assert.True(loaded);
        Assert.Equal("効果音.wav", name);
        Assert.StartsWith("0:00 / ", time);
        Assert.True(closed);
        Assert.Equal(100, volume);
    }
}
