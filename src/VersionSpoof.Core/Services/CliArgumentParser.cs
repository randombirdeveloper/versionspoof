using System.Globalization;
using System.Text;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Services;

public sealed class CliArgumentParser : ICliParser
{
    public CliOptions Parse(string[] args)
    {
        var options = new CliOptions();
        if (args.Length == 0)
        {
            return options;
        }

        options.HasCliIntent = true;

        var i = 0;
        while (i < args.Length)
        {
            var token = args[i];

            if (token == "--")
            {
                i++;
                if (i < args.Length)
                {
                    options.TargetPath = args[i];
                    i++;
                    if (i < args.Length)
                    {
                        options.Arguments = JoinArguments(args, i);
                    }
                }
                break;
            }

            switch (token.ToLowerInvariant())
            {
                case "-h":
                case "--help":
                case "-?":
                    options.ShowHelp = true;
                    break;
                case "--test":
                    options.RunVerificationTest = true;
                    break;
                case "--global":
                    options.GlobalOperation = "enable";
                    break;
                case "--global-stop":
                    options.GlobalOperation = "disable";
                    break;
                case "--global-status":
                    options.GlobalOperation = "status";
                    break;
                case "--global-all-sessions":
                    options.GlobalAllSessions = true;
                    break;
                case "--global-existing":
                    options.GlobalIncludeExisting = true;
                    break;
                case "--global-exclude":
                    if (!TryReadString(args, ref i, out var excluded))
                    {
                        return Fail(options, "Cli_Error_MissingValue", token);
                    }
                    options.GlobalExcludedPaths.Add(excluded);
                    break;
                case "--global-ifeo":
                    if (!TryReadString(args, ref i, out var ifeoTarget))
                    {
                        return Fail(options, "Cli_Error_MissingValue", token);
                    }
                    options.GlobalIfeoTargets.Add(ifeoTarget);
                    break;
                case "--global-persist":
                    options.GlobalPersist = true;
                    break;
                case "--global-only-rules":
                    options.GlobalOnlyMatchingRules = true;
                    break;
                case "--global-rule":
                    if (!TryReadString(args, ref i, out var ruleSpec))
                    {
                        return Fail(options, "Cli_Error_MissingValue", token);
                    }
                    options.GlobalAppRuleSpecs.Add(ruleSpec);
                    break;
                case "--session":
                    options.StartSession = true;
                    break;
                case "--list-presets":
                    options.ListPresets = true;
                    break;
                case "--list-profiles":
                    options.ListProfiles = true;
                    break;
                case "--no-peb":
                    options.NoPeb = true;
                    break;
                case "--no-files":
                    options.NoFiles = true;
                    break;
                case "--no-registry":
                    options.NoRegistry = true;
                    break;
                case "--no-branding":
                    options.NoBranding = true;
                    break;
                case "--no-children":
                    options.NoChildren = true;
                    break;
                case "--wait":
                    options.WaitForExit = true;
                    break;
                case "--profile":
                    if (!TryReadString(args, ref i, out var profileName))
                    {
                        return Fail(options, "Cli_Error_MissingValue", token);
                    }
                    options.ProfileName = profileName;
                    break;
                case "--lang":
                    if (!TryReadString(args, ref i, out var lang))
                    {
                        return Fail(options, "Cli_Error_MissingValue", token);
                    }
                    options.Language = lang;
                    break;
                case "--preset":
                    if (!TryReadString(args, ref i, out var preset))
                    {
                        return Fail(options, "Cli_Error_MissingValue", token);
                    }
                    options.PresetId = preset;
                    break;
                case "--major":
                    if (!TryReadUInt(args, ref i, out var major))
                    {
                        return Fail(options, "Cli_Error_InvalidUInt", token);
                    }
                    options.Major = major;
                    break;
                case "--minor":
                    if (!TryReadUInt(args, ref i, out var minor))
                    {
                        return Fail(options, "Cli_Error_InvalidUInt", token);
                    }
                    options.Minor = minor;
                    break;
                case "--build":
                    if (!TryReadUInt(args, ref i, out var build))
                    {
                        return Fail(options, "Cli_Error_InvalidUInt", token);
                    }
                    options.Build = build;
                    break;
                case "--revision":
                    if (!TryReadUInt(args, ref i, out var revision))
                    {
                        return Fail(options, "Cli_Error_InvalidUInt", token);
                    }
                    options.Revision = revision;
                    break;
                case "--sp":
                    if (!TryReadUInt(args, ref i, out var sp))
                    {
                        return Fail(options, "Cli_Error_InvalidUInt", token);
                    }
                    options.ServicePack = sp;
                    break;
                case "--device-family":
                    if (!TryReadUInt(args, ref i, out var deviceFamily))
                    {
                        return Fail(options, "Cli_Error_InvalidUInt", token);
                    }
                    options.DeviceFamily = deviceFamily;
                    break;
                case "--display-version":
                    if (!TryReadString(args, ref i, out var displayVersion))
                    {
                        return Fail(options, "Cli_Error_MissingValue", token);
                    }
                    options.DisplayVersion = displayVersion;
                    break;
                case "--release-id":
                    if (!TryReadString(args, ref i, out var releaseId))
                    {
                        return Fail(options, "Cli_Error_MissingValue", token);
                    }
                    options.ReleaseId = releaseId;
                    break;
                case "--product-name":
                    if (!TryReadString(args, ref i, out var productName))
                    {
                        return Fail(options, "Cli_Error_MissingValue", token);
                    }
                    options.ProductName = productName;
                    break;
                case "--edition-id":
                    if (!TryReadString(args, ref i, out var editionId))
                    {
                        return Fail(options, "Cli_Error_MissingValue", token);
                    }
                    options.EditionId = editionId;
                    break;
                case "--extra-files":
                    if (!TryReadString(args, ref i, out var extraFiles))
                    {
                        return Fail(options, "Cli_Error_MissingValue", token);
                    }
                    options.ExtraSystemFiles = extraFiles;
                    break;
                case "--workdir":
                    if (!TryReadString(args, ref i, out var workDir))
                    {
                        return Fail(options, "Cli_Error_MissingValue", token);
                    }
                    options.WorkingDirectory = workDir;
                    break;
                default:
                    if (token.StartsWith('-'))
                    {
                        return Fail(options, "Cli_Error_UnknownOption", token);
                    }

                    options.TargetPath = token;
                    if (i + 1 < args.Length)
                    {
                        options.Arguments = JoinArguments(args, i + 1);
                    }
                    return options;
            }

            i++;
        }

        return options;
    }

    public SpoofProfile BuildProfile(CliOptions options, IPresetCatalog presetCatalog)
    {
        return ApplyOverrides(new SpoofProfile(), options, presetCatalog, applyDefaultPreset: true);
    }

    public static SpoofProfile ApplyOverrides(
        SpoofProfile baseProfile,
        CliOptions options,
        IPresetCatalog presetCatalog,
        bool applyDefaultPreset)
    {
        var profile = baseProfile.Clone();

        var presetId = !string.IsNullOrWhiteSpace(options.PresetId)
            ? options.PresetId
            : applyDefaultPreset
                ? "win11_25h2"
                : null;

        if (!string.IsNullOrWhiteSpace(presetId))
        {
            var preset = presetCatalog.GetById(presetId);
            if (preset is not null)
            {
                presetCatalog.ApplyPreset(profile, preset);
            }
        }

        if (options.Major.HasValue)
        {
            profile.Major = options.Major.Value;
        }
        if (options.Minor.HasValue)
        {
            profile.Minor = options.Minor.Value;
        }
        if (options.Build.HasValue)
        {
            profile.Build = options.Build.Value;
        }
        if (options.Revision.HasValue)
        {
            profile.Revision = options.Revision.Value;
        }
        if (options.ServicePack.HasValue)
        {
            profile.ServicePack = options.ServicePack.Value;
        }
        if (options.DeviceFamily.HasValue)
        {
            profile.DeviceFamily = options.DeviceFamily.Value;
        }
        if (options.DisplayVersion is not null)
        {
            profile.DisplayVersion = options.DisplayVersion;
        }
        if (options.ReleaseId is not null)
        {
            profile.ReleaseId = options.ReleaseId;
        }
        if (options.ProductName is not null)
        {
            profile.ProductName = options.ProductName;
        }
        if (options.EditionId is not null)
        {
            profile.EditionId = options.EditionId;
        }
        if (options.ExtraSystemFiles is not null)
        {
            profile.ExtraSystemFiles = options.ExtraSystemFiles;
        }

        var flags = profile.Flags;
        if (options.NoPeb)
        {
            flags &= ~SpoofLayerFlags.SpoofPeb;
        }
        if (options.NoFiles)
        {
            flags &= ~SpoofLayerFlags.SpoofSystemFiles;
        }
        if (options.NoRegistry)
        {
            flags &= ~SpoofLayerFlags.SpoofRegistry;
        }
        if (options.NoBranding)
        {
            flags &= ~SpoofLayerFlags.SpoofBranding;
        }
        if (options.NoChildren)
        {
            flags &= ~SpoofLayerFlags.PropagateToChildren;
        }
        profile.Flags = flags;

        if (options.GlobalOperation == "enable")
        {
            profile.TargetScope = TargetScope.MachineWide;
            profile.TargetPath = string.Empty;
        }
        else if (options.StartSession)
        {
            profile.TargetScope = TargetScope.AllApplications;
            profile.TargetPath = string.Empty;
            profile.Arguments = string.Empty;
        }
        else if (!string.IsNullOrWhiteSpace(options.TargetPath))
        {
            profile.TargetScope = TargetScope.SpecificApplication;
            profile.TargetPath = options.TargetPath;
        }
        if (!string.IsNullOrEmpty(options.Arguments))
        {
            profile.Arguments = options.Arguments;
        }
        if (!string.IsNullOrWhiteSpace(options.WorkingDirectory))
        {
            profile.WorkingDirectory = options.WorkingDirectory;
        }
        if (options.WaitForExit)
        {
            profile.WaitForExit = true;
        }

        return profile;
    }

    private static bool TryReadString(string[] args, ref int index, out string value)
    {
        if (index + 1 >= args.Length)
        {
            value = string.Empty;
            return false;
        }

        index++;
        value = args[index];
        return true;
    }

    private static bool TryReadUInt(string[] args, ref int index, out uint value)
    {
        if (!TryReadString(args, ref index, out var text))
        {
            value = 0;
            return false;
        }

        return uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static CliOptions Fail(CliOptions options, string errorKey, string errorToken)
    {
        options.HasErrors = true;
        options.ErrorKey = errorKey;
        options.ErrorToken = errorToken;
        return options;
    }

    internal static string QuoteArgument(string value)
    {
        if (value.Length > 0 && value.IndexOfAny([' ', '\t', '"']) < 0)
        {
            return value;
        }

        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        var backslashes = 0;
        foreach (var ch in value)
        {
            if (ch == '\\')
            {
                backslashes++;
                continue;
            }

            if (ch == '"')
            {
                sb.Append('\\', backslashes * 2 + 1);
                sb.Append('"');
                backslashes = 0;
            }
            else
            {
                if (backslashes > 0)
                {
                    sb.Append('\\', backslashes);
                    backslashes = 0;
                }

                sb.Append(ch);
            }
        }

        if (backslashes > 0)
        {
            sb.Append('\\', backslashes * 2);
        }

        sb.Append('"');
        return sb.ToString();
    }

    private static string JoinArguments(string[] args, int startIndex)
    {
        var sb = new StringBuilder();
        for (var j = startIndex; j < args.Length; j++)
        {
            if (j > startIndex)
            {
                sb.Append(' ');
            }

            sb.Append(QuoteArgument(args[j]));
        }
        return sb.ToString();
    }
}
