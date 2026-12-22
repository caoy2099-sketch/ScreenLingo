using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using ScreenLingo.Core.System;

namespace ScreenLingo.App.Interop;

/// <summary>
/// Ensures a single tray instance per Windows user session and forwards Explorer/CLI quick actions via a user-scoped named pipe.
/// </summary>
internal sealed class SingleInstanceIpc : IDisposable
{
    private readonly Mutex _mutex;
    private readonly string _pipeName;
    private CancellationTokenSource? _serverCts;
    private Task? _serverTask;
    private bool _disposed;

    public bool IsPrimaryInstance { get; }

    public SingleInstanceIpc()
    {
        string userSid = WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
        string safeScope = userSid.Replace('\\', '_');
        string mutexName = $@"Local\ScreenLingo_SingleInstance_{safeScope}";
        _pipeName = $"ScreenLingo_Ipc_{safeScope}";

        _mutex = new Mutex(initiallyOwned: true, name: mutexName, out bool createdNew);
        IsPrimaryInstance = createdNew;
    }

    public void StartListening(Action<QuickActionKind> onAction)
    {
        if (!IsPrimaryInstance)
        {
            return;
        }

        _serverCts = new CancellationTokenSource();
        var token = _serverCts.Token;
        _serverTask = Task.Run(() => ListenLoopAsync(onAction, token), token);
    }

    public bool TryNotifyPrimary(QuickActionKind action)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out, PipeOptions.None);
            client.Connect(timeout: 1500);
            string payload = action == QuickActionKind.None ? "settings" : QuickActionParser.ToArgument(action);
            byte[] bytes = Encoding.UTF8.GetBytes(payload + "\n");
            client.Write(bytes, 0, bytes.Length);
            client.Flush();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private async Task ListenLoopAsync(Action<QuickActionKind> onAction, CancellationToken cancellationToken)
    {
        var pipeSecurity = CreateCurrentUserPipeSecurity();

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var server = NamedPipeServerStreamAcl.Create(
                    _pipeName,
                    PipeDirection.In,
                    maxNumberOfServerInstances: 4,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    inBufferSize: 512,
                    outBufferSize: 0,
                    pipeSecurity);

                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: false);
                string? line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(line))
                {
                    var parsed = QuickActionParser.Parse([line.Trim()]);
                    if (parsed == QuickActionKind.None && string.Equals(line.Trim(), "settings", StringComparison.OrdinalIgnoreCase))
                    {
                        parsed = QuickActionKind.Settings;
                    }

                    onAction(parsed);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                await Task.Delay(120, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static PipeSecurity CreateCurrentUserPipeSecurity()
    {
        var security = new PipeSecurity();
        var currentUser = WindowsIdentity.GetCurrent().User;
        if (currentUser is not null)
        {
            security.AddAccessRule(new PipeAccessRule(currentUser, PipeAccessRights.FullControl, AccessControlType.Allow));
        }

        return security;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _serverCts?.Cancel();
            _serverCts?.Dispose();
        }
        catch
        {
            // Ignore shutdown cancellation errors.
        }

        if (IsPrimaryInstance)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch
            {
                // Ignore if already released.
            }
        }

        _mutex.Dispose();
    }
}
