using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using MaterialDesignThemes.Wpf;

namespace MaterialManager.App.Controls;

/// <summary>
/// 編集できる表に右クリックメニュー「この行を削除」を付ける（設定画面・初回設定で共通）。
/// 行は ItemsSource（ObservableCollection など）から直接取り除く。
/// </summary>
public static class GridRowMenu
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(GridRowMenu), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject o) => (bool)o.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject o, bool value) => o.SetValue(IsEnabledProperty, value);

    static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DataGrid grid || e.NewValue is not true) return;
        var item = new MenuItem { Header = "この行を削除", InputGestureText = "Delete", Icon = new PackIcon { Kind = PackIconKind.DeleteOutline } };
        item.Click += (_, _) => DeleteSelected(grid);
        grid.ContextMenu = new ContextMenu { Items = { item } };
        grid.PreviewMouseRightButtonDown += SelectRowUnderMouse;
    }

    /// <summary>右クリックした行を選択する（DataGrid は右クリックでは選択が変わらないため）</summary>
    static void SelectRowUnderMouse(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGrid grid) return;
        if (ItemsControl.ContainerFromElement(grid, (DependencyObject)e.OriginalSource) is not DataGridRow row || row.IsSelected) return;
        grid.CommitEdit(DataGridEditingUnit.Row, true);
        grid.SelectedItem = row.Item;
    }

    /// <summary>選択中の行を削除する。入力用の最下行や、削除できない表なら何もしない</summary>
    public static bool DeleteSelected(DataGrid grid)
    {
        var item = grid.SelectedItem;
        if (item is null || item == CollectionView.NewItemPlaceholder || grid.ItemsSource is not IList { IsReadOnly: false, IsFixedSize: false } list)
            return false;
        // 編集中の行はそのままでは削除できないので、編集を取り消してから消す
        grid.CancelEdit(DataGridEditingUnit.Row);
        if (!list.Contains(item)) return false;
        list.Remove(item);
        return true;
    }
}
