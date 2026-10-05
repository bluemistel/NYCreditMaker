using System.Windows;
using System.Windows.Threading;

namespace MaterialManager.App.Tests;

/// <summary>
/// アプリのリソース（テーマ・共通スタイル）を読み込んだ WPF 環境。
/// Application はプロセスに1つしか作れず、WPF の要素は作成したスレッドでしか触れないため、
/// 専用の STA スレッドで Dispatcher を回し、テストはそこで実行する。
/// </summary>
public sealed class WpfAppFixture : IDisposable
{
    readonly Dispatcher dispatcher;

    public WpfAppFixture()
    {
        Dispatcher? d = null;
        Exception? error = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            try
            {
                d = Dispatcher.CurrentDispatcher;
                var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.InitializeComponent(); // App.xaml のリソースだけ読み込む（ウィンドウは開かない）
            }
            catch (Exception ex) { error = ex; }
            ready.Set();
            if (error is null) Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        ready.Wait();
        if (error is not null) throw new InvalidOperationException("アプリのリソースを読み込めません", error);
        dispatcher = d!;
    }

    public T Run<T>(Func<T> func) => dispatcher.Invoke(func);

    public void Dispose() => dispatcher.InvokeShutdown();
}

[CollectionDefinition(Name)]
public sealed class WpfCollection : ICollectionFixture<WpfAppFixture>
{
    public const string Name = "WPF";
}
