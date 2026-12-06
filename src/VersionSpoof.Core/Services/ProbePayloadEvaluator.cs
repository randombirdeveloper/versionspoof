using System.Globalization;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Services;

public sealed class ProbePayloadEvaluator(ILocalizationService localization) : IProbePayloadEvaluator
{
    public IReadOnlyList<ProbeCheckItem> Evaluate(SpoofProfile profile, ProbePayload payload)
    {
        var checks = new List<ProbeCheckItem>();
        var flags = profile.Flags;

        var expectedOs = string.Create(CultureInfo.InvariantCulture, $"{profile.Major}.{profile.Minor}.{profile.Build}");
        var actualOs = string.Create(CultureInfo.InvariantCulture, $"{payload.OsMajor}.{payload.OsMinor}.{payload.OsBuild}");
        var pebEnabled = flags.HasFlag(SpoofLayerFlags.SpoofPeb);
        checks.Add(new ProbeCheckItem(
            localization.GetString("Verify_Layer_OsVersion"),
            expectedOs,
            actualOs,
            string.Equals(expectedOs, actualOs, StringComparison.OrdinalIgnoreCase),
            !pebEnabled));

        var expectedNtos = string.Create(CultureInfo.InvariantCulture, $"{profile.Major}.{profile.Minor}.{profile.Build}.{profile.Revision}");
        var actualNtos = string.Create(CultureInfo.InvariantCulture, $"{payload.NtosMajor}.{payload.NtosMinor}.{payload.NtosBuild}.{payload.NtosPrivate}");
        var filesEnabled = flags.HasFlag(SpoofLayerFlags.SpoofSystemFiles);
        var ntosMatch = string.Equals(expectedNtos, actualNtos, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrWhiteSpace(payload.NtosFileVersion) &&
                         payload.NtosFileVersion.StartsWith(expectedNtos, StringComparison.OrdinalIgnoreCase));
        checks.Add(new ProbeCheckItem(
            localization.GetString("Verify_Layer_Ntoskrnl"),
            expectedNtos,
            string.IsNullOrWhiteSpace(payload.NtosFileVersion) ? actualNtos : payload.NtosFileVersion,
            ntosMatch,
            !filesEnabled));

        var regEnabled = flags.HasFlag(SpoofLayerFlags.SpoofRegistry);
        var expectedBuild = profile.Build.ToString(CultureInfo.InvariantCulture);
        checks.Add(new ProbeCheckItem(
            localization.GetString("Verify_Layer_RegBuild"),
            expectedBuild,
            payload.RegCurrentBuild ?? string.Empty,
            string.Equals(expectedBuild, payload.RegCurrentBuild?.Trim(), StringComparison.OrdinalIgnoreCase),
            !regEnabled));

        var expectedUbr = profile.Revision.ToString(CultureInfo.InvariantCulture);
        checks.Add(new ProbeCheckItem(
            localization.GetString("Verify_Layer_RegUbr"),
            expectedUbr,
            payload.RegUbr ?? string.Empty,
            string.Equals(expectedUbr, payload.RegUbr?.Trim(), StringComparison.OrdinalIgnoreCase),
            !regEnabled));

        if (!string.IsNullOrWhiteSpace(profile.DisplayVersion))
        {
            checks.Add(new ProbeCheckItem(
                localization.GetString("Verify_Layer_RegDisplayVersion"),
                profile.DisplayVersion,
                payload.RegDisplayVersion ?? string.Empty,
                string.Equals(profile.DisplayVersion, payload.RegDisplayVersion?.Trim(), StringComparison.OrdinalIgnoreCase),
                !regEnabled));
        }

        if (!string.IsNullOrWhiteSpace(profile.ProductName))
        {
            checks.Add(new ProbeCheckItem(
                localization.GetString("Verify_Layer_RegProductName"),
                profile.ProductName,
                payload.RegProductName ?? string.Empty,
                string.Equals(profile.ProductName, payload.RegProductName?.Trim(), StringComparison.OrdinalIgnoreCase),
                !regEnabled));
        }

        var brandingEnabled = flags.HasFlag(SpoofLayerFlags.SpoofBranding) && profile.DeviceFamily > 0;
        checks.Add(new ProbeCheckItem(
            localization.GetString("Verify_Layer_DeviceFamily"),
            profile.DeviceFamily.ToString(CultureInfo.InvariantCulture),
            payload.DeviceFamily >= 0
                ? payload.DeviceFamily.ToString(CultureInfo.InvariantCulture)
                : localization.GetString("Value_NotAvailable"),
            payload.DeviceFamily == (int)profile.DeviceFamily,
            !brandingEnabled));

        return checks;
    }
}
