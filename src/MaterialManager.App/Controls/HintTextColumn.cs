using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace MaterialManager.App.Controls;

/// <summary>
/// 入力用の最下行（まだ何も入力していない行）に、薄い文字で入力例を出すテキスト列。
/// 例: 固定項目の「あおもや式YMM4テンプレート集」
/// </summary>
public sealed class HintTextColumn : DataGridTextColumn
{
    public string Hint { get; set; } = "";

    protected override FrameworkElement GenerateElement(DataGridCell cell, object dataItem)
    {
        var text = base.GenerateElement(cell, dataItem);
        if (Hint.Length == 0) return text;
        var hint = new TextBlock { Text = Hint, IsHitTestVisible = false, Style = ElementStyle };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "App.Brush.TextHint");
        // 入力用の最下行のときだけ表示する。セルの DataContext は DataGrid 内部の別の目印になるので、行の Item で判定する
        hint.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(DataGridRow.Item))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(DataGridRow), 1),
            Converter = PlaceholderToVisibility.Instance,
        });
        return new Grid { Children = { hint, text } };
    }

    sealed class PlaceholderToVisibility : IValueConverter
    {
        public static readonly PlaceholderToVisibility Instance = new();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value == CollectionView.NewItemPlaceholder ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
