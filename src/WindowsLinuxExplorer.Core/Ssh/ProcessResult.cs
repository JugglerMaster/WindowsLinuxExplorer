using System.Diagnostics;
using System.Text;

namespace WindowsLinuxExplorer.Core.Ssh;

/// <summary>Captured result of running an external process.</summary>
public sealed record ProcessResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool TimedOut = false,
    TimeSpan Duration = default)
{
    public bool Success => ExitCode == 0 && !TimedOut;

    public string CombinedOutput =>
        string.IsNullOrWhiteSpace(StandardError)
            ? StandardOutput
            : StandardOutput + Environment.NewLine + StandardError;
}
