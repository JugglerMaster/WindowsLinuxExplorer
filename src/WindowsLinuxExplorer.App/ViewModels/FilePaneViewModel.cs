using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WindowsLinuxExplorer.Core.Ssh;
using WindowsLinuxExplorer.Core.Storage;

using WindowsLinuxExplorer.App.Models;
using WindowsLinuxExplorer.App.Providers;
using WindowsLinuxExplorer.App.Services;

namespace WindowsLinuxExplorer.App.ViewModels;

public enum SortKey
{
    Name,
    Size,
    Modified
}

/// <summary>One breadcrumb segment in the path display.</summary>
public sealed class BreadcrumbSegment
{
    public BreadcrumbSegment(string label, string path, bool isCurrent)
    {
        Label = label;
        Path = path;
        IsCurrent = isCurrent;
    }

    public string Label { get; }

    public string Path { get; }

    public bool IsCurrent { get; }
}

/// <summary>Payload for the transfer event: the selected entries and whether they move.</summary>
public sealed record TransferRequestData(IReadOnlyList<FileEntry> Entries, bool Move, string? DestinationFolder = null);

/// <summary>Payload for the drop event: the dragged remote entries and the destination folder to transfer them into.</summary>
public sealed record DropRequestData(IReadOnlyList<FileEntry> Entries, string DestinationFolder);

/// <summary>One side of the dual-pane browser.</summary>
public sealed partial class FilePaneViewModel : ObservableObject
{
    private readonly IFileProvider _provider;
    private readonly IDialogService _dialogs;
    private readonly SettingsStore? _settings;
    private CancellationTokenSource? _navigation;
    private List<FileEntry> _allItems = [];

    public FilePaneViewModel(IFileProvider provider, string title, IDialogService dialogs, SettingsStore? settings = null)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _settings = settings;
        Title = title;
    }

    public string Title { get; }

    public IFileProvider Provider => _provider;

    public bool IsRemote => _provider.IsRemote;

    public bool SupportsPermissions => _provider.SupportsPermissions;

    public bool IsLocal => !_provider.IsRemote;

    public string TransferLabel => IsRemote ? "Download" : "Upload";

    public string TransferGlyph => IsRemote ? "" : "";

    public string MoveLabel => "Move";

    public string MoveGlyph => "";

    public event EventHandler? PathChanged;

    public event EventHandler<TransferRequestData>? TransferRequested;

    public event EventHandler<DropRequestData>? DropRequested;

    /// <summary>Called by the view when a remote entry drop is accepted into a local folder; a transfer is queued.</summary>
    public void NotifyDrop(IReadOnlyList<FileEntry> entries, string destinationFolder)
        => DropRequested?.Invoke(this, new DropRequestData(entries, destinationFolder));

    #region Observable state

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyPropertyChangedFor(nameof(ExactlyOneSelected))]
    [NotifyPropertyChangedFor(nameof(SelectedCount))]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    [NotifyCanExecuteChangedFor(nameof(TransferCommand))]
    [NotifyCanExecuteChangedFor(nameof(MoveCommand))]
    [NotifyCanExecuteChangedFor(nameof(PermissionsCommand))]
    private ObservableCollection<FileEntry> _selectedItems = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EntryCountText))]
    private ObservableCollection<FileEntry> _items = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortLabel))]
    private SortKey _sortKey = SortKey.Name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortLabel))]
    private bool _sortDescending;

    [ObservableProperty]
    private bool _showHidden = true;

    [ObservableProperty]
    private bool _pathEditMode;

    [ObservableProperty]
    private string _currentPath = string.Empty;

    [ObservableProperty]
    private string _pathInput = string.Empty;

    [ObservableProperty]
    private string _filterText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    [ObservableProperty]
    private bool _isBusy;

    #endregion

    public string SortLabel => $"{SortKey}{(SortDescending ? "▲" : "")}";

    public int SelectedCount => SelectedItems.Count;

    public bool HasSelection => SelectedItems.Count > 0;

    public bool ExactlyOneSelected => SelectedItems.Count == 1;

    public bool CanChangePermissions => HasSelection && SupportsPermissions;

    public string EntryCountText => Items.Count == 1 ? "1 item" : $"{Items.Count} items";

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool CanGoUp =>
        !string.IsNullOrEmpty(CurrentPath) &&
        !string.Equals(CurrentPath, _provider.GetParent(CurrentPath), StringComparison.OrdinalIgnoreCase);

    public void SetPathEditMode(bool value) => PathEditMode = value;

    public void EnterPathEditMode()
    {
        PathInput = CurrentPath;
        SetPathEditMode(true);
    }

    public void ExitPathEditMode()
    {
        SetPathEditMode(false);
        PathInput = CurrentPath;
    }

    public void SetShowHidden(bool value)
    {
        if (ShowHidden == value)
        {
            return;
        }

        ShowHidden = value;
        RebuildItems();
        TryNotify(nameof(HasSelection));
        TryNotify(nameof(ExactlyOneSelected));
        TryNotify(nameof(SelectedCount));
        PersistShowHidden(value);
    }

    private void PersistShowHidden(bool value)
    {
        _ = PersistShowHiddenAsync(value);
    }

    private async Task PersistShowHiddenAsync(bool value)
    {
        if (_settings is null)
        {
            return;
        }

        try
        {
            if (IsLocal)
            {
                await _settings.SaveShowHiddenLocalAsync(value).ConfigureAwait(false);
            }
            else
            {
                await _settings.SaveShowHiddenRemoteAsync(value).ConfigureAwait(false);
            }
        }
        catch
        {
            // A failed preference write must not disrupt the UI.
        }
    }

    public void ToggleShowHidden() => SetShowHidden(!ShowHidden);

    public void SetSortKey(SortKey key)
    {
        if (SortKey == key)
        {
            SortDescending = !SortDescending;
        }
        else
        {
            SortKey = key;
            SortDescending = false;
        }

        RebuildItems();
        TryNotify(nameof(SortLabel));
        TryNotify(nameof(EntryCountText));
    }

    public void SetFilterText(string text)
    {
        var trimmed = text ?? string.Empty;
        if (trimmed == FilterText)
        {
            return;
        }

        FilterText = trimmed;
        RebuildItems();
    }

    public void SetPathInput(string value)
    {
        var trimmed = value ?? string.Empty;
        if (trimmed == PathInput)
        {
            return;
        }

        PathInput = trimmed;
        TryNotify(nameof(PathInput));
    }

    public void SetSelection(IEnumerable<FileEntry> items)
    {
        var list = items is List<FileEntry> ? (List<FileEntry>)items : items.ToList();
        SelectedItems = new ObservableCollection<FileEntry>(list);
        TryNotify(nameof(HasSelection));
        TryNotify(nameof(ExactlyOneSelected));
        TryNotify(nameof(SelectedCount));
    }

    public void ClearSelection() => SetSelection(new List<FileEntry>());

    public void TryNotify(string propertyName) => OnPropertyChanged(propertyName);

    public IReadOnlyList<BreadcrumbSegment> Breadcrumbs
    {
        get
        {
            if (string.IsNullOrWhiteSpace(CurrentPath))
            {
                return new List<BreadcrumbSegment>();
            }

            return IsLocal ? BuildLocalBreadcrumbs() : BuildRemoteBreadcrumbs();
        }
    }

    public FileEntry? SelectedEntry => HasSelection ? SelectedItems.FirstOrDefault() : null;

    private void RebuildItems()
    {
        var visible = (ShowHidden ? _allItems.Where(_ => true) : _allItems.Where(e => !e.IsHidden)).ToList();

        if (!string.IsNullOrWhiteSpace(FilterText))
        {
            visible = visible.Where(e =>
                e.Name.Contains(FilterText, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var directories = visible.Where(e => e.IsDirectory).ToList();
        var files = visible.Where(e => !e.IsDirectory).ToList();

        var sortedDirectories = SortEntries(directories, SortKey, SortDescending);
        var sortedFiles = SortEntries(files, SortKey, SortDescending);

        var items = sortedDirectories.Concat(sortedFiles).ToList();
        SetSelection([]);
        Items = new ObservableCollection<FileEntry>(items);

        TryNotify(nameof(Items));
        TryNotify(nameof(EntryCountText));
    }

    private static List<FileEntry> SortEntries(List<FileEntry> entries, SortKey key, bool descending)
    {
        var sorted = key switch
        {
            SortKey.Name => entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase),
            SortKey.Size => entries.OrderBy(e => e.Size).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase),
            SortKey.Modified => entries
                .OrderBy(e => e.Modified ?? DateTime.MinValue)
                .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase),
            _ => entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase),
        };

        return descending ? sorted.Reverse().ToList() : sorted.ToList();
    }

    private List<BreadcrumbSegment> BuildLocalBreadcrumbs()
    {
        var segments = new List<BreadcrumbSegment>();

        var root = Path.GetPathRoot(CurrentPath);
        if (root is null)
        {
            return segments;
        }

        var drive = root.TrimEnd('\\', '/');
        var relative = CurrentPath.Length > root.Length ? CurrentPath[root.Length..] : string.Empty;
        relative = relative.Trim('\\', '/');

        segments.Add(new BreadcrumbSegment(drive, root, relative.Length == 0));

        var accumulated = root;
        var parts = relative.Split('\\', '/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            accumulated = Path.Combine(accumulated, parts[i]);
            segments.Add(new BreadcrumbSegment(parts[i], accumulated, i == parts.Length - 1));
        }

        return segments;
    }

    private List<BreadcrumbSegment> BuildRemoteBreadcrumbs()
    {
        var segments = new List<BreadcrumbSegment>();

        var trimmed = CurrentPath.TrimEnd('/');
        var parts = trimmed.Split('/', StringSplitOptions.RemoveEmptyEntries);

        segments.Add(new BreadcrumbSegment("/", "/", parts.Length == 0));

        var accumulated = "/";
        for (var i = 0; i < parts.Length; i++)
        {
            accumulated = accumulated == "/" ? "/" + parts[i] : accumulated + "/" + parts[i];
            segments.Add(new BreadcrumbSegment(parts[i], accumulated, i == parts.Length - 1));
        }

        return segments;
    }

    #region Lifecycle and navigation

    public async Task InitializeAsync(string? preferredPath, CancellationToken cancellationToken = default)
    {
        var start = await _provider.ResolveInitialPathAsync(preferredPath, cancellationToken).ConfigureAwait(true);
        await NavigateAsync(start, cancellationToken).ConfigureAwait(true);
    }

    public async Task NavigateAsync(string path, CancellationToken cancellationToken = default)
    {
        string normalized;
        try
        {
            normalized = _provider.Normalize(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            ErrorMessage = ex.Message;
            return;
        }

        _navigation?.Cancel();
        _navigation?.Dispose();
        _navigation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = _navigation.Token;

        IsBusy = true;
        ErrorMessage = null;

        try
        {
            var entries = await _provider.ListAsync(normalized, token).ConfigureAwait(true);
            if (token.IsCancellationRequested || string.IsNullOrEmpty(normalized))
            {
                return;
            }

            _allItems = entries.ToList();
            RebuildItems();

            CurrentPath = normalized;
            PathInput = normalized;
            PathEditMode = false;

            TryNotify(nameof(CanGoUp));
            PathChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer navigation.
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsBusy = false;
            }
        }
    }

    public Task RefreshAsync() =>
        string.IsNullOrEmpty(CurrentPath) ? Task.CompletedTask : NavigateAsync(CurrentPath);

    public Task GoUpAsync() =>
        CanGoUp ? NavigateAsync(_provider.GetParent(CurrentPath)) : Task.CompletedTask;

    public Task NavigateFromInputAsync() =>
        string.IsNullOrWhiteSpace(PathInput) ? Task.CompletedTask : NavigateAsync(PathInput.Trim());

    public Task NavigateToBreadcrumbAsync(string path) => NavigateAsync(path);

    /// <summary>Opens a file in the system's default handler. Directories navigate.</summary>
    public async Task OpenItemAsync(FileEntry entry, CancellationToken cancellationToken = default)
    {
        if (entry is null)
        {
            return;
        }

        if (entry.IsDirectory)
        {
            await NavigateAsync(entry.FullPath, cancellationToken).ConfigureAwait(true);
            return;
        }

        ErrorMessage = null;

        try
        {
            if (IsLocal)
            {
                FileOpener.OpenLocal(entry.FullPath);
            }
            else
            {
                if (_provider is not RemoteFileProvider remote)
                {
                    throw new InvalidOperationException("The remote provider is not available.");
                }

                await FileOpener.OpenRemoteFileAsync(remote.Backend, entry, cancellationToken).ConfigureAwait(true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SshException or InvalidOperationException or FileNotFoundException or ArgumentException)
        {
            ErrorMessage = $"Open: {ex.Message}";
        }
    }

    public void ClearError() => ErrorMessage = null;

    #endregion

    #region Commands and helpers

    [RelayCommand]
    private Task Refresh() => RefreshAsync();

    [RelayCommand]
    private Task GoUp() => GoUpAsync();

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Transfer()
    {
        if (SelectedItems.Count > 0)
        {
            TransferRequested?.Invoke(this, new TransferRequestData(SelectedItems.ToList(), Move: false));
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Move()
    {
        if (SelectedItems.Count > 0)
        {
            TransferRequested?.Invoke(this, new TransferRequestData(SelectedItems.ToList(), Move: true));
        }
    }

    [RelayCommand]
    private void ToggleHidden() => ToggleShowHidden();

    [RelayCommand]
    private void SortName() => SetSortKey(SortKey.Name);

    [RelayCommand]
    private void SortSize() => SetSortKey(SortKey.Size);

    [RelayCommand]
    private void SortModified() => SetSortKey(SortKey.Modified);

    [RelayCommand]
    private async Task NewFolderAsync()
    {
        if (string.IsNullOrEmpty(CurrentPath))
        {
            return;
        }

        var name = await _dialogs.PromptAsync("New folder", "Folder name", "New folder");
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        name = name.Trim();
        if (!IsValidName(name, out var problem))
        {
            ErrorMessage = problem;
            return;
        }

        await RunAsync("Create folder", () => _provider.CreateDirectoryAsync(_provider.Combine(CurrentPath, name)));
    }

    [RelayCommand(CanExecute = nameof(ExactlyOneSelected))]
    private async Task RenameAsync()
    {
        if (!ExactlyOneSelected || string.IsNullOrEmpty(CurrentPath))
        {
            return;
        }

        var entry = SelectedItems[0];
        var name = await _dialogs.PromptAsync("Rename", "New name", entry.Name);
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        name = name.Trim();
        if (string.Equals(name, entry.Name, StringComparison.Ordinal))
        {
            return;
        }

        if (!IsValidName(name, out var problem))
        {
            ErrorMessage = problem;
            return;
        }

        var destination = _provider.Combine(CurrentPath, name);
        await RunAsync("Rename", () => _provider.RenameAsync(entry.FullPath, destination));
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteAsync()
    {
        var selection = SelectedItems.ToList();
        if (selection.Count == 0)
        {
            return;
        }

        var count = selection.Count;
        var isSingle = count == 1;
        var message = isSingle && selection[0].IsDirectory
            ? $"Delete the folder ‚{selection[0].Name}‚ and everything inside it? This cannot be undone."
            : isSingle
                ? $"Delete ‚{selection[0].Name}‚? This cannot be undone."
                : $"Delete {count} items, including everything inside folders? This cannot be undone.";

        if (!await _dialogs.ConfirmAsync("Delete", message, "Delete"))
        {
            return;
        }

        ClearSelection();

        IsBusy = true;
        ErrorMessage = null;
        var failures = new List<string>();

        try
        {
            foreach (var entry in selection)
            {
                try
                {
                    await _provider.DeleteAsync(entry).ConfigureAwait(true);
                }
                catch (Exception ex)
                {
                    failures.Add($"{entry.Name}: {ex.Message}");
                }
            }

            await RefreshAsync().ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }

        if (failures.Count > 0)
        {
            ErrorMessage = $"Delete: {failures.Count} of {selection.Count} entries could not be deleted. {failures[0]}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanChangePermissions))]
    private async Task PermissionsAsync()
    {
        var selection = SelectedItems.ToList();
        if (selection.Count == 0 || !SupportsPermissions)
        {
            return;
        }

        var isSingle = selection.Count == 1;
        var initial = isSingle && selection[0].Mode is { } current
            ? UnixMode.ToOctal(current)
            : string.Empty;

        var text = await _dialogs.PromptAsync(
            "Permissions",
            isSingle ? "New octal mode (for example 644 or 755)" : "New octal mode applied to all selected",
            initial);

        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        int mode;
        try
        {
            mode = UnixMode.ParseOctal(text);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            ErrorMessage = ex.Message;
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        var failures = 0;

        try
        {
            foreach (var entry in selection)
            {
                try
                {
                    await _provider.SetPermissionsAsync(entry.FullPath, mode).ConfigureAwait(true);
                }
                catch (Exception ex)
                {
                    failures++;
                    ErrorMessage = $"Change permissions: {entry.Name}: {ex.Message}";
                }
            }

            await RefreshAsync().ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }

        if (failures > 0 && string.IsNullOrWhiteSpace(ErrorMessage))
        {
            ErrorMessage = $"Change permissions: {failures} of {selection.Count} entries failed.";
        }
    }

    private async Task RunAsync(string operation, Func<Task> action)
    {
        IsBusy = true;
        ErrorMessage = null;

        try
        {
            await action().ConfigureAwait(true);
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"{operation}: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static bool IsValidName(string name, out string problem)
    {
        if (name is "." or "..")
        {
            problem = "That name is reserved.";
            return false;
        }

        if (name.Contains('/') || name.Contains('\\') || name.Contains('\0'))
        {
            problem = "A name cannot contain slashes or NUL.";
            return false;
        }

        problem = string.Empty;
        return true;
    }

    #endregion
}
