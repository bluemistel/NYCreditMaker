using System.Windows.Controls;

namespace MaterialManager.App.Controls;

/// <summary>固定項目の表（設定画面と初回設定で共通）。DataContext は SettingsViewModel</summary>
public partial class PinnedEditor : UserControl
{
    public PinnedEditor() => InitializeComponent();
}
