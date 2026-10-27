using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using MaterialDesignThemes.Wpf;

namespace MaterialManager.App.Controls;

/// <summary>
/// 外部への移動を表すリンク（アイコン＋リンク文字＋任意のガイドテキスト）。
/// ボタンの見た目にせず、行き先が分かる文字で示すためのもの。見た目は Themes/AppTheme.xaml の既定スタイル。
/// </summary>
public class LinkButton : Button
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(PackIconKind), typeof(LinkButton), new(PackIconKind.Earth));

    public static readonly DependencyProperty GuideProperty =
        DependencyProperty.Register(nameof(Guide), typeof(string), typeof(LinkButton), new(null));

    public static readonly DependencyProperty IsExternalProperty =
        DependencyProperty.Register(nameof(IsExternal), typeof(bool), typeof(LinkButton), new(false));

    public static readonly DependencyProperty UrlProperty =
        DependencyProperty.Register(nameof(Url), typeof(string), typeof(LinkButton), new(null));

    /// <summary>先頭のアイコン（行き先の種類）</summary>
    public PackIconKind Icon { get => (PackIconKind)GetValue(IconProperty); set => SetValue(IconProperty, value); }

    /// <summary>リンクの下に出す説明。空なら1行の簡易表示</summary>
    public string? Guide { get => (string?)GetValue(GuideProperty); set => SetValue(GuideProperty, value); }

    /// <summary>ブラウザで Web ページを開くなら true（末尾に ↗ を付ける）</summary>
    public bool IsExternal { get => (bool)GetValue(IsExternalProperty); set => SetValue(IsExternalProperty, value); }

    /// <summary>押したらブラウザで開く URL（Click や Command で処理するなら不要）</summary>
    public string? Url { get => (string?)GetValue(UrlProperty); set => SetValue(UrlProperty, value); }

    protected override void OnClick()
    {
        base.OnClick();
        if (string.IsNullOrEmpty(Url)) return;
        try { Process.Start(new ProcessStartInfo(Url) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), ex.Message, "開けませんでした"); }
    }
}

/// <summary>画面から開く外部ページ</summary>
public static class ExternalLinks
{
    /// <summary>ニコニ・コモンズの「動画制作・支援ツール」（再生数順）。固定項目に載せるツールを探す</summary>
    public const string CommonsTools =
        "https://commons.nicovideo.jp/search?sort=viewCount&order=desc&category=%E5%8B%95%E7%94%BB%E5%88%B6%E4%BD%9C%E3%83%BB%E6%94%AF%E6%8F%B4%E3%83%84%E3%83%BC%E3%83%AB";

    /// <summary>ニコニ・コモンズの「二次創作ガイドライン」（子作品数順）。キャラクター自体の作品IDを探す</summary>
    public const string CommonsGuidelines =
        "https://commons.nicovideo.jp/search?sort=childrenWorkCount&order=desc&category=%E4%BA%8C%E6%AC%A1%E5%89%B5%E4%BD%9C%E3%82%AC%E3%82%A4%E3%83%89%E3%83%A9%E3%82%A4%E3%83%B3";
}
