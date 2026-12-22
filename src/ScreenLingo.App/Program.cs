using ScreenLingo.App.Interop;
using ScreenLingo.Core.System;

namespace ScreenLingo.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);

        var action = QuickActionParser.Parse(args);
        using var ipc = new SingleInstanceIpc();

        if (!ipc.IsPrimaryInstance)
        {
            // Instant ~2ms handoff to the already-running tray instance without spinning up WPF.
            ipc.TryNotifyPrimary(action);
            return 0;
        }

        var app = new App(ipc, action);
        return app.Run();
    }
}
