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
            !pebEnabled)
        {
            Unavailable = payload.OsMajor <= 0 || payload.OsBuild <= 0
        });

        var hasOsRevision = payload.OsRevision > 0;
        checks.Add(new ProbeCheckItem(
            localization.GetString("Verify_Layer_OsRevision"),
            profile.Revision.ToString(CultureInfo.InvariantCulture),
            hasOsRevision ? payload.OsRevision.ToString(CultureInfo.InvariantCulture) : string.Empty,
            hasOsRevision && payload.OsRevision == profile.Revision,
            !pebEnabled || !hasOsRevision)
        {
            Unavailable = !hasOsRevision
        });

        var fileVersion = ReadFileVersion(payload);
        var filesEnabled = flags.HasFlag(SpoofLayerFlags.SpoofSystemFiles);
        checks.Add(new ProbeCheckItem(
            localization.GetString("Verify_Layer_Ntoskrnl"),
            profile.VersionString,
            fileVersion?.ToString(4) ?? string.Empty,
            fileVersion is not null && fileVersion.Major == profile.Major && fileVersion.Minor == profile.Minor &&
                fileVersion.Build == profile.Build && fileVersion.Revision == profile.Revision,
            !filesEnabled)
        {
            Unavailable = fileVersion is null
        });

        var regEnabled = flags.HasFlag(SpoofLayerFlags.SpoofRegistry);
        var expectedBuild = profile.Build.ToString(CultureInfo.InvariantCulture);
        checks.Add(new ProbeCheckItem(
            localization.GetString("Verify_Layer_RegBuild"),
            expectedBuild,
            payload.RegCurrentBuild ?? string.Empty,
            string.Equals(expectedBuild, payload.RegCurrentBuild?.Trim(), StringComparison.OrdinalIgnoreCase),
            !regEnabled)
        {
            Unavailable = string.IsNullOrWhiteSpace(payload.RegCurrentBuild)
        });

        var expectedUbr = profile.Revision.ToString(CultureInfo.InvariantCulture);
        checks.Add(new ProbeCheckItem(
            localization.GetString("Verify_Layer_RegUbr"),
            expectedUbr,
            payload.RegUbr ?? string.Empty,
            string.Equals(expectedUbr, payload.RegUbr?.Trim(), StringComparison.OrdinalIgnoreCase),
            !regEnabled)
        {
            Unavailable = string.IsNullOrWhiteSpace(payload.RegUbr)
        });

        AddRegistryCheck("Verify_Layer_RegDisplayVersion", profile.DisplayVersion, payload.RegDisplayVersion);
        AddRegistryCheck("Verify_Layer_RegProductName", profile.ProductName, payload.RegProductName);
        AddRegistryCheck("Verify_Layer_RegReleaseId", profile.ReleaseId, payload.RegReleaseId);
        AddRegistryCheck("Verify_Layer_RegEditionId", profile.EditionId, payload.RegEditionId);

        var brandingEnabled = flags.HasFlag(SpoofLayerFlags.SpoofBranding) && profile.DeviceFamily > 0;
        checks.Add(new ProbeCheckItem(
            localization.GetString("Verify_Layer_DeviceFamily"),
            profile.DeviceFamily.ToString(CultureInfo.InvariantCulture),
            payload.DeviceFamily >= 0
                ? payload.DeviceFamily.ToString(CultureInfo.InvariantCulture)
                : localization.GetString("Value_NotAvailable"),
            (long)payload.DeviceFamily == profile.DeviceFamily,
            !brandingEnabled)
        {
            Unavailable = payload.DeviceFamily < 0
        });

        if (payload.WmiVersion is not null)
        {
            var actualWmiVersion = payload.WmiVersion.Trim();
            checks.Add(new ProbeCheckItem(
                localization.GetString("Verify_Layer_WmiVersion"),
                expectedOs,
                actualWmiVersion,
                string.Equals(expectedOs, actualWmiVersion, StringComparison.OrdinalIgnoreCase),
                !pebEnabled)
            {
                Unavailable = actualWmiVersion.Length == 0
            });
        }

        if (payload.WmiCaption is not null && !string.IsNullOrWhiteSpace(profile.ProductName))
        {
            var trimmedProduct = profile.ProductName.Trim();
            var expectedCaption = trimmedProduct.StartsWith("Microsoft ", StringComparison.OrdinalIgnoreCase)
                ? trimmedProduct
                : "Microsoft " + trimmedProduct;
            var actualCaption = payload.WmiCaption.Trim();
            checks.Add(new ProbeCheckItem(
                localization.GetString("Verify_Layer_WmiCaption"),
                expectedCaption,
                actualCaption,
                string.Equals(expectedCaption, actualCaption, StringComparison.OrdinalIgnoreCase),
                !flags.HasFlag(SpoofLayerFlags.SpoofBranding))
            {
                Unavailable = actualCaption.Length == 0
            });
        }

        if (payload.ChildCmdVer is not null)
        {
            var actualCmdVer = payload.ChildCmdVer.Trim();
            checks.Add(new ProbeCheckItem(
                localization.GetString("Verify_Layer_ChildCmdVer"),
                expectedOs,
                actualCmdVer,
                actualCmdVer.Contains(expectedOs, StringComparison.OrdinalIgnoreCase),
                !flags.HasFlag(SpoofLayerFlags.PropagateToChildren))
            {
                Unavailable = actualCmdVer.Length == 0
            });
        }

        return checks;

        void AddRegistryCheck(string nameKey, string expected, string? observed)
        {
            if (string.IsNullOrWhiteSpace(expected))
            {
                return;
            }

            var actual = observed?.Trim() ?? string.Empty;
            checks.Add(new ProbeCheckItem(
                localization.GetString(nameKey),
                expected.Trim(),
                actual,
                string.Equals(expected.Trim(), actual, StringComparison.OrdinalIgnoreCase),
                !regEnabled)
            {
                Unavailable = actual.Length == 0
            });
        }
    }

    private static Version? ReadFileVersion(ProbePayload payload)
    {
        if (payload.NtosMajor > 0 && payload.NtosMinor >= 0 && payload.NtosBuild > 0 && payload.NtosPrivate >= 0)
        {
            return new Version(payload.NtosMajor, payload.NtosMinor, payload.NtosBuild, payload.NtosPrivate);
        }

        var versionText = payload.NtosFileVersion?.Trim();
        var suffix = versionText?.IndexOfAny([' ', '\t', '(']) ?? -1;
        if (suffix >= 0)
        {
            versionText = versionText![..suffix];
        }

        return Version.TryParse(versionText, out var version) && version.Revision >= 0 ? version : null;
    }
}
