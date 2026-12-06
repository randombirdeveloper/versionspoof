using System.Globalization;
using System.Text;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Services;

public sealed class CliCommandFormatter(IPresetCatalog presetCatalog) : ICliCommandFormatter
{
    public string FormatCommand(SpoofProfile profile, string executableName = "VersionSpoof.exe")
    {
        var sb = new StringBuilder(executableName);
        var preset = presetCatalog.GetById(profile.PresetId);
        var isBuiltInPreset = preset is not null &&
                              !string.Equals(preset.Id, "custom", StringComparison.OrdinalIgnoreCase);

        if (isBuiltInPreset && preset is not null)
        {
            AppendOption(sb, "--preset", preset.Id);
            AppendNumericIfDifferent(sb, "--major", profile.Major, preset.Major);
            AppendNumericIfDifferent(sb, "--minor", profile.Minor, preset.Minor);
            AppendNumericIfDifferent(sb, "--build", profile.Build, preset.Build);
            AppendNumericIfDifferent(sb, "--revision", profile.Revision, preset.Revision);
            AppendNumericIfDifferent(sb, "--sp", profile.ServicePack, preset.ServicePack);
            AppendNumericIfDifferent(sb, "--device-family", profile.DeviceFamily, preset.DeviceFamily);
            AppendStringIfDifferent(sb, "--display-version", profile.DisplayVersion, preset.DisplayVersion);
            AppendStringIfDifferent(sb, "--release-id", profile.ReleaseId, preset.ReleaseId);
            AppendStringIfDifferent(sb, "--product-name", profile.ProductName, preset.ProductName);
            AppendStringIfDifferent(sb, "--edition-id", profile.EditionId, preset.EditionId);
        }
        else
        {
            AppendOption(sb, "--preset", "custom");
            AppendNumeric(sb, "--major", profile.Major);
            AppendNumeric(sb, "--minor", profile.Minor);
            AppendNumeric(sb, "--build", profile.Build);
            AppendNumeric(sb, "--revision", profile.Revision);
            if (profile.ServicePack > 0)
            {
                AppendNumeric(sb, "--sp", profile.ServicePack);
            }
            if (profile.DeviceFamily > 0)
            {
                AppendNumeric(sb, "--device-family", profile.DeviceFamily);
            }
            if (!string.IsNullOrWhiteSpace(profile.DisplayVersion))
            {
                AppendOption(sb, "--display-version", profile.DisplayVersion);
            }
            if (!string.IsNullOrWhiteSpace(profile.ReleaseId))
            {
                AppendOption(sb, "--release-id", profile.ReleaseId);
            }
            if (!string.IsNullOrWhiteSpace(profile.ProductName))
            {
                AppendOption(sb, "--product-name", profile.ProductName);
            }
            if (!string.IsNullOrWhiteSpace(profile.EditionId))
            {
                AppendOption(sb, "--edition-id", profile.EditionId);
            }
        }

        if (!string.IsNullOrWhiteSpace(profile.ExtraSystemFiles))
        {
            AppendOption(sb, "--extra-files", profile.ExtraSystemFiles);
        }

        if (!string.IsNullOrWhiteSpace(profile.WorkingDirectory))
        {
            AppendOption(sb, "--workdir", profile.WorkingDirectory);
        }

        if (!profile.Flags.HasFlag(SpoofLayerFlags.SpoofPeb))
        {
            sb.Append(" --no-peb");
        }
        if (!profile.Flags.HasFlag(SpoofLayerFlags.SpoofSystemFiles))
        {
            sb.Append(" --no-files");
        }
        if (!profile.Flags.HasFlag(SpoofLayerFlags.SpoofRegistry))
        {
            sb.Append(" --no-registry");
        }
        if (!profile.Flags.HasFlag(SpoofLayerFlags.SpoofBranding))
        {
            sb.Append(" --no-branding");
        }
        if (profile.TargetScope == TargetScope.MachineWide)
        {
            sb.Append(" --global");
        }
        else if (profile.StartsCommandSession())
        {
            sb.Append(" --session");
        }
        else if (!profile.Flags.HasFlag(SpoofLayerFlags.PropagateToChildren))
        {
            sb.Append(" --no-children");
        }
        if (profile.WaitForExit)
        {
            sb.Append(" --wait");
        }

        if (!string.IsNullOrWhiteSpace(profile.TargetPath))
        {
            sb.Append(" -- ").Append(QuoteIfNeeded(profile.TargetPath));
            if (!string.IsNullOrWhiteSpace(profile.Arguments))
            {
                sb.Append(' ').Append(profile.Arguments.Trim());
            }
        }

        return sb.ToString();
    }

    private static void AppendNumericIfDifferent(StringBuilder sb, string flag, uint value, uint baseline)
    {
        if (value != baseline)
        {
            AppendNumeric(sb, flag, value);
        }
    }

    private static void AppendStringIfDifferent(StringBuilder sb, string flag, string value, string baseline)
    {
        if (!string.Equals(value, baseline, StringComparison.Ordinal))
        {
            AppendOption(sb, flag, value);
        }
    }

    private static void AppendNumeric(StringBuilder sb, string flag, uint value)
    {
        sb.Append(' ').Append(flag).Append(' ').Append(value.ToString(CultureInfo.InvariantCulture));
    }

    private static void AppendOption(StringBuilder sb, string flag, string value)
    {
        sb.Append(' ').Append(flag).Append(' ').Append(QuoteIfNeeded(value));
    }

    private static string QuoteIfNeeded(string value)
    {
        if (value.Length == 0 || value.IndexOfAny([' ', '\t', '"']) >= 0)
        {
            return $"\"{value.Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
        }

        return value;
    }
}
