using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Storage.Pickers;
using WindowsLinuxExplorer.Core.Models;
using WindowsLinuxExplorer.Core.Ssh;

namespace WindowsLinuxExplorer.App.Services;

/// <summary>ContentDialog based implementation of <see cref="IDialogService"/>.</summary>
public sealed class DialogService : IDialogService
{
    private static readonly SolidColorBrush ErrorBrush =
        new(Windows.UI.Color.FromArgb(255, 196, 43, 28));

    /// <summary>Set by the window once its content exists.</summary>
    public XamlRoot? XamlRoot { get; set; }

    /// <summary>Window handle used to anchor file pickers.</summary>
    public nint WindowHandle { get; set; }

    public async Task<HostProfile?> EditHostAsync(HostProfile? existing)
    {
        var name = new TextBox
        {
            Header = "Display name",
            PlaceholderText = "Optional, e.g. Build server",
            Text = existing?.Name ?? string.Empty,
        };

        var host = new TextBox
        {
            Header = "Host",
            PlaceholderText = "server.example.com",
            Text = existing?.Host ?? string.Empty,
        };

        var port = new NumberBox
        {
            Header = "Port",
            Value = existing?.Port ?? 22,
            Minimum = 1,
            Maximum = 65535,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            SmallChange = 1,
            LargeChange = 100,
        };

        var user = new TextBox
        {
            Header = "User",
            PlaceholderText = "deploy",
            Text = existing?.User ?? string.Empty,
        };

        var identity = new TextBox
        {
            Header = "Private key (optional)",
            PlaceholderText = "Use ssh-agent and the default keys",
            Text = existing?.IdentityFile ?? string.Empty,
        };

        var browse = new Button
        {
            Content = "Browse…",
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 4),
        };

        var identityRow = new Grid { ColumnSpacing = 8 };
        identityRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        identityRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        identityRow.Children.Add(identity);
        Grid.SetColumn(browse, 1);
        identityRow.Children.Add(browse);

        var start = new TextBox
        {
            Header = "Start folder (optional)",
            PlaceholderText = "Home directory",
            Text = existing?.RemoteStartPath ?? string.Empty,
        };

        var error = new TextBlock
        {
            Foreground = ErrorBrush,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };

        var panel = new StackPanel
        {
            Spacing = 12,
            MinWidth = 420,
            Children =
            {
                name,
                host,
                port,
                user,
                identityRow,
                start,
                new TextBlock
                {
                    Text = "Keys and ssh-agent are used for authentication. Passwords are never stored.",
                    TextWrapping = TextWrapping.Wrap,
                    Opacity = 0.7,
                    Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
                },
                error,
            },
        };

        var dialog = new ContentDialog
        {
            Title = existing is null ? "Add host" : "Edit host",
            Content = panel,
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };

        browse.Click += async (_, _) =>
        {
            var path = await PickIdentityFileAsync();
            if (!string.IsNullOrEmpty(path))
            {
                identity.Text = path;
            }
        };

        HostProfile? result = null;
        dialog.PrimaryButtonClick += (_, args) =>
        {
            var profile = Validate();
            if (profile is null)
            {
                args.Cancel = true;
            }
            else
            {
                result = profile;
            }
        };

        return await ShowAsync(dialog) == ContentDialogResult.Primary ? result : null;

        HostProfile? Validate()
        {
            var hostText = host.Text.Trim();
            var userText = user.Text.Trim();
            var startText = start.Text.Trim();
            var keyText = identity.Text.Trim();

            if (hostText.Length == 0)
            {
                return Fail("Host is required.");
            }

            if (userText.Length == 0)
            {
                return Fail("User is required.");
            }

            if (double.IsNaN(port.Value) || port.Value < 1 || port.Value > 65535)
            {
                return Fail("Port must be between 1 and 65535.");
            }

            if (startText.Length > 0 && !startText.StartsWith('/'))
            {
                return Fail("The start folder must be an absolute path, for example /srv/app.");
            }

            if (keyText.Length > 0 && !File.Exists(keyText))
            {
                return Fail($"The identity file '{keyText}' does not exist.");
            }

            error.Visibility = Visibility.Collapsed;

            var profile = new HostProfile
            {
                Id = existing?.Id ?? Guid.NewGuid(),
                Name = name.Text.Trim(),
                Host = hostText,
                Port = (int)port.Value,
                User = userText,
                IdentityFile = keyText.Length == 0 ? null : keyText,
                RemoteStartPath = startText,
                LastConnectedUtc = existing?.LastConnectedUtc,
            };

            return profile;
        }

        HostProfile? Fail(string message)
        {
            error.Text = message;
            error.Visibility = Visibility.Visible;
            return null;
        }
    }

    public async Task<bool> ConfirmHostKeyAsync(HostKeyUnknownException exception)
    {
        var keys = new StackPanel { Spacing = 6 };

        foreach (var key in exception.Keys)
        {
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock
            {
                Text = key.KeyType,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.7,
            });

            var fingerprint = new TextBlock
            {
                Text = key.Fingerprint,
                FontFamily = new FontFamily("Consolas"),
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            };
            Grid.SetColumn(fingerprint, 1);
            row.Children.Add(fingerprint);
            keys.Children.Add(row);
        }

        var panel = new StackPanel
        {
            Spacing = 12,
            MinWidth = 460,
            Children =
            {
                new TextBlock
                {
                    Text =
                        $"The authenticity of '{exception.Target}' has not been established yet. " +
                        "Compare these fingerprints with the server administrator before you continue.",
                    TextWrapping = TextWrapping.Wrap,
                },
                keys,
                new TextBlock
                {
                    Text = "Trusting the wrong key would make the connection interceptable.",
                    TextWrapping = TextWrapping.Wrap,
                    Opacity = 0.7,
                    Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
                },
            },
        };

        var dialog = new ContentDialog
        {
            Title = "Unknown host key",
            Content = panel,
            PrimaryButtonText = "Trust and connect",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };

        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    public async Task<bool> ConfirmAsync(string title, string message, string primaryText = "Continue")
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 460,
            },
            PrimaryButtonText = primaryText,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };

        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    public async Task<string?> PromptAsync(string title, string label, string initialValue)
    {
        var box = new TextBox
        {
            Header = label,
            Text = initialValue,
            SelectionStart = 0,
            SelectionLength = initialValue.Length,
            MinWidth = 360,
        };

        var dialog = new ContentDialog
        {
            Title = title,
            Content = box,
            PrimaryButtonText = "OK",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };

        var result = await ShowAsync(dialog);
        return result == ContentDialogResult.Primary ? box.Text : null;
    }

    public async Task<OverwriteDecision> AskOverwriteAsync(string entryName, bool isDirectory)
    {
        var dialog = new ContentDialog
        {
            Title = "Overwrite existing?",
            Content = new TextBlock
            {
                Text = $"{(isDirectory ? "Folder" : "File")} «{entryName}» already exists in the destination.",
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 420,
            },
            PrimaryButtonText = "Overwrite",
            SecondaryButtonText = "Skip",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };

        var result = await ShowAsync(dialog);
        return result switch
        {
            ContentDialogResult.Primary => OverwriteDecision.Overwrite,
            ContentDialogResult.Secondary => OverwriteDecision.Skip,
            _ => OverwriteDecision.Cancel,
        };
    }

    public async Task ShowErrorAsync(string title, string message)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new ScrollViewer
            {
                MaxHeight = 420,
                Content = new TextBlock
                {
                    Text = message,
                    TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true,
                    MaxWidth = 460,
                },
            },
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Close,
        };

        await ShowAsync(dialog);
    }

    private async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        if (XamlRoot is not null)
        {
            dialog.XamlRoot = XamlRoot;
        }

        return await dialog.ShowAsync();
    }

    private async Task<string?> PickIdentityFileAsync()
    {
        try
        {
            var picker = new FileOpenPicker
            {
                SuggestedStartLocation = PickerLocationId.ComputerFolder,
            };
            picker.FileTypeFilter.Add("*");

            WinRT.Interop.InitializeWithWindow.Initialize(picker, WindowHandle);
            var file = await picker.PickSingleFileAsync();
            return file?.Path;
        }
        catch (Exception)
        {
            // Picking a key is optional; a failure just leaves the text box as-is.
            return null;
        }
    }
}
