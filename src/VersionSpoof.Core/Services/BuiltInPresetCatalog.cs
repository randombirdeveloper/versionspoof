using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Services;

public sealed class BuiltInPresetCatalog : IPresetCatalog
{
    private static readonly IReadOnlyList<OsPreset> Presets =
    [
        new OsPreset(
            "custom",
            "Preset_Custom",
            "Preset_Custom_Desc",
            10, 0, 26200, 2894, 0, 3,
            "25H2", "2009", "Windows 11 Pro", "Professional"),
        new OsPreset(
            "win11_25h2",
            "Preset_Win11_25H2",
            "Preset_Win11_25H2_Desc",
            10, 0, 26200, 2894, 0, 3,
            "25H2", "2009", "Windows 11 Pro", "Professional"),
        new OsPreset(
            "win11_24h2",
            "Preset_Win11_24H2",
            "Preset_Win11_24H2_Desc",
            10, 0, 26100, 2033, 0, 3,
            "24H2", "2009", "Windows 11 Pro", "Professional"),
        new OsPreset(
            "win11_23h2",
            "Preset_Win11_23H2",
            "Preset_Win11_23H2_Desc",
            10, 0, 22631, 4317, 0, 3,
            "23H2", "2009", "Windows 11 Pro", "Professional"),
        new OsPreset(
            "win11_22h2",
            "Preset_Win11_22H2",
            "Preset_Win11_22H2_Desc",
            10, 0, 22621, 4317, 0, 3,
            "22H2", "2009", "Windows 11 Pro", "Professional"),
        new OsPreset(
            "winserver_2025",
            "Preset_WinServer_2025",
            "Preset_WinServer_2025_Desc",
            10, 0, 26100, 2033, 0, 4,
            "24H2", "2009", "Windows Server 2025 Standard", "ServerStandard"),
        new OsPreset(
            "win10_22h2",
            "Preset_Win10_22H2",
            "Preset_Win10_22H2_Desc",
            10, 0, 19045, 5011, 0, 3,
            "22H2", "2009", "Windows 10 Pro", "Professional"),
        new OsPreset(
            "win10_ltsc2021",
            "Preset_Win10_LTSC2021",
            "Preset_Win10_LTSC2021_Desc",
            10, 0, 19044, 5011, 0, 3,
            "21H2", "2009", "Windows 10 Enterprise LTSC 2021", "EnterpriseS"),
        new OsPreset(
            "win81",
            "Preset_Win81",
            "Preset_Win81_Desc",
            6, 3, 9600, 20820, 0, 3,
            string.Empty, string.Empty, "Windows 8.1 Pro", "Professional"),
        new OsPreset(
            "win7_sp1",
            "Preset_Win7_SP1",
            "Preset_Win7_SP1_Desc",
            6, 1, 7601, 24545, 1, 3,
            string.Empty, string.Empty, "Windows 7 Ultimate", "Ultimate")
    ];

    public IReadOnlyList<OsPreset> GetAll() => Presets;

    public OsPreset? GetById(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        var normalized = id.Trim();
        return Presets.FirstOrDefault(p => string.Equals(p.Id, normalized, StringComparison.OrdinalIgnoreCase));
    }

    public void ApplyPreset(SpoofProfile profile, OsPreset preset)
    {
        profile.PresetId = preset.Id;
        if (string.Equals(preset.Id, "custom", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        profile.Major = preset.Major;
        profile.Minor = preset.Minor;
        profile.Build = preset.Build;
        profile.Revision = preset.Revision;
        profile.ServicePack = preset.ServicePack;
        profile.DeviceFamily = preset.DeviceFamily;
        profile.DisplayVersion = preset.DisplayVersion;
        profile.ReleaseId = preset.ReleaseId;
        profile.ProductName = preset.ProductName;
        profile.EditionId = preset.EditionId;
    }
}
