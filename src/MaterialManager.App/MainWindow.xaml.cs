using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MaterialManager.App.ViewModels;

namespace MaterialManager.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        InputBindings.Add(new KeyBinding(new RelayCommand(() => OnOpenSettings(this, new RoutedEventArgs())), Key.OemComma, ModifierKeys.Control));

        // コマンドライン引数で ymmp を渡されたら開く
        var args = Environment.GetCommandLineArgs();
        var ymmp = args.Skip(1).FirstOrDefault(a => a.EndsWith(".ymmp", StringComparison.OrdinalIgnoreCase));
        var snapshot = Array.IndexOf(args, "--snapshot") is var i && i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        Closed += (_, _) => ViewModel.Player.Close();
        // 画面確認用の書き出しでは、初回設定・プロジェクト設定の画面を出さない
        if (snapshot is null) ViewModel.ConfirmProject = ShowProjectSetup;
        Loaded += async (_, _) =>
        {
            // 初回起動なら、プロジェクトを開く前にクレジットの書き方を決めてもらう
            if (snapshot is null && ViewModel.IsFirstRun) await ShowSetupAsync();
            if (ymmp is not null) await ViewModel.LoadAsync(Path.GetFullPath(ymmp), rescan: true);
            if (snapshot is not null) await SaveSnapshotAndExit(snapshot);
        };
    }

    MainViewModel ViewModel => (MainViewModel)DataContext;

    /// <summary>初回設定。settings を渡すと（設定画面の「初回設定をやり直す」）その編集内容を引き継ぐ</summary>
    async Task ShowSetupAsync(SettingsViewModel? settings = null)
    {
        try { settings ??= ViewModel.CreateSettings(); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "config.json を読めません。\n" + ex.Message, "初回設定");
            return;
        }
        var window = new SetupWindow(new SetupViewModel(settings)) { Owner = this };
        if (window.ShowDialog() == true) await ViewModel.ApplySettingsAsync(settings);
    }

    /// <summary>プロジェクト設定を出す（MainViewModel から呼ばれる）。「キャラクターを入力する」ならキャラクタータブを開く</summary>
    bool ShowProjectSetup(ProjectSetupViewModel setup)
    {
        var accepted = new ProjectSetupWindow(setup) { Owner = this }.ShowDialog() == true;
        if (setup.OpenCastTab)
            Dispatcher.BeginInvoke(() => LeftTabs.SelectedIndex = 1, System.Windows.Threading.DispatcherPriority.Background);
        return accepted;
    }

    async void OnOpenProjectSetup(object sender, RoutedEventArgs e) => await ViewModel.OpenProjectSetupAsync();

    /// <summary>「プレビュー」: 概要欄に貼る全文を出力先のタブごとに確認する（押したタブを選んだ状態で開く）</summary>
    void OnPreview(object sender, RoutedEventArgs e)
    {
        var tabs = ViewModel.CreditTabs.Where(t => t.IsCredit).ToList();
        if (tabs.Count == 0) return;
        new PreviewWindow(tabs, (sender as FrameworkElement)?.DataContext as CreditTab) { Owner = this }.ShowDialog();
    }

    /// <summary>タイムスタンプの入力欄を開いたら、上段（素材一覧）に余裕がある分だけ下段を高くする</summary>
    const double TimestampPanelHeight = 230;
    double timestampExtra;

    void OnTimestampsExpanded(object sender, RoutedEventArgs e)
    {
        if (!BottomRow.Height.IsAbsolute) return;
        timestampExtra = Math.Clamp(TopRow.ActualHeight - TopRow.MinHeight, 0, TimestampPanelHeight);
        BottomRow.Height = new GridLength(BottomRow.Height.Value + timestampExtra);
    }

    void OnTimestampsCollapsed(object sender, RoutedEventArgs e)
    {
        if (!BottomRow.Height.IsAbsolute) return;
        BottomRow.Height = new GridLength(Math.Max(BottomRow.MinHeight, BottomRow.Height.Value - timestampExtra));
        timestampExtra = 0;
    }

    /// <summary>列見出しで並べ替えたらクレジット順ではなくなる（↑↓ を隠す）</summary>
    void OnMaterialSorting(object sender, System.Windows.Controls.DataGridSortingEventArgs e) => ViewModel.IsCreditOrder = false;

    /// <summary>「並びをリセット」: クレジット順に戻し、列見出しの並べ替えの印も消す</summary>
    void OnResetListSort(object sender, RoutedEventArgs e)
    {
        foreach (var column in MaterialGrid.Columns) column.SortDirection = null;
        ViewModel.ResetListSort();
    }

    async void OnOpenSettings(object sender, RoutedEventArgs e) => await OpenSettingsAsync();

    /// <summary>判定内容の「配布元ルールを編集」: 作者が分かればその作者のルールを選んだ状態で開く</summary>
    async void OnEditSourceRule(object sender, RoutedEventArgs e)
    {
        var author = ViewModel.Selected?.Author;
        await OpenSettingsAsync(s => s.SelectSourceFor(author));
    }

    /// <param name="prepare">開く前にページや選択を決める</param>
    async Task OpenSettingsAsync(Action<SettingsViewModel>? prepare = null)
    {
        SettingsViewModel settings;
        try { settings = ViewModel.CreateSettings(); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "config.json を読めません。\n" + ex.Message, "設定");
            return;
        }
        prepare?.Invoke(settings);
        var window = new SettingsWindow(settings, ViewModel.ConfigPath) { Owner = this };
        if (window.ShowDialog() == true) await ViewModel.ApplySettingsAsync(settings);
        else if (window.RequestedSetup) await ShowSetupAsync(settings);
    }

    /// <summary>
    /// 開発確認用: "--snapshot out.png" で読み込み後の画面を PNG に保存して終了する。
    /// "--settings ページ番号" なら設定画面を開いてそちらを保存する。
    /// </summary>
    async Task SaveSnapshotAndExit(string path)
    {
        var vm = ViewModel;
        var args = Environment.GetCommandLineArgs();
        string? Arg(string name) => args.SkipWhile(a => a != name).Skip(1).FirstOrDefault();

        if (Arg("--setup") is { } step)
        {
            var setup = new SetupViewModel(vm.CreateSettings()) { StepIndex = int.Parse(step) };
            var window = new SetupWindow(setup) { Owner = this };
            window.Show();
            await Task.Delay(1500);
            Render(window, path);
            Application.Current.Shutdown();
            return;
        }
        if (args.Contains("--project-setup") && vm.CreateProjectSetup() is { } project)
        {
            var window = new ProjectSetupWindow(project) { Owner = this };
            window.Show();
            await Task.Delay(1500);
            Render(window, path);
            Application.Current.Shutdown();
            return;
        }

        if (Arg("--settings") is { } page)
        {
            var settings = vm.CreateSettings();
            settings.PageIndex = int.Parse(page);
            if (Arg("--source") is { } source) settings.SelectSourceFor(source);
            var window = new SettingsWindow(settings, vm.ConfigPath) { Owner = this, Height = args.Contains("--compact") ? 820 : 1300 };
            window.Show();
            await Task.Delay(1500);
            Render(window, path);
            Application.Current.Shutdown();
            return;
        }

        if (Arg("--select") is { } select)
            vm.Selected = vm.Rows.FirstOrDefault(r => r.Title.Contains(select, StringComparison.Ordinal));
        if (args.Contains("--include") && vm.Selected is not null) vm.DecisionInclude = true;
        if (Arg("--toggle") is { } toggle && vm.Rows.FirstOrDefault(r => r.Title.Contains(toggle, StringComparison.Ordinal)) is { } row)
            vm.ToggleIncludeCommand.Execute(row);
        if (Arg("--common") is { } common) vm.CommonText = common.Replace("\\n", "\n");
        if (Arg("--tab") is { } tab) LeftTabs.SelectedIndex = int.Parse(tab);
        await Task.Delay(1500);
        // 詳細パネルの下の編集欄まで写るよう縦に伸ばす
        Height = args.Contains("--compact") ? 900 : 1500;
        await Task.Delay(1500);
        // ウィンドウの大きさを決めてから開く（開いたときの高さの調整を確かめるため）
        if (args.Contains("--timestamps"))
        {
            UpdateLayout();
            TimestampExpander.IsExpanded = true;
            vm.TimestampsEnabled = true;
            await Task.Delay(1500);
        }
        // 試聴の確認（音は出さない）
        if (args.Contains("--play") && vm.Player.IsAvailable)
        {
            vm.Player.IsMuted = true;
            vm.Player.PlayPauseCommand.Execute(null);
            await Task.Delay(2500);
        }
        if (args.Contains("--preview") && vm.CreditTabs.FirstOrDefault(t => t.IsCredit) is { } first)
        {
            var preview = new PreviewWindow(vm.CreditTabs.Where(t => t.IsCredit).ToList(), first) { Owner = this };
            preview.Show();
            await Task.Delay(1500);
            Render(preview, path);
            Application.Current.Shutdown();
            return;
        }
        UpdateLayout();
        if (args.Contains("--detail-bottom")) DetailScroll.ScrollToEnd();
        await Task.Delay(300);
        Render(this, path);
        Application.Current.Shutdown();
    }

    static void Render(Window window, string path)
    {
        window.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(window);
        var content = (FrameworkElement)window.Content;
        var bmp = new RenderTargetBitmap((int)(content.ActualWidth * dpi.DpiScaleX), (int)(content.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bmp.Render(content);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = YmmpFrom(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    async void OnDrop(object sender, DragEventArgs e)
    {
        if (YmmpFrom(e) is { } path) await ViewModel.LoadAsync(path, rescan: true);
    }

    static string? YmmpFrom(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) is string[] files
            ? files.FirstOrDefault(f => f.EndsWith(".ymmp", StringComparison.OrdinalIgnoreCase))
            : null;
}
