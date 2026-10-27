using System.Collections.ObjectModel;
using System.Windows.Controls;
using System.Windows.Data;
using MaterialManager.App.Controls;

namespace MaterialManager.App.Tests;

/// <summary>編集できる表の右クリックメニュー「この行を削除」</summary>
[Collection(WpfCollection.Name)]
public sealed class GridRowMenuTests(WpfAppFixture wpf)
{
    [Fact]
    public void 選択中の行を表から削除し入力用の最下行は削除しない()
    {
        var (deleted, placeholder, remaining, hasMenu) = wpf.Run(() =>
        {
            var items = new ObservableCollection<string> { "行1", "行2" };
            var grid = new DataGrid { ItemsSource = items };
            GridRowMenu.SetIsEnabled(grid, true);

            grid.SelectedItem = "行1";
            var deleted = GridRowMenu.DeleteSelected(grid);
            grid.SelectedItem = CollectionView.NewItemPlaceholder;
            var placeholder = GridRowMenu.DeleteSelected(grid);
            return (deleted, placeholder, items.ToList(), grid.ContextMenu?.Items.Count == 1);
        });

        Assert.True(hasMenu);
        Assert.True(deleted);
        Assert.False(placeholder);
        Assert.Equal(["行2"], remaining);
    }
}
