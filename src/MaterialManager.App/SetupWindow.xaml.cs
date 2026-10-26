using System.Windows;
using MaterialManager.App.ViewModels;
using Microsoft.Win32;

namespace MaterialManager.App;

/// <summary>初回設定。「完了して保存」で検証し、問題が無ければ DialogResult = true で閉じる（保存は呼び出し側）</summary>
public partial class SetupWindow : Window
{
    public SetupWindow(SetupViewModel viewModel)
    {
        InitializeComponent();
        viewModel.Settings.PickFolder = PickFolder;
        DataContext = viewModel;
    }

    SetupViewModel ViewModel => (SetupViewModel)DataContext;

    string? PickFolder(string? initial)
    {
        var dlg = new OpenFolderDialog { Title = "フォルダを選択", InitialDirectory = initial ?? "" };
        return dlg.ShowDialog(this) == true ? dlg.FolderName : null;
    }

    void OnFinish(object sender, RoutedEventArgs e)
    {
        // 表の編集中の値を確定させてから検証する
        OutputsGrid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true);
        System.Windows.Input.Keyboard.ClearFocus();
        var errors = ViewModel.Settings.Validate();
        Errors.ItemsSource = errors;
        if (errors.Count == 0) DialogResult = true;
    }

    void OnSkip(object sender, RoutedEventArgs e) => DialogResult = false;
}
