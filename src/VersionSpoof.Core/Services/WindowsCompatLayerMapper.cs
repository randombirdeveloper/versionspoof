using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Services;

public static class WindowsCompatLayerMapper
{
    private static readonly FrozenSet<string> KnownOsVersionTokens = CreateKnownOsVersionTokens();

    public static bool TryResolveLayerToken(SpoofProfile profile, [NotNullWhen(true)] out string? layerToken)
    {
        ArgumentNullException.ThrowIfNull(profile);

        layerToken = (profile.Major, profile.Minor) switch
        {
            (6, 3) or (6, 2) => "WIN8RTM",
            (6, 1) => "WIN7RTM",
            (6, 0) => profile.ServicePack >= 2
                ? "VISTASP2"
                : profile.ServicePack == 1
                    ? "VISTASP1"
                    : "VISTARTM",
            (5, 1) => profile.ServicePack >= 3 ? "WINXPSP3" : "WINXPSP2",
            (5, 0) => "WIN2000",
            _ => null
        };

        return layerToken is not null;
    }

    public static string BuildLayerValue(string? existingValue, string layerToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(layerToken);

        var tokens = ExtractPreservedTokens(existingValue);
        tokens.Add(layerToken.Trim());
        return "~ " + string.Join(' ', tokens);
    }

    public static string? RemoveOsLayerTokens(string? existingValue)
    {
        var remaining = ExtractPreservedTokens(existingValue);
        return remaining.Count == 0 ? null : "~ " + string.Join(' ', remaining);
    }

    private static List<string> ExtractPreservedTokens(string? existingValue)
    {
        List<string> tokens = [];
        if (string.IsNullOrWhiteSpace(existingValue))
        {
            return tokens;
        }

        foreach (var rawToken in existingValue.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.Equals(rawToken, "~", StringComparison.Ordinal) || KnownOsVersionTokens.Contains(rawToken))
            {
                continue;
            }

            tokens.Add(rawToken);
        }

        return tokens;
    }

    private static FrozenSet<string> CreateKnownOsVersionTokens()
    {
        string[] tokens =
        [
            "WIN95",
            "WIN98",
            "NT4SP5",
            "WIN2000",
            "WINXPSP2",
            "WINXPSP3",
            "VISTARTM",
            "VISTASP1",
            "VISTASP2",
            "WIN7RTM",
            "WIN8RTM"
        ];
        return tokens.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }
}
