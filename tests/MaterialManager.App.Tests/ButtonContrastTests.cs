using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MaterialDesignThemes.Wpf;
using MaterialManager.App.Controls;
using Xunit.Abstractions;

namespace MaterialManager.App.Tests;

/// <summary>
/// ボタンの文字色と背景色のコントラスト（WCAG 2.1 AA: 通常の文字は 4.5:1 以上）。
/// 実際のテーマとスタイルを適用したコントロールから、解決後の色を取り出して測る。
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class ButtonContrastTests(WpfAppFixture wpf, ITestOutputHelper output)
{
    const double AA = 4.5;

    [Fact]
    public void アプリバーの文字は濃い青緑の背景で読める()
    {
        var (fg, bg) = wpf.Run(() =>
        {
            // 実際の画面と同じく、タイトル文字（色はアプリバーから継承）で測る
            var title = new TextBlock { Text = "NYくれじっとめーかー for YMM4" };
            var zone = Layout(new ColorZone { Mode = ColorZoneMode.PrimaryDark, Content = title });
            return (Solid(title.Foreground), Solid(zone.Background));
        });
        AssertReadable(fg, bg);
    }

    [Fact]
    public void アプリバーのボタンは濃い青緑の背景で読める()
    {
        var (fg, bg) = wpf.Run(() =>
        {
            var button = new Button { Style = Find<Style>("App.AppBarButton"), Content = "開く" };
            var zone = Layout(new ColorZone { Mode = ColorZoneMode.PrimaryDark, Content = button });
            return (Solid(button.Foreground), Solid(zone.Background));
        });
        AssertReadable(fg, bg);
    }

    [Fact]
    public void 塗りつぶしボタンの文字は青緑の上で読める()
    {
        var (fg, bg) = wpf.Run(() =>
        {
            var button = Layout(new Button { Style = Find<Style>("MaterialDesignRaisedButton"), Content = "上書きを保存" });
            return (Solid(button.Foreground), Solid(button.Background));
        });
        AssertReadable(fg, bg);
    }

    [Theory]
    [InlineData("MaterialDesignOutlinedButton")]
    [InlineData("MaterialDesignFlatButton")]
    public void 枠線ボタンと文字ボタンはカードの白の上で読める(string styleKey)
    {
        var (fg, bg) = wpf.Run(() =>
        {
            var button = Layout(new Button { Style = Find<Style>(styleKey), Content = "コピー" });
            return (Solid(button.Foreground), Solid(Find<Brush>("App.Brush.Card")));
        });
        AssertReadable(fg, bg);
    }

    [Fact]
    public void リンクはカードの白の上で読める()
    {
        var (fg, bg) = wpf.Run(() =>
        {
            var link = Layout(new LinkButton { Content = "nc295951 の配布ページ" });
            return (Solid(link.Foreground), Solid(Find<Brush>("App.Brush.Card")));
        });
        AssertReadable(fg, bg);
    }

    [Fact]
    public void コントラスト比の計算はWCAGの定義どおり()
    {
        Assert.Equal(21.0, Contrast(Colors.White, Colors.Black), 1);
        Assert.Equal(1.0, Contrast(Colors.White, Colors.White), 2);
        // MD パレットの Teal 500 に白文字は AA を満たさない（明るすぎる）
        Assert.True(Contrast(Colors.White, (Color)ColorConverter.ConvertFromString("#009688")) < AA);
    }

    [Fact]
    public void 青緑の上の文字は白にする()
    {
        // 数値上 AA を満たしても、青緑＋黒文字は沈んで見えるため白に統一する（UI ガイドライン）
        var colors = wpf.Run(() =>
        {
            var appBar = new Button { Style = Find<Style>("App.AppBarButton"), Content = "開く" };
            var zone = Layout(new ColorZone { Mode = ColorZoneMode.PrimaryDark, Content = appBar });
            var raised = Layout(new Button { Style = Find<Style>("MaterialDesignRaisedButton"), Content = "保存" });
            return new[] { Solid(zone.Foreground), Solid(appBar.Foreground), Solid(raised.Foreground) };
        });
        Assert.All(colors, c => Assert.Equal(Colors.White, c));
    }

    void AssertReadable(Color fg, Color bg)
    {
        var ratio = Contrast(fg, bg);
        output.WriteLine($"文字 {fg} / 背景 {bg}: {ratio:F2}:1");
        Assert.True(ratio >= AA, $"文字 {fg} / 背景 {bg} のコントラスト比 {ratio:F2}:1 が {AA}:1 未満");
    }

    static T Layout<T>(T element) where T : FrameworkElement
    {
        element.Measure(new Size(400, 100));
        element.Arrange(new Rect(0, 0, 400, 100));
        element.UpdateLayout();
        return element;
    }

    static T Find<T>(string key) => (T)Application.Current.FindResource(key);

    /// <summary>半透明の色は白い背景に重ねた色として扱う</summary>
    static Color Solid(Brush brush)
    {
        var c = Assert.IsType<SolidColorBrush>(brush, exactMatch: false).Color;
        if (c.A == 255) return c;
        var a = c.A / 255.0;
        byte Mix(byte v) => (byte)Math.Round(v * a + 255 * (1 - a));
        return Color.FromRgb(Mix(c.R), Mix(c.G), Mix(c.B));
    }

    /// <summary>WCAG 2.1 のコントラスト比</summary>
    static double Contrast(Color a, Color b)
    {
        static double Lum(Color c)
        {
            static double Ch(byte v)
            {
                var s = v / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        }
        var (l1, l2) = (Lum(a), Lum(b));
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }
}
