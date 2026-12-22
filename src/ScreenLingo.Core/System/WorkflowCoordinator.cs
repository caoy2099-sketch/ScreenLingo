namespace ScreenLingo.Core.System;

public readonly record struct WorkflowLease(long Revision, CancellationToken Token);

/// <summary>
/// Coordinates single-active-workflow revisions and cancellation so stale OCR or network results never overwrite or reopen closed overlays.
/// </summary>
public sealed class WorkflowCoordinator : IDisposable
{
    private readonly object _gate = new();
    private long _revision;
    private CancellationTokenSource? _activeCts;
    private bool _disposed;

    public long CurrentRevision
    {
        get
        {
            lock (_gate)
            {
                return _revision;
            }
        }
    }

    public WorkflowLease BeginNew()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            CancelActiveLocked();
            _revision++;
            _activeCts = new CancellationTokenSource();
            return new WorkflowLease(_revision, _activeCts.Token);
        }
    }

    public bool IsCurrent(long revision)
    {
        lock (_gate)
        {
            return !_disposed && revision == _revision && _activeCts is { IsCancellationRequested: false };
        }
    }

    public bool IsCurrent(WorkflowLease lease) => IsCurrent(lease.Revision) && !lease.Token.IsCancellationRequested;

    public void CancelCurrent()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _revision++;
            CancelActiveLocked();
        }
    }

    private void CancelActiveLocked()
    {
        if (_activeCts is null)
        {
            return;
        }

        try
        {
            _activeCts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Ignore already-disposed token sources.
        }
        finally
        {
            _activeCts.Dispose();
            _activeCts = null;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _revision++;
            CancelActiveLocked();
        }
    }
}
