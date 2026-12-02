using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using WindowsLinuxExplorer.Core.Models;
using WindowsLinuxExplorer.Core.Ssh;

namespace WindowsLinuxExplorer.Core.Transfers;

public enum TransferStatus
{
    Queued,
    Running,
    Completed,
    Failed,
    Canceled,
}

/// <summary>An observable unit of transfer work.</summary>
public sealed class TransferJob : INotifyPropertyChanged
{
    private readonly object _gate = new();
    private TransferStatus _status = TransferStatus.Queued;
    private TransferProgress _progress = TransferProgress.Empty;
    private string? _error;
    private DateTimeOffset? _startedUtc;
    private DateTimeOffset? _completedUtc;

    public TransferJob(TransferRequest request, ISshBackend backend)
    {
        Request = request ?? throw new ArgumentNullException(nameof(request));
        Backend = backend ?? throw new ArgumentNullException(nameof(backend));
        CreatedUtc = DateTimeOffset.UtcNow;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; } = Guid.NewGuid();

    public TransferRequest Request { get; }

    public ISshBackend Backend { get; }

    public DateTimeOffset CreatedUtc { get; }

    public TransferStatus Status
    {
        get => _status;
        internal set => Set(ref _status, value);
    }

    public TransferProgress Progress
    {
        get => _progress;
        internal set => Set(ref _progress, value);
    }

    public string? Error
    {
        get => _error;
        internal set => Set(ref _error, value);
    }

    public DateTimeOffset? StartedUtc
    {
        get => _startedUtc;
        internal set => Set(ref _startedUtc, value);
    }

    public DateTimeOffset? CompletedUtc
    {
        get => _completedUtc;
        internal set => Set(ref _completedUtc, value);
    }

    public bool IsFinished =>
        Status is TransferStatus.Completed or TransferStatus.Failed or TransferStatus.Canceled;

    internal void Report(TransferProgress progress)
    {
        lock (_gate)
        {
            _progress = progress;
        }

        OnPropertyChanged(nameof(Progress));
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        lock (_gate)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
            {
                return;
            }

            field = value;
        }

        OnPropertyChanged(propertyName);
    }

    private void OnPropertyChanged(string? propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>
/// Bounded-concurrency transfer queue. Progress is delivered on the
/// synchronization context that created the queue (the UI thread in the app).
/// </summary>
public sealed class TransferQueue : IAsyncDisposable
{
    private readonly SemaphoreSlim _slots;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _cancellations = new();
    private readonly ConcurrentDictionary<Guid, TransferJob> _jobs = new();
    private readonly ConcurrentDictionary<Guid, Task> _running = new();

    public TransferQueue(int maxConcurrency = 2)
    {
        _slots = new SemaphoreSlim(Math.Max(1, maxConcurrency));
    }

    public event EventHandler<TransferJob>? JobStateChanged;

    public IReadOnlyList<TransferJob> Jobs =>
        _jobs.Values.OrderBy(job => job.CreatedUtc).ToList();

    public TransferJob Enqueue(ISshBackend backend, TransferRequest request)
    {
        var job = new TransferJob(request, backend);
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);

        _jobs[job.Id] = job;
        _cancellations[job.Id] = cancellation;

        var task = Task.Run(() => RunAsync(job, cancellation));
        _running[job.Id] = task;
        return job;
    }

    public void Cancel(Guid jobId)
    {
        if (_cancellations.TryGetValue(jobId, out var cancellation))
        {
            cancellation.Cancel();
        }
    }

    public void CancelAll()
    {
        foreach (var cancellation in _cancellations.Values)
        {
            cancellation.Cancel();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _shutdown.CancelAsync().ConfigureAwait(false);

        try
        {
            await Task.WhenAll(_running.Values).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            // Jobs were signaled; anything still running is abandoned to shutdown.
        }

        foreach (var cancellation in _cancellations.Values)
        {
            cancellation.Dispose();
        }

        _shutdown.Dispose();
        _slots.Dispose();
    }

    private async Task RunAsync(TransferJob job, CancellationTokenSource cancellation)
    {
        var slotAcquired = false;
        try
        {
            await _slots.WaitAsync(cancellation.Token).ConfigureAwait(false);
            slotAcquired = true;

            job.StartedUtc = DateTimeOffset.UtcNow;
            job.Status = TransferStatus.Running;
            RaiseStateChanged(job);

            var progress = new Progress<TransferProgress>(job.Report);
            await job.Backend
                .TransferAsync(job.Request, progress, cancellation.Token)
                .ConfigureAwait(false);

            job.Status = TransferStatus.Completed;
        }
        catch (OperationCanceledException)
        {
            job.Status = TransferStatus.Canceled;
        }
        catch (Exception ex)
        {
            job.Error = ex.Message;
            job.Status = TransferStatus.Failed;
        }
        finally
        {
            if (slotAcquired)
            {
                _slots.Release();
            }

            job.CompletedUtc = DateTimeOffset.UtcNow;
            _cancellations.TryRemove(job.Id, out _);
            _running.TryRemove(job.Id, out _);
            RaiseStateChanged(job);
        }
    }

    private void RaiseStateChanged(TransferJob job) => JobStateChanged?.Invoke(this, job);
}
