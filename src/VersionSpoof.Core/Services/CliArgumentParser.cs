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
                case "--lang":
                    if (!TryReadString(args, ref i, out var lang))
                    {
                        return Fail(options, $"Missing value for {token}.");
                    }
                    options.Language = lang;
                    break;
                case "--preset":
                    if (!TryReadString(args, ref i, out var preset))
                    {
                        return Fail(options, $"Missing value for {token}.");
                    }
                    options.PresetId = preset;
                    break;
                case "--major":
                    if (!TryReadUInt(args, ref i, out var major))
                    {
                        return Fail(options, $"Invalid unsigned integer for {token}.");
                    }
                    options.Major = major;
                    break;
                case "--minor":
                    if (!TryReadUInt(args, ref i, out var minor))
                    {
                        return Fail(options, $"Invalid unsigned integer for {token}.");
                    }
                    options.Minor = minor;
                    break;
                case "--build":
                    if (!TryReadUInt(args, ref i, out var build))
                    {
                        return Fail(options, $"Invalid unsigned integer for {token}.");
                    }
                    options.Build = build;
                    break;
                case "--revision":
                    if (!TryReadUInt(args, ref i, out var revision))
                    {
                        return Fail(options, $"Invalid unsigned integer for {token}.");
                    }
                    options.Revision = revision;
                    break;
                case "--sp":
                    if (!TryReadUInt(args, ref i, out var sp))
                    {
                        return Fail(options, $"Invalid unsigned integer for {token}.");
                    }
                    options.ServicePack = sp;
                    break;
                case "--device-family":
                    if (!TryReadUInt(args, ref i, out var deviceFamily))
                    {
                        return Fail(options, $"Invalid unsigned integer for {token}.");
                    }
                    options.DeviceFamily = deviceFamily;
                    break;
                case "--display-version":
                    if (!TryReadString(args, ref i, out var displayVersion))
                    {
                        return Fail(options, $"Missing value for {token}.");
                    }
                    options.DisplayVersion = displayVersion;
                    break;
                case "--release-id":
                    if (!TryReadString(args, ref i, out var releaseId))
                    {
                        return Fail(options, $"Missing value for {token}.");
                    }
                    options.ReleaseId = releaseId;
                    break;
                case "--product-name":
                    if (!TryReadString(args, ref i, out var productName))
                    {
                        return Fail(options, $"Missing value for {token}.");
                    }
                    options.ProductName = productName;
                    break;
                case "--edition-id":
                    if (!TryReadString(args, ref i, out var editionId))
                    {
                        return Fail(options, $"Missing value for {token}.");
                    }
                    options.EditionId = editionId;
                    break;
                case "--extra-files":
                    if (!TryReadString(args, ref i, out var extraFiles))
                    {
                        return Fail(options, $"Missing value for {token}.");
                    }
                    options.ExtraSystemFiles = extraFiles;
                    break;
                case "--workdir":
                    if (!TryReadString(args, ref i, out var workDir))
                    {
                        return Fail(options, $"Missing value for {token}.");
                    }
                    options.WorkingDirectory = workDir;
                    break;
                default:
                    if (token.StartsWith('-'))
                    {
                        return Fail(options, $"Unknown option: {token}");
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
        var profile = new SpoofProfile();

        var presetId = string.IsNullOrWhiteSpace(options.PresetId) ? "win11_24h2" : options.PresetId;
        var preset = presetCatalog.GetById(presetId);
        if (preset is not null)
        {
            presetCatalog.ApplyPreset(profile, preset);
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

        var flags = SpoofLayerFlags.All;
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

        profile.TargetPath = options.TargetPath ?? string.Empty;
        profile.Arguments = options.Arguments;
        profile.WorkingDirectory = options.WorkingDirectory ?? string.Empty;
        profile.WaitForExit = options.WaitForExit;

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

        return uint.TryParse(text, out value);
    }

    private static CliOptions Fail(CliOptions options, string message)
    {
        options.HasErrors = true;
        options.ErrorMessage = message;
        return options;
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

            var arg = args[j];
            if (arg.Length == 0 || arg.IndexOfAny([' ', '\t', '"']) >= 0)
            {
                sb.Append('"').Append(arg.Replace("\"", "\\\"")).Append('"');
            }
            else
            {
                sb.Append(arg);
            }
        }
        return sb.ToString();
    }
}
