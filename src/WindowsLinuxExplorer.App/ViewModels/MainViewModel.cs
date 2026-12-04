using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using WindowsLinuxExplorer.App.Models;
using WindowsLinuxExplorer.App.Providers;
using WindowsLinuxExplorer.App.Services;
using WindowsLinuxExplorer.Core.Models;
using WindowsLinuxExplorer.Core.Remote;
using WindowsLinuxExplorer.Core.Ssh;
using WindowsLinuxExplorer.Core.Transfers;

namespace WindowsLinuxExplorer.App.ViewModels;

/// <summary>Owns the host list, both panes, and the transfer queue.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly IDialogService _dialogs;
    private readonly DispatcherQueue _dispatcher;

    public MainViewModel(IDialogService dialogs, DispatcherQueue dispatcher)
    {
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

        LocalPane = new FilePaneViewModel(new LocalFileProvider(), "This PC", dialogs, AppServices.Settings);
        LocalPane.TransferRequested += OnTransferRequested;
        LocalPane.DropRequested += OnDropRequested;
    }

    public ObservableCollection<HostProfile> Hosts { get; } = [];

    public ObservableCollection<TransferItemViewModel> Transfers { get; } = [];

    public FilePaneViewModel LocalPane { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRemotePane))]
    private FilePaneViewModel? _remotePane;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRemotePane))]
    private bool _isConnected;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage = "No host connected.";

    public bool HasRemotePane => RemotePane is not null;

    public bool HasTransfers => Transfers.Count > 0;

    public string TransferCountText => Transfers.Count switch
    {
        0 => "No transfers",
        1 => "1 transfer",
        _ => $"{Transfers.Count} transfers",
    };

    public async Task InitializeAsync()
    {
        await ReloadHostsAsync().ConfigureAwait(true);

        var showHiddenLocal = await AppServices.Settings.LoadShowHiddenLocalAsync().ConfigureAwait(true);
        LocalPane.SetShowHidden(showHiddenLocal);
        if (RemotePane is not null)
        {
            var showHiddenRemote = await AppServices.Settings.LoadShowHiddenRemoteAsync().ConfigureAwait(true);
            RemotePane.SetShowHidden(showHiddenRemote);
        }

        await LocalPane.InitializeAsync(null).ConfigureAwait(true);
    }

    public async Task ConnectAsync(HostProfile profile)
    {
        if (IsBusy || profile is null)
        {
            return;
        }

        IsBusy = true;
        StatusMessage = $"Connecting to {profile.Target}…";

        try
        {
            var options = profile.ToOptions(AppServices.KnownHosts.FilePath);
            var backend = new OpenSshBackend(options, AppServices.KnownHosts, AppServices.Runner);

            try
            {
                await backend.ConnectAsync().ConfigureAwait(true);
            }
            catch (HostKeyUnknownException ex)
            {
                var trusted = await _dialogs.ConfirmHostKeyAsync(ex).ConfigureAwait(true);
                if (!trusted)
                {
                    StatusMessage = "Connection cancelled: the host key was not trusted.";
                    return;
                }

                await AppServices.KnownHosts.TrustAsync(ex.Keys).ConfigureAwait(true);
                await backend.ConnectAsync().ConfigureAwait(true);
            }

            var pane = new FilePaneViewModel(
                new RemoteFileProvider(backend),
                backend.Options.Describe(),
                _dialogs,
                AppServices.Settings);

            RemotePane = pane;
            IsConnected = true;
            var showHiddenRemote = await AppServices.Settings.LoadShowHiddenRemoteAsync().ConfigureAwait(true);
            pane.SetShowHidden(showHiddenRemote);

            var start = string.IsNullOrWhiteSpace(profile.RemoteStartPath)
                ? backend.HomePath
                : profile.RemoteStartPath;

            await pane.InitializeAsync(start).ConfigureAwait(true);

            var updated = profile with { LastConnectedUtc = DateTimeOffset.UtcNow };
            try
            {
                await AppServices.Profiles.UpsertAsync(updated).ConfigureAwait(true);
                await ReloadHostsAsync().ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A failed profile write must not drop a working connection.
            }

            StatusMessage = $"Connected to {backend.Options.Describe()}";
        }
        catch (HostKeyMismatchException ex)
        {
            StatusMessage = $"Refused to connect to {profile.Target}: the host key changed.";
            await _dialogs
                .ShowErrorAsync(
                    "Host key changed",
                    $"{ex.Message}\n\nIf the server was reinstalled, remove its key from " +
                    $"{AppServices.KnownHosts.FilePath} and try again.")
                .ConfigureAwait(true);
        }
        catch (SshAuthenticationException ex)
        {
            StatusMessage = $"Authentication failed for {profile.Target}.";
            await _dialogs
                .ShowErrorAsync(
                    "Authentication failed",
                    $"{ex.Message}\n\nOnly key authentication is used. Load a key into ssh-agent, " +
                    $"or choose a private key file for this host.\n\n{ex.Details}")
                .ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not connect to {profile.Target}.";
            await _dialogs.ShowErrorAsync("Connection failed", ex.Message).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Disconnect()
    {
        if (!IsConnected)
        {
            return;
        }

        AppServices.Transfers.CancelAll();
        RemotePane = null;
        IsConnected = false;
        StatusMessage = "No host connected.";
    }

    [RelayCommand]
    private async Task AddHostAsync()
    {
        var profile = await _dialogs.EditHostAsync(null).ConfigureAwait(true);
        if (profile is null)
        {
            return;
        }

        try
        {
            await AppServices.Profiles.UpsertAsync(profile).ConfigureAwait(true);
            await ReloadHostsAsync().ConfigureAwait(true);
            StatusMessage = $"Saved host {profile.DisplayName}.";
        }
        catch (Exception ex)
        {
            await _dialogs.ShowErrorAsync("Could not save the host", ex.Message).ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private async Task EditHostAsync(HostProfile? profile)
    {
        if (profile is null)
        {
            return;
        }

        var updated = await _dialogs.EditHostAsync(profile).ConfigureAwait(true);
        if (updated is null)
        {
            return;
        }

        try
        {
            await AppServices.Profiles.UpsertAsync(updated).ConfigureAwait(true);
            await ReloadHostsAsync().ConfigureAwait(true);
            StatusMessage = $"Updated host {updated.DisplayName}.";
        }
        catch (Exception ex)
        {
            await _dialogs.ShowErrorAsync("Could not save the host", ex.Message).ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private async Task DeleteHostAsync(HostProfile? profile)
    {
        if (profile is null)
        {
            return;
        }

        var confirmed = await _dialogs
            .ConfirmAsync(
                "Delete host",
                $"Remove \u201c{profile.DisplayName}\u201d from the saved hosts? " +
                "The trusted host key is kept.",
                "Delete")
            .ConfigureAwait(true);

        if (!confirmed)
        {
            return;
        }

        try
        {
            if (IsConnected && string.Equals(
                RemotePane?.Title,
                profile.ToOptions(AppServices.KnownHosts.FilePath).Describe(),
                StringComparison.Ordinal))
            {
                Disconnect();
            }

            await AppServices.Profiles.DeleteAsync(profile.Id).ConfigureAwait(true);
            await ReloadHostsAsync().ConfigureAwait(true);
            StatusMessage = $"Removed host {profile.DisplayName}.";
        }
        catch (Exception ex)
        {
            await _dialogs.ShowErrorAsync("Could not delete the host", ex.Message).ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private void ClearFinishedTransfers()
    {
        for (var index = Transfers.Count - 1; index >= 0; index--)
        {
            var item = Transfers[index];
            if (item.IsFinished)
            {
                item.Finished -= OnTransferFinished;
                Transfers.RemoveAt(index);
            }
        }

        OnPropertyChanged(nameof(HasTransfers));
        OnPropertyChanged(nameof(TransferCountText));
    }

    [RelayCommand]
    private void CancelTransfer(TransferItemViewModel? item) => item?.Cancel();

    private async Task ReloadHostsAsync()
    {
        try
        {
            var profiles = await AppServices.Profiles.LoadAsync().ConfigureAwait(true);
            Hosts.Clear();
            foreach (var profile in profiles.OrderBy(profile => profile.DisplayName, StringComparer.OrdinalIgnoreCase))
            {
                Hosts.Add(profile);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            Hosts.Clear();
            await _dialogs
                .ShowErrorAsync("Saved hosts could not be read", ex.Message)
                .ConfigureAwait(true);
        }
    }

    private void OnTransferRequested(object? sender, TransferRequestData request)
    {
        _ = QueueTransfersAsync(sender, request);
    }

    private void OnDropRequested(object? sender, DropRequestData request)
    {
        // Remote pane raised the drop: the drag source is the local side -> upload.
        // Local pane raised the drop: the drag source is the remote side -> download.
        var isUpload = !ReferenceEquals(sender, LocalPane);
        _ = QueueDropAsync(request, isUpload);
    }

    private async Task QueueDropAsync(DropRequestData request, bool isUpload)
    {
        if (request.Entries.Count == 0)
        {
            return;
        }

        var remotePane = RemotePane;
        if (remotePane is null || remotePane.Provider is not RemoteFileProvider)
        {
            await _dialogs.ShowErrorAsync(
                "No host connected",
                "Connect to a Linux host before transferring files.").ConfigureAwait(true);
            return;
        }

        await QueueTransfersAsync(remotePane, new TransferRequestData(
            request.Entries,
            Move: false,
            DestinationFolder: request.DestinationFolder), isUpload: isUpload).ConfigureAwait(true);
    }

    private async Task QueueTransfersAsync(object? sender, TransferRequestData request, bool isUpload = false)
    {
        if (request.Entries.Count == 0)
        {
            return;
        }

        if (RemotePane is null || RemotePane.Provider is not RemoteFileProvider remote)
        {
            await _dialogs.ShowErrorAsync(
                "No host connected",
                "Connect to a Linux host before transferring files.").ConfigureAwait(true);
            return;
        }

        var isLocalSender = isUpload || ReferenceEquals(sender, LocalPane);
        var pending = new List<TransferRequest>();

        // Materialize one destination path per selected entry.
        var destinations = new List<(FileEntry entry, TransferRequest transfer)>();
        foreach (var entry in request.Entries)
        {
            destinations.Add(isLocalSender
                ? (entry, new TransferRequest
                {
                    Direction = TransferDirection.Upload,
                    LocalPath = entry.FullPath,
                    RemotePath = RemotePath.Combine(request.DestinationFolder ?? RemotePane.CurrentPath, entry.Name),
                    Recursive = entry.IsDirectory,
                    Move = request.Move,
                })
                : (entry, new TransferRequest
                {
                    Direction = TransferDirection.Download,
                    LocalPath = Path.Combine(request.DestinationFolder ?? LocalPane.CurrentPath, entry.Name),
                    RemotePath = entry.FullPath,
                    Recursive = entry.IsDirectory,
                    Move = request.Move,
                }));
        }

        // Precheck destinations and ask per entry before writing anything.
        foreach (var (entry, transfer) in destinations)
        {
            var destination = isLocalSender ? transfer.RemotePath : transfer.LocalPath;
            var exists = isLocalSender
                ? await remote.PathExistsAsync(destination).ConfigureAwait(true)
                : await LocalPane.Provider.PathExistsAsync(destination).ConfigureAwait(true);

            if (!exists)
            {
                pending.Add(transfer);
                continue;
            }

            var decision = await _dialogs
                .AskOverwriteAsync(entry.Name, entry.IsDirectory)
                .ConfigureAwait(true);

            if (decision == OverwriteDecision.Cancel)
            {
                return;
            }

            if (decision == OverwriteDecision.Skip)
            {
                continue;
            }

            pending.Add(transfer);
        }

        if (pending.Count == 0)
        {
            return;
        }

        foreach (var transfer in pending)
        {
            try
            {
                var job = AppServices.Transfers.Enqueue(remote.Backend, transfer);
                var item = new TransferItemViewModel(job, _dispatcher);
                item.Finished += OnTransferFinished;
                Transfers.Insert(0, item);
            }
            catch (Exception ex)
            {
                await _dialogs.ShowErrorAsync("Could not queue the transfer", ex.Message).ConfigureAwait(true);
            }
        }

        StatusMessage = $"{pending.Count} transfer{(pending.Count == 1 ? "" : "s")} queued.";
        OnPropertyChanged(nameof(HasTransfers));
        OnPropertyChanged(nameof(TransferCountText));
    }

    private async void OnTransferFinished(object? sender, EventArgs e)
    {
        if (sender is TransferItemViewModel item)
        {
            item.Finished -= OnTransferFinished;
            StatusMessage = item.HasError
                ? $"Transfer failed: {item.Title}"
                : $"Finished: {item.Title}";
        }

        try
        {
            await RefreshPanesAsync().ConfigureAwait(true);
        }
        catch (Exception)
        {
            // A refresh failure is already surfaced inside the pane.
        }
    }

    private async Task RefreshPanesAsync()
    {
        if (RemotePane is not null)
        {
            await RemotePane.RefreshAsync().ConfigureAwait(true);
        }

        await LocalPane.RefreshAsync().ConfigureAwait(true);
    }

    partial void OnRemotePaneChanged(FilePaneViewModel? oldValue, FilePaneViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.TransferRequested -= OnTransferRequested;
            oldValue.DropRequested -= OnDropRequested;
        }

        if (newValue is not null)
        {
            newValue.TransferRequested += OnTransferRequested;
            newValue.DropRequested += OnDropRequested;
        }
    }
}
