using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace MaterialManager.App.Controls;

/// <summary>値が ConverterParameter（整数）と等しければ Visible。設定画面のページ切り替え用</summary>
public sealed class IndexToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is int i && int.TryParse(parameter?.ToString(), out var p) && i == p ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
