using System.Windows;
using ScreenLingo.App.Interop;
using ScreenLingo.App.Services;
using ScreenLingo.Core.System;

namespace ScreenLingo.App;

public partial class App : System.Windows.Application
{
    private readonly SingleInstanceIpc _ipc;
    private readonly QuickActionKind _initialAction;
    private AppController? _controller;

    internal App(SingleInstanceIpc ipc, QuickActionKind initialAction)
    {
        _ipc = ipc;
        _initialAction = initialAction;
        InitializeComponent();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            _controller = new AppController(_initialAction);
            _ipc.StartListening(action => _controller?.DispatchAction(action));
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"截译 ScreenLingo 启动失败：{ex.Message}",
                "截译 ScreenLingo",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        _controller = null;
        base.OnExit(e);
    }
}
