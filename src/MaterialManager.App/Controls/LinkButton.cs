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

    /// <summary>先頭のアイコン（行き先の種類）</summary>
    public PackIconKind Icon { get => (PackIconKind)GetValue(IconProperty); set => SetValue(IconProperty, value); }

    /// <summary>リンクの下に出す説明。空なら1行の簡易表示</summary>
    public string? Guide { get => (string?)GetValue(GuideProperty); set => SetValue(GuideProperty, value); }

    /// <summary>ブラウザで Web ページを開くなら true（末尾に ↗ を付ける）</summary>
    public bool IsExternal { get => (bool)GetValue(IsExternalProperty); set => SetValue(IsExternalProperty, value); }
}
