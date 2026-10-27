using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using MaterialManager.App.Controls;

namespace MaterialManager.App.Tests;

/// <summary>入力用の最下行に出す入力例（固定項目の「あおもや式YMM4テンプレート集」など）</summary>
[Collection(WpfCollection.Name)]
public sealed class HintTextColumnTests(WpfAppFixture wpf)
{
    public sealed class Row { public string Name { get; set; } = ""; }

    [Fact]
    public void 入力例は入力用の最下行だけに出る()
    {
        var hints = wpf.Run(() =>
        {
            var grid = new DataGrid { ItemsSource = new ObservableCollection<Row> { new() { Name = "入力済み" } }, CanUserAddRows = true, AutoGenerateColumns = false };
            grid.Columns.Add(new HintTextColumn { Header = "名前", Binding = new Binding("Name"), Hint = "入力例" });
            var window = new Window { Content = grid, Width = 400, Height = 300, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Left = -2000 };
            window.Show();
            window.UpdateLayout();
            var result = new List<(string Row, Visibility Visibility)>();
            void Walk(DependencyObject d, string row)
            {
                if (d is DataGridRow r) row = r.Item == CollectionView.NewItemPlaceholder ? "最下行" : "データ";
                if (d is TextBlock { Text: "入力例" } tb) result.Add((row, tb.Visibility));
                for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) Walk(VisualTreeHelper.GetChild(d, i), row);
            }
            Walk(grid, "");
            window.Close();
            return result;
        });

        Assert.Contains(("最下行", Visibility.Visible), hints);
        Assert.Contains(("データ", Visibility.Collapsed), hints);
    }
}
