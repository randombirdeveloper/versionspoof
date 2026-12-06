namespace VersionSpoof.Core.Models;

public sealed class LaunchResult
{
    public bool Success { get; init; }
    public uint ProcessId { get; init; }
    public uint TargetArchitecture { get; init; }
    public uint Win32Error { get; init; }
    public int ProcessExitCode { get; init; }
    public string ErrorMessage { get; init; } = string.Empty;

    public static LaunchResult Failed(string errorMessage, uint win32Error = 0, uint targetArch = 0)
    {
        return new LaunchResult
        {
            Success = false,
            Win32Error = win32Error,
            TargetArchitecture = targetArch,
            ErrorMessage = errorMessage
        };
    }
}
