using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using WindowsLinuxExplorer.App.Services;
using WindowsLinuxExplorer.Core.Models;
using WindowsLinuxExplorer.Core.Transfers;

namespace WindowsLinuxExplorer.App.ViewModels;

/// <summary>
/// Marshals a background <see cref="TransferJob"/> onto the UI thread so
/// bindings and the observable collection stay safe.
/// </summary>
public sealed class TransferItemViewModel : ObservableObject
{
    private readonly DispatcherQueue _dispatcher;
    private bool _finishedRaised;

    public TransferItemViewModel(TransferJob job, DispatcherQueue dispatcher)
    {
        Job = job ?? throw new ArgumentNullException(nameof(job));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        job.PropertyChanged += OnJobPropertyChanged;
    }

    public event EventHandler? Finished;

    public TransferJob Job { get; }

    public string Title => Job.Request.DisplayName;

    public string DirectionText =>
        Job.Request.Direction == TransferDirection.Upload ? "Upload" : "Download";

    public string DirectionGlyph =>
        Job.Request.Direction == TransferDirection.Upload ? "\uE898" : "\uE896";

    public double Percentage => Job.Progress.Percentage;

    public bool IsIndeterminate => IsRunning && Job.Progress.TotalBytes <= 0;

    public string DetailText => Job.Status switch
    {
        TransferStatus.Queued => "Waiting in queue",
        TransferStatus.Running when Job.Progress.TotalBytes > 0 =>
            $"{Job.Progress.Percentage:0}%  {Job.Progress.SpeedText}".TrimEnd(),
        TransferStatus.Running => "Transferring…",
        TransferStatus.Completed => "Completed",
        TransferStatus.Failed => string.IsNullOrWhiteSpace(Job.Error) ? "Failed" : Job.Error!,
        TransferStatus.Canceled => "Cancelled",
        _ => string.Empty,
    };

    public string StatusGlyph => Job.Status switch
    {
        TransferStatus.Completed => "\uE73E",
        TransferStatus.Failed => "\uEA39",
        TransferStatus.Canceled => "\uE711",
        _ => string.Empty,
    };

    public string? Error => Job.Error;

    public bool HasError => !string.IsNullOrWhiteSpace(Job.Error);

    public bool IsRunning => Job.Status == TransferStatus.Running;

    public bool IsFinished => Job.IsFinished;

    public bool CanCancel => !Job.IsFinished;

    public Microsoft.UI.Xaml.Visibility CancelVisibility =>
        CanCancel ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public void Cancel()
    {
        if (CanCancel)
        {
            AppServices.Transfers.Cancel(Job.Id);
        }
    }

    private void OnJobPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_dispatcher.HasThreadAccess)
        {
            RaiseAll();
        }
        else
        {
            _dispatcher.TryEnqueue(RaiseAll);
        }
    }

    private void RaiseAll()
    {
        OnPropertyChanged(nameof(Percentage));
        OnPropertyChanged(nameof(IsIndeterminate));
        OnPropertyChanged(nameof(DetailText));
        OnPropertyChanged(nameof(StatusGlyph));
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsFinished));
        OnPropertyChanged(nameof(CanCancel));
        OnPropertyChanged(nameof(CancelVisibility));

        if (Job.IsFinished && !_finishedRaised)
        {
            _finishedRaised = true;
            Finished?.Invoke(this, EventArgs.Empty);
        }
    }
}
