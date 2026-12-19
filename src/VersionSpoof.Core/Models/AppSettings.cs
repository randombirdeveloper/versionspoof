namespace VersionSpoof.Core.Models;

public sealed class AppSettings
{
    public string LanguageCode { get; set; } = string.Empty;
    public string LastProfileName { get; set; } = string.Empty;
    public string LastTargetPath { get; set; } = string.Empty;
    public AppTheme Theme { get; set; } = AppTheme.Dark;
    public bool MinimizeToTray { get; set; }
    public bool HideUnsupportedGlobalProcesses { get; set; } = true;
}
