using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

using System.ComponentModel;
using WindowsLinuxExplorer.App.Models;
using WindowsLinuxExplorer.App.ViewModels;

namespace WindowsLinuxExplorer.App.Views;

public sealed partial class FilePaneView : UserControl
{
    public static readonly DependencyProperty PaneProperty = DependencyProperty.Register(
        nameof(Pane),
        typeof(FilePaneViewModel),
        typeof(FilePaneView),
        new PropertyMetadata(null, OnPaneChanged));

    private FilePaneViewModel? _paneSubscribedTo;
    private PropertyChangedEventHandler? _breadcrumbListener;

    public FilePaneView()
    {
        InitializeComponent();
    }

    public FilePaneViewModel? Pane
    {
        get => (FilePaneViewModel?)GetValue(PaneProperty);
        set => SetValue(PaneProperty, value);
    }

    private static void OnPaneChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (FilePaneView)d;
        view.DataContext = e.NewValue;

        var hasPane = e.NewValue is not null;
        view.ContentRoot.Visibility = hasPane ? Visibility.Visible : Visibility.Collapsed;
        view.EmptyState.Visibility = hasPane ? Visibility.Collapsed : Visibility.Visible;

        view.UnsubscribePane();
        if (e.NewValue is FilePaneViewModel changed)
        {
            view.SubscribePane(changed);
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
                };
                BreadcrumbStrip.Children.Add(separator);
            }

            var crumb = new TextBlock
            {
                Text = segments[i].Label,
                Style = (Style)Resources["BreadcrumbStyle"],
                IsHitTestVisible = false,
            };
            BreadcrumbStrip.Children.Add(crumb);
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

        if (entry is { IsDirectory: true })
        {
            await Pane.NavigateAsync(entry.FullPath);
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

    private async void OnPathKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && Pane is not null)
        {
            e.Handled = true;
            await Pane.NavigateFromInputAsync();
        }
    }

    private void OnSelectionChanged(object sender, object args)
    {
        if (Pane is null)
        {
            return;
        }

        Pane.SetSelection(EntryList.SelectedItems.OfType<FileEntry>());
    }

    private void OnErrorClosed(InfoBar sender, InfoBarClosedEventArgs args) => Pane?.ClearError();
}
