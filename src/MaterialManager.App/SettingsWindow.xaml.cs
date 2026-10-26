using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using MaterialManager.App.ViewModels;
using Microsoft.Win32;

namespace MaterialManager.App;

/// <summary>設定画面。「保存して反映」で検証し、問題が無ければ DialogResult = true で閉じる（保存は呼び出し側）</summary>
public partial class SettingsWindow : Window
{
    readonly string configPath;

    public SettingsWindow(SettingsViewModel viewModel, string configPath)
    {
        InitializeComponent();
        this.configPath = configPath;
        viewModel.PickFolder = PickFolder;
        DataContext = viewModel;
    }

    SettingsViewModel ViewModel => (SettingsViewModel)DataContext;

    string? PickFolder(string? initial)
    {
        var dlg = new OpenFolderDialog { Title = "フォルダを選択", InitialDirectory = initial ?? "" };
        return dlg.ShowDialog(this) == true ? dlg.FolderName : null;
    }

    void OnSave(object sender, RoutedEventArgs e)
    {
        // 表の編集中の値を確定させてから検証する
        CommitEdits();
        var errors = ViewModel.Validate();
        Errors.ItemsSource = errors;
        if (errors.Count == 0) DialogResult = true;
    }

    /// <summary>「初回設定をやり直す」が押された（呼び出し側がこの画面の編集内容のまま初回設定を開く）</summary>
    public bool RequestedSetup { get; private set; }

    void OnRunSetup(object sender, RoutedEventArgs e)
    {
        CommitEdits();
        RequestedSetup = true;
        DialogResult = false;
    }

    void OnOpenJson(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(this,
            "config.json をエディタで開きます。\nこの画面で「保存して反映」すると、この画面の内容で上書きされます。直接編集した場合は、この画面をキャンセルで閉じてから再読込（F5）してください。",
            "config.json を開く", MessageBoxButton.OKCancel, MessageBoxImage.Information);
        if (answer != MessageBoxResult.OK) return;
        try { Process.Start(new ProcessStartInfo(configPath) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "開けませんでした"); }
    }

    /// <summary>右クリックした行を選択する（DataGrid は右クリックでは選択が変わらないため）</summary>
    void OnGridRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not DataGrid grid) return;
        var row = ItemsControl.ContainerFromElement(grid, (DependencyObject)e.OriginalSource) as DataGridRow;
        if (row is null || row.IsSelected) return;
        grid.CommitEdit(DataGridEditingUnit.Row, true);
        grid.SelectedItem = row.Item;
    }

    /// <summary>右クリックメニュー「この行を削除」</summary>
    void OnDeleteRow(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Parent: ContextMenu { PlacementTarget: DataGrid grid } }) return;
        var item = grid.SelectedItem;
        if (item is null || item == CollectionView.NewItemPlaceholder) return;
        // 編集中の行はそのままでは削除できないので、編集を取り消してから消す
        grid.CancelEdit(DataGridEditingUnit.Row);
        ViewModel.RemoveRow(item);
    }

    /// <summary>DataGrid のセル編集中に保存されても値が失われないよう、フォーカスを外して確定する</summary>
    void CommitEdits()
    {
        foreach (var grid in FindChildren<System.Windows.Controls.DataGrid>(this))
        {
            grid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true);
        }
        System.Windows.Input.Keyboard.ClearFocus();
    }

    static IEnumerable<T> FindChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            if (child is T t) yield return t;
            foreach (var c in FindChildren<T>(child)) yield return c;
        }
    }
}
