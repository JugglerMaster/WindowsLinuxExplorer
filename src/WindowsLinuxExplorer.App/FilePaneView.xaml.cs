using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

using System.ComponentModel;
using WindowsLinuxExplorer.App.Models;
using WindowsLinuxExplorer.App.ViewModels;

namespace WindowsLinuxExplorer.App.Views;

/// <summary>One pane of the dual-pane browser.</summary>
public sealed partial class FilePaneView : UserControl
{
    public static readonly DependencyProperty PaneProperty = DependencyProperty.Register(
        nameof(Pane),
        typeof(FilePaneViewModel),
        typeof(FilePaneView),
        new PropertyMetadata(null, OnPaneChanged));

    private const string EntrySeparator = "\u001f";
    private const char EntrySeparatorChar = '\u001f';

    private FilePaneViewModel? _paneSubscribedTo;
    private PropertyChangedEventHandler? _breadcrumbListener;

    public FilePaneView()
    {
        InitializeComponent();
        EntryList.DragItemsStarting += OnDragItemsStarting;
        EntryList.DragOver += OnEntryListDragOver;
        EntryList.Drop += OnEntryListDrop;
        EntryList.AllowDrop = false;
    }

    public FilePaneViewModel? Pane
    {
        get => (FilePaneViewModel?)GetValue(PaneProperty);
        set => SetValue(PaneProperty, value);
    }

    private static void OnPaneChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (FilePaneView)d;

        var hasPane = e.NewValue is not null;
        view.DataContext = e.NewValue;
        view.ContentRoot.Visibility = hasPane ? Visibility.Visible : Visibility.Collapsed;
        view.EmptyState.Visibility = hasPane ? Visibility.Collapsed : Visibility.Visible;

        var pane = e.NewValue as FilePaneViewModel;
        view.EntryList.CanDragItems = pane is not null;
        view.EntryList.AllowDrop = pane is not null;

        view.UnsubscribePane();
        if (pane is not null)
        {
            view.SubscribePane(pane);
            view.RebuildBreadcrumbs();
        }
    }

    private void SubscribePane(FilePaneViewModel pane)
    {
        _breadcrumbListener = (_, _) => RebuildBreadcrumbs();
        pane.PropertyChanged += _breadcrumbListener;
        EntryList.SelectionChanged += OnSelectionChanged;
        _paneSubscribedTo = pane;
    }

    private void UnsubscribePane()
    {
        if (_paneSubscribedTo is { } pane && _breadcrumbListener is { } listener)
        {
            pane.PropertyChanged -= listener;
        }

        EntryList.SelectionChanged -= OnSelectionChanged;
        _paneSubscribedTo = null;
        _breadcrumbListener = null;
    }

    private void RebuildBreadcrumbs()
    {
        BreadcrumbStrip.Children.Clear();
        if (Pane is null)
        {
            return;
        }

        var segments = Pane.Breadcrumbs;
        for (int i = 0; i < segments.Count; i++)
        {
            if (i > 0)
            {
                var separator = new TextBlock
                {
                    Text = " / ",
                    Style = (Style)Resources["BreadcrumbStyle"],
                    IsHitTestVisible = false,
                };
                BreadcrumbStrip.Children.Add(separator);
            }

            var targetPath = segments[i].Path;
            // The current segment renders but is not clickable. Disabled crumbs let taps through so the bar stays editable.
            var crumb = new TextBlock
            {
                Text = segments[i].Label,
                Style = (Style)Resources["BreadcrumbStyle"],
                IsHitTestVisible = !segments[i].IsCurrent,
                Opacity = segments[i].IsCurrent ? 1.0 : 0.7,
            };
            if (!segments[i].IsCurrent)
            {
                crumb.Tapped += async (_, args) =>
                {
                    args.Handled = true;
                    if (Pane is not null)
                    {
                        await Pane.NavigateToBreadcrumbAsync(targetPath);
                    }
                };
            }
            BreadcrumbStrip.Children.Add(crumb);
        }
    }

    private void OnFilterKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            FilterBox.Text = string.Empty;
        }
    }

    private async void OnEntryDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (Pane is null)
        {
            return;
        }

        var entry = (e.OriginalSource as FrameworkElement)?.DataContext as FileEntry
            ?? Pane.SelectedEntry;

        if (entry is not null)
        {
            await Pane.OpenItemAsync(entry);
        }
    }

    private async void OnEntryKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (Pane is null)
        {
            return;
        }

        if (e.Key == VirtualKey.F5)
        {
            e.Handled = true;
            Pane.TransferCommand.Execute(null);
            return;
        }

        if (e.Key == VirtualKey.F6)
        {
            e.Handled = true;
            Pane.MoveCommand.Execute(null);
            return;
        }

        if (e.Key == VirtualKey.Enter && Pane.SelectedEntry is { } entry)
        {
            e.Handled = true;

            if (entry.IsDirectory)
            {
                await Pane.NavigateAsync(entry.FullPath);
            }
            else
            {
                Pane.TransferCommand.Execute(null);
            }
        }
        else if (e.Key == VirtualKey.Back)
        {
            e.Handled = true;
            await Pane.GoUpAsync();
        }
    }

    private void OnPathBarTapped(object sender, TappedRoutedEventArgs e)
    {
        if (Pane is null)
        {
            return;
        }

        if (IsDescendantOf(e.OriginalSource as FrameworkElement, PathBox))
        {
            // Clicks inside the editable box focus it but don't reset its contents.
            return;
        }

        if (IsDescendantOf(e.OriginalSource as FrameworkElement, GoButton))
        {
            // The Go button handles its own clicks.
            return;
        }

        if (Pane.PathEditMode)
        {
            FocusAndSelectPathBox();
            return;
        }

        EnterEditModeAndFocus();
    }

    private async void OnGoButtonClick(object sender, RoutedEventArgs e)
    {
        if (Pane is null)
        {
            return;
        }

        if (Pane.PathEditMode)
        {
            await Pane.NavigateFromInputAsync();
            return;
        }

        EnterEditModeAndFocus();
    }

    private async void OnPathKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (Pane is null)
        {
            return;
        }

        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            await Pane.NavigateFromInputAsync();
            return;
        }

        if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            Pane.ExitPathEditMode();
        }
    }

    private void EnterEditModeAndFocus()
    {
        if (Pane is null)
        {
            return;
        }

        Pane.EnterPathEditMode();
        FocusAndSelectPathBox();
    }

    private void FocusAndSelectPathBox()
    {
        PathBox.Focus(FocusState.Programmatic);
        PathBox.SelectAll();
    }

    private static bool IsDescendantOf(FrameworkElement? element, DependencyObject ancestor)
    {
        for (var current = element; current is not null; current = current.Parent as FrameworkElement)
        {
            if (current == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    private void OnSelectionChanged(object sender, object args)
    {
        if (Pane is null)
        {
            return;
        }

        Pane.SetSelection(EntryList.SelectedItems.OfType<FileEntry>());
    }

    private void OnDragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        if (Pane is null)
        {
            return;
        }

        var entries = e.Items.OfType<FileEntry>().ToArray();
        if (entries.Length == 0)
        {
            return;
        }

        e.Data.SetText(string.Join('\n', entries.Select(EncodeEntry)));
        e.Data.RequestedOperation = DataPackageOperation.Copy;
    }

    private void OnEntryListDragOver(object sender, DragEventArgs e)
    {
        if (Pane is null)
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }

        if (Pane.IsLocal)
        {
            // The local pane only accepts drags produced by this app (remote files -> download).
            e.AcceptedOperation = e.DataView.Contains(StandardDataFormats.Text)
                ? DataPackageOperation.Copy
                : DataPackageOperation.None;
            return;
        }

        // The remote pane accepts drags produced by this app and file-explorer file drops (-> upload).
        e.AcceptedOperation = e.DataView.Contains(StandardDataFormats.Text)
            || e.DataView.Contains(StandardDataFormats.StorageItems)
            ? DataPackageOperation.Copy
            : DataPackageOperation.None;
    }

    private async void OnEntryListDrop(object sender, DragEventArgs e)
    {
        if (Pane is null)
        {
            return;
        }

        var deferral = e.GetDeferral();
        IReadOnlyList<FileEntry> entries;
        try
        {
            entries = await ReadDropEntriesAsync(e.DataView, Pane.IsLocal);
        }
        catch
        {
            deferral.Complete();
            return;
        }
        deferral.Complete();

        if (entries.Count > 0)
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.Handled = true;
            RaiseDropRequested(entries, Pane.CurrentPath);
        }
    }

    private async void OnItemDrop(object sender, DragEventArgs e)
    {
        if (Pane is null)
        {
            return;
        }

        // Only directories consume the drop here; files bubble to the ListView handler and land in the current folder.
        if (sender is not FrameworkElement item || item.DataContext is not FileEntry entry || !entry.IsDirectory)
        {
            return;
        }

        var deferral = e.GetDeferral();
        IReadOnlyList<FileEntry> entries;
        try
        {
            entries = await ReadDropEntriesAsync(e.DataView, Pane.IsLocal);
        }
        catch
        {
            deferral.Complete();
            return;
        }
        deferral.Complete();

        if (entries.Count > 0)
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.Handled = true;
            RaiseDropRequested(entries, entry.FullPath);
        }
    }

    private void RaiseDropRequested(IReadOnlyList<FileEntry> entries, string destinationFolder)
    {
        Pane?.NotifyDrop(entries, destinationFolder);
    }

    private static string EncodeEntry(FileEntry entry) =>
        string.Join(EntrySeparator, entry.FullPath, entry.Name, entry.IsDirectory ? "1" : "0");

    private static async Task<IReadOnlyList<FileEntry>> ReadDropEntriesAsync(Windows.ApplicationModel.DataTransfer.DataPackageView dataView, bool isLocalPane)
    {
        // Internal drag payload (encoded FileEntry lines).
        if (dataView.Contains(StandardDataFormats.Text))
        {
            var text = await dataView.GetTextAsync();
            var decoded = DecodePayload(text);
            if (decoded.Count > 0)
            {
                return decoded;
            }
        }

        // Explorer file drop (remote pane only): upload the dropped paths.
        if (!isLocalPane && dataView.Contains(StandardDataFormats.StorageItems))
        {
            try
            {
                var items = await dataView.GetStorageItemsAsync();
                var entries = new List<FileEntry>();

                foreach (var item in items)
                {
                    var path = item.Path;
                    if (string.IsNullOrWhiteSpace(path))
                    {
                        continue;
                    }

                    var normalized = path.TrimEnd('\\', '/');
                    var name = Path.GetFileName(normalized);
                    entries.Add(new FileEntry
                    {
                        FullPath = path,
                        Name = name,
                        IsDirectory = Directory.Exists(path),
                    });
                }

                if (entries.Count > 0)
                {
                    return entries;
                }
            }
            catch
            {
                // Fall through to the empty result.
            }
        }

        return [];
    }

    private static IReadOnlyList<FileEntry> DecodePayload(string text)
    {
        var entries = new List<FileEntry>();

        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split(EntrySeparatorChar);
            if (parts.Length != 3)
            {
                continue;
            }

            if (parts[2] is not ("0" or "1"))
            {
                continue;
            }

            entries.Add(new FileEntry
            {
                FullPath = parts[0],
                Name = parts[1],
                IsDirectory = parts[2] == "1",
            });
        }

        return entries;
    }

    private void OnErrorClosed(InfoBar sender, InfoBarClosedEventArgs args) => Pane?.ClearError();
}
