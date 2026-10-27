using System.Windows;
using MaterialManager.App.ViewModels;

namespace MaterialManager.App;

/// <summary>概要欄に貼る全文（共通記入欄＋タイムスタンプ＋クレジット文）を出力先のタブごとに確認する</summary>
public partial class PreviewWindow : Window
{
    public PreviewWindow(IReadOnlyList<CreditTab> tabs, CreditTab? selected)
    {
        InitializeComponent();
        Tabs.ItemsSource = tabs;
        Tabs.SelectedItem = selected is not null && tabs.Contains(selected) ? selected : tabs.FirstOrDefault();
    }

    void OnCopy(object sender, RoutedEventArgs e)
    {
        if (Tabs.SelectedItem is not CreditTab tab) return;
        Clipboard.SetText(tab.CopyText);
        Toast.MessageQueue?.Enqueue($"{tab.Name} の全文をコピーしました");
    }
}
