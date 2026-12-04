using System.IO;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WindowsLinuxExplorer.App.Services;
using WindowsLinuxExplorer.App.ViewModels;
using WindowsLinuxExplorer.Core.Models;

namespace WindowsLinuxExplorer.App;

public sealed partial class MainWindow : Window
{
    private readonly DialogService _dialogs = new();

    public MainWindow()
    {
        ViewModel = new MainViewModel(_dialogs, DispatcherQueue);
        InitializeComponent();

        if (MicaController.IsSupported())
        {
            SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
        }

        try
        {
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico"));
        }
        catch (Exception)
        {
            // Icon is best-effort; a missing/unreadable file should not prevent launch.
        }

        _dialogs.WindowHandle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Root.Loaded += OnRootLoaded;
        Closed += OnClosed;
    }

    public MainViewModel ViewModel { get; }

    private async void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        _dialogs.XamlRoot = Root.XamlRoot;
        await ViewModel.InitializeAsync();
    }

    private void OnClosed(object sender, WindowEventArgs args) => AppServices.Transfers.CancelAll();

    private void OnHostsMenuOpening(object? sender, object e)
    {
        HostsMenu.Items.Clear();

        if (ViewModel.Hosts.Count == 0)
        {
            HostsMenu.Items.Add(new MenuFlyoutItem
            {
                Text = "No saved hosts yet",
                IsEnabled = false,
            });
        }
        else
        {
            foreach (var host in ViewModel.Hosts)
            {
                var submenu = new MenuFlyoutSubItem { Text = host.DisplayName };

                var connect = new MenuFlyoutItem { Text = "Connect" };
                connect.Click += (_, _) => _ = ViewModel.ConnectAsync(host);
                submenu.Items.Add(connect);

                var edit = new MenuFlyoutItem { Text = "Edit…" };
                edit.Click += (_, _) => _ = ViewModel.EditHostCommand.ExecuteAsync(host);
                submenu.Items.Add(edit);

                var delete = new MenuFlyoutItem { Text = "Delete…" };
                delete.Click += (_, _) => _ = ViewModel.DeleteHostCommand.ExecuteAsync(host);
                submenu.Items.Add(delete);

                HostsMenu.Items.Add(submenu);
            }
        }

        HostsMenu.Items.Add(new MenuFlyoutSeparator());

        var add = new MenuFlyoutItem { Text = "Add host…" };
        add.Click += (_, _) => _ = ViewModel.AddHostCommand.ExecuteAsync(null);
        HostsMenu.Items.Add(add);
    }

    private void OnCancelTransferClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TransferItemViewModel item)
        {
            item.Cancel();
        }
    }
}
