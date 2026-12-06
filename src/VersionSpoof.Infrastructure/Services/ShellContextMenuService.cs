using Microsoft.Win32;
using VersionSpoof.Core.Interfaces;

namespace VersionSpoof.Infrastructure.Services;

public sealed class ShellContextMenuService(string? registrySubKey = null) : IShellContextMenuService
{
    private const string DefaultExeRegistrySubKey = @"Software\Classes\exefile\shell\VersionSpoof";
    private const string DefaultLnkRegistrySubKey = @"Software\Classes\lnkfile\shell\VersionSpoof";

    internal static readonly (string SubKey, string LabelKey, string PresetId)[] PresetEntries =
    [
        ("01_Win11_26H2", "Preset_Win11_26H2", "win11_26h2"),
        ("02_Win11_26H1", "Preset_Win11_26H1", "win11_26h1"),
        ("03_Win11_25H2", "Preset_Win11_25H2", "win11_25h2"),
        ("04_Win11_24H2", "Preset_Win11_24H2", "win11_24h2"),
        ("05_Win11_LTSC2024", "Preset_Win11_LTSC2024", "win11_ltsc2024"),
        ("06_Win11_23H2", "Preset_Win11_23H2", "win11_23h2"),
        ("07_Win11_22H2", "Preset_Win11_22H2", "win11_22h2"),
        ("08_Win11_21H2", "Preset_Win11_21H2", "win11_21h2"),
        ("09_Win10_22H2", "Preset_Win10_22H2", "win10_22h2"),
        ("10_Win10_21H2", "Preset_Win10_21H2", "win10_21h2"),
        ("11_Win10_LTSC2021", "Preset_Win10_LTSC2021", "win10_ltsc2021"),
        ("12_Win10_1909", "Preset_Win10_1909", "win10_1909"),
        ("13_WinServer_2025", "Preset_WinServer_2025", "winserver_2025"),
        ("14_WinServer_2022", "Preset_WinServer_2022", "winserver_2022"),
        ("15_Win81", "Preset_Win81", "win81"),
        ("16_Win7_SP1", "Preset_Win7_SP1", "win7_sp1")
    ];

    private readonly string[] _registrySubKeys = string.IsNullOrWhiteSpace(registrySubKey)
        ? [DefaultExeRegistrySubKey, DefaultLnkRegistrySubKey]
        : [registrySubKey.Trim().TrimStart('\\')];

    public bool IsInstalled()
    {
        foreach (var subKey in _registrySubKeys)
        {
            using var key = Registry.CurrentUser.OpenSubKey(subKey, writable: false);
            if (key is not null)
            {
                return true;
            }
        }

        return false;
    }

    public void Install(string executablePath, ILocalizationService localization)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        ArgumentNullException.ThrowIfNull(localization);

        var trimmed = executablePath.Trim();
        if (!Path.IsPathFullyQualified(trimmed))
        {
            throw new ArgumentException(trimmed, nameof(executablePath));
        }

        var normalizedPath = Path.GetFullPath(trimmed);
        foreach (var subKey in _registrySubKeys)
        {
            InstallAtSubKey(subKey, normalizedPath, localization);
        }
    }

    public void Uninstall()
    {
        foreach (var subKey in _registrySubKeys)
        {
            Registry.CurrentUser.DeleteSubKeyTree(subKey, throwOnMissingSubKey: false);
        }
    }

    private static void InstallAtSubKey(string subKey, string normalizedPath, ILocalizationService localization)
    {
        Registry.CurrentUser.DeleteSubKeyTree(subKey, throwOnMissingSubKey: false);

        using var root = Registry.CurrentUser.CreateSubKey(subKey, writable: true)
            ?? throw new IOException(subKey);
        root.SetValue("MUIVerb", localization.GetString("ContextMenu_RunWith"), RegistryValueKind.String);
        root.SetValue("Icon", $"\"{normalizedPath}\",0", RegistryValueKind.String);
        root.SetValue("SubCommands", string.Empty, RegistryValueKind.String);

        using var shellKey = root.CreateSubKey("shell", writable: true)
            ?? throw new IOException(subKey);

        foreach (var (subKeyName, labelKey, presetId) in PresetEntries)
        {
            using var entryKey = shellKey.CreateSubKey(subKeyName, writable: true)
                ?? throw new IOException(subKeyName);
            entryKey.SetValue("MUIVerb", localization.GetString(labelKey), RegistryValueKind.String);

            using var commandKey = entryKey.CreateSubKey("command", writable: true)
                ?? throw new IOException(subKeyName);
            commandKey.SetValue(
                string.Empty,
                $"\"{normalizedPath}\" --preset {presetId} -- \"%1\"",
                RegistryValueKind.String);
        }
    }
}
