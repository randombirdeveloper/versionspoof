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
            "win11_26h2",
            "Preset_Win11_26H2",
            "Preset_Win11_26H2_Desc",
            10, 0, 26300, 9457, 0, 3,
            "26H2", "2009", "Windows 11 Pro", "Professional"),
        new OsPreset(
            "win11_26h1",
            "Preset_Win11_26H1",
            "Preset_Win11_26H1_Desc",
            10, 0, 28000, 2340, 0, 3,
            "26H1", "2009", "Windows 11 Pro", "Professional"),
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
            "win11_ltsc2024",
            "Preset_Win11_LTSC2024",
            "Preset_Win11_LTSC2024_Desc",
            10, 0, 26100, 2033, 0, 3,
            "24H2", "2009", "Windows 11 Enterprise LTSC 2024", "EnterpriseS"),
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
            "win11_21h2",
            "Preset_Win11_21H2",
            "Preset_Win11_21H2_Desc",
            10, 0, 22000, 1100, 0, 3,
            "21H2", "2009", "Windows 11 Pro", "Professional"),
        new OsPreset(
            "winserver_2025",
            "Preset_WinServer_2025",
            "Preset_WinServer_2025_Desc",
            10, 0, 26100, 2033, 0, 4,
            "24H2", "2009", "Windows Server 2025 Standard", "ServerStandard"),
        new OsPreset(
            "winserver_2022",
            "Preset_WinServer_2022",
            "Preset_WinServer_2022_Desc",
            10, 0, 20348, 1487, 0, 4,
            "21H2", "2009", "Windows Server 2022 Standard", "ServerStandard"),
        new OsPreset(
            "winserver_2019",
            "Preset_WinServer_2019",
            "Preset_WinServer_2019_Desc",
            10, 0, 17763, 1971, 0, 4,
            string.Empty, "1809", "Windows Server 2019 Standard", "ServerStandard"),
        new OsPreset(
            "winserver_2016",
            "Preset_WinServer_2016",
            "Preset_WinServer_2016_Desc",
            10, 0, 14393, 3242, 0, 4,
            string.Empty, "1607", "Windows Server 2016 Standard", "ServerStandard"),
        new OsPreset(
            "win10_22h2",
            "Preset_Win10_22H2",
            "Preset_Win10_22H2_Desc",
            10, 0, 19045, 5011, 0, 3,
            "22H2", "2009", "Windows 10 Pro", "Professional"),
        new OsPreset(
            "win10_21h2",
            "Preset_Win10_21H2",
            "Preset_Win10_21H2_Desc",
            10, 0, 19044, 3086, 0, 3,
            "21H2", "2009", "Windows 10 Pro", "Professional"),
        new OsPreset(
            "win10_ltsc2021",
            "Preset_Win10_LTSC2021",
            "Preset_Win10_LTSC2021_Desc",
            10, 0, 19044, 5011, 0, 3,
            "21H2", "2009", "Windows 10 Enterprise LTSC 2021", "EnterpriseS"),
        new OsPreset(
            "win10_21h1",
            "Preset_Win10_21H1",
            "Preset_Win10_21H1_Desc",
            10, 0, 19043, 2364, 0, 3,
            "21H1", "2009", "Windows 10 Pro", "Professional"),
        new OsPreset(
            "win10_20h2",
            "Preset_Win10_20H2",
            "Preset_Win10_20H2_Desc",
            10, 0, 19042, 572, 0, 3,
            "20H2", "2009", "Windows 10 Pro", "Professional"),
        new OsPreset(
            "win10_2004",
            "Preset_Win10_2004",
            "Preset_Win10_2004_Desc",
            10, 0, 19041, 1415, 0, 3,
            string.Empty, "2004", "Windows 10 Pro", "Professional"),
        new OsPreset(
            "win10_1909",
            "Preset_Win10_1909",
            "Preset_Win10_1909_Desc",
            10, 0, 18363, 2274, 0, 3,
            string.Empty, "1909", "Windows 10 Pro", "Professional"),
        new OsPreset(
            "win10_ltsc2019",
            "Preset_Win10_LTSC2019",
            "Preset_Win10_LTSC2019_Desc",
            10, 0, 17763, 1971, 0, 3,
            string.Empty, "1809", "Windows 10 Enterprise LTSC 2019", "EnterpriseS"),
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
