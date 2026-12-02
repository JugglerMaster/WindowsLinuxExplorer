using WindowsLinuxExplorer.Core.Models;

namespace WindowsLinuxExplorer.App.Services;

/// <summary>UI interactions the view models need but cannot own.</summary>
public interface IDialogService
{
    Task<HostProfile?> EditHostAsync(HostProfile? existing);

    /// <summary>
    /// Shows the fingerprints of a host that is not trusted yet. Returns true
    /// only when the user explicitly confirms them.
    /// </summary>
    Task<bool> ConfirmHostKeyAsync(Core.Ssh.HostKeyUnknownException exception);

    Task<bool> ConfirmAsync(string title, string message, string primaryText = "Continue");

    /// <summary>Confirms a deletion/overwrite against the given destination name.</summary>
    Task<OverwriteDecision> AskOverwriteAsync(string entryName, bool isDirectory);

    Task<string?> PromptAsync(string title, string label, string initialValue);

    Task ShowErrorAsync(string title, string message);
}

/// <summary>The user's answer to an overwrite prompt.</summary>
public enum OverwriteDecision
{
    Overwrite,
    Skip,
    Cancel,
}
