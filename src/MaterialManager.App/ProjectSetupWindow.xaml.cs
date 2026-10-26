using System.Windows;
using MaterialManager.App.ViewModels;

namespace MaterialManager.App;

/// <summary>プロジェクト設定（初めて開いたプロジェクトのシーン・キャラクターの確認）。閉じるボタンで閉じたら選択は保存しない</summary>
public partial class ProjectSetupWindow : Window
{
    public ProjectSetupWindow(ProjectSetupViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    ProjectSetupViewModel ViewModel => (ProjectSetupViewModel)DataContext;

    void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

    void OnOpenCast(object sender, RoutedEventArgs e)
    {
        ViewModel.OpenCastTab = true;
        DialogResult = true;
    }
}
