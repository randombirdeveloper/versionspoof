using System.Globalization;
using System.IO;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;
using VersionSpoof.Core.Services;

namespace VersionSpoof.App.Cli;

public sealed class CliRunner(
    ICliParser cliParser,
    IPresetCatalog presetCatalog,
    IProfileRepository profileRepository,
    IProfileValidator validator,
    ISpoofLauncher launcher,
    IVerificationService verificationService,
    ILocalizationService localization,
    TextWriter? output = null,
    TextWriter? error = null)
{
    private readonly TextWriter _out = output ?? Console.Out;
    private readonly TextWriter _err = error ?? Console.Error;

    public int Run(string[] args)
    {
        var options = cliParser.Parse(args);
        if (!string.IsNullOrWhiteSpace(options.Language))
        {
            localization.SetLanguage(options.Language);
        }

        if (options.HasErrors)
        {
            var errorMessage = localization.Format(options.ErrorKey, options.ErrorToken);
            _err.WriteLine(errorMessage);
            PrintHelp();
            return 2;
        }

        if (options.ShowHelp)
        {
            PrintHelp();
            return 0;
        }

        if (options.ListPresets)
        {
            PrintPresets();
            return 0;
        }

        if (options.ListProfiles)
        {
            PrintProfiles();
            return 0;
        }

        SpoofProfile profile;
        if (!string.IsNullOrWhiteSpace(options.ProfileName))
        {
            var saved = profileRepository.GetProfile(options.ProfileName);
            if (saved is null)
            {
                _err.WriteLine(localization.Format("Cli_ProfileNotFound", options.ProfileName));
                return 2;
            }

            profile = CliArgumentParser.ApplyOverrides(saved, options, presetCatalog, applyDefaultPreset: false);
        }
        else
        {
            profile = cliParser.BuildProfile(options, presetCatalog);
        }

        if (options.RunVerificationTest)
        {
            var validation = validator.Validate(profile, requireTargetPath: false);
            if (!validation.IsValid)
            {
                PrintValidationErrors(validation);
                return 2;
            }

            _out.WriteLine(localization.GetString("Log_VerifyStarted"));
            var report = verificationService.RunLiveProbeAsync(profile).GetAwaiter().GetResult();
            if (!string.IsNullOrWhiteSpace(report.ErrorMessage))
            {
                _err.WriteLine(localization.Format("Log_VerifyError", report.ErrorMessage));
                return 1;
            }

            foreach (var item in report.Checks)
            {
                var badge = item.Skipped
                    ? localization.GetString("Verify_Skip")
                    : item.Passed
                        ? localization.GetString("Verify_Pass")
                        : localization.GetString("Verify_Fail");
                _out.WriteLine(localization.Format("Log_VerifyLine", badge, item.LayerName, item.ExpectedValue, item.ActualValue));
            }

            _out.WriteLine(localization.Format("Log_VerifySummary", report.PassedCount, report.FailedCount, report.SkippedCount));
            return report.Success ? 0 : 1;
        }

        if (string.IsNullOrWhiteSpace(profile.TargetPath))
        {
            _err.WriteLine(localization.GetString("Cli_MissingTarget"));
            return 2;
        }

        var launchValidation = validator.Validate(profile, requireTargetPath: true);
        if (!launchValidation.IsValid)
        {
            PrintValidationErrors(launchValidation);
            return 2;
        }

        _out.WriteLine(localization.Format(
            "Log_LaunchStarted",
            profile.TargetPath,
            profile.Major,
            profile.Minor,
            profile.Build,
            profile.Revision));

        var result = launcher.Launch(profile);
        if (!result.Success)
        {
            _err.WriteLine(localization.Format("Log_LaunchFailed", result.ErrorMessage));
            return result.Win32Error != 0 ? (int)result.Win32Error : 1;
        }

        _out.WriteLine(localization.Format("Log_LaunchSucceeded", result.ProcessId, result.TargetArchitecture));
        if (profile.WaitForExit)
        {
            _out.WriteLine(localization.Format("Log_LaunchExitCode", result.ProcessExitCode));
            return result.ProcessExitCode;
        }

        return 0;
    }

    private void PrintValidationErrors(ValidationResult validation)
    {
        foreach (var err in validation.Errors)
        {
            _err.WriteLine(localization.Format(
                "Log_ValidationFailed",
                localization.GetString(err.FieldKey),
                localization.GetString(err.MessageKey)));
        }
    }

    private void PrintPresets()
    {
        _out.WriteLine(localization.GetString("Cli_PresetsHeader"));
        foreach (var preset in presetCatalog.GetAll())
        {
            _out.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"  {preset.Id,-18} {localization.GetString(preset.NameKey)} ({preset.Major}.{preset.Minor}.{preset.Build}.{preset.Revision})"));
        }
    }

    private void PrintProfiles()
    {
        var profiles = profileRepository.LoadProfiles();
        if (profiles.Count == 0)
        {
            _out.WriteLine(localization.GetString("Cli_NoSavedProfiles"));
            return;
        }

        _out.WriteLine(localization.GetString("Cli_ProfilesHeader"));
        foreach (var profile in profiles)
        {
            _out.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"  {profile.Name,-20} {profile.VersionString} ({profile.ProductName})"));
        }
    }

    private void PrintHelp()
    {
        _out.WriteLine(localization.GetString("Cli_UsageHeader"));
        _out.WriteLine();
        WriteHelpLine("--help, -h", "Cli_Help_Help");
        WriteHelpLine("--preset <id>", "Cli_Help_Preset");
        WriteHelpLine("--profile <name>", "Cli_Help_Profile");
        WriteHelpLine("--list-presets", "Cli_Help_ListPresets");
        WriteHelpLine("--list-profiles", "Cli_Help_ListProfiles");
        WriteHelpLine("--major <uint>", "Cli_Help_Major");
        WriteHelpLine("--minor <uint>", "Cli_Help_Minor");
        WriteHelpLine("--build <uint>", "Cli_Help_Build");
        WriteHelpLine("--revision <uint>", "Cli_Help_Revision");
        WriteHelpLine("--sp <uint>", "Cli_Help_Sp");
        WriteHelpLine("--device-family <uint>", "Cli_Help_DeviceFamily");
        WriteHelpLine("--display-version <str>", "Cli_Help_DisplayVersion");
        WriteHelpLine("--release-id <str>", "Cli_Help_ReleaseId");
        WriteHelpLine("--product-name <str>", "Cli_Help_ProductName");
        WriteHelpLine("--edition-id <str>", "Cli_Help_EditionId");
        WriteHelpLine("--extra-files <csv>", "Cli_Help_ExtraFiles");
        WriteHelpLine("--workdir <path>", "Cli_Help_Workdir");
        WriteHelpLine("--no-peb", "Cli_Help_NoPeb");
        WriteHelpLine("--no-files", "Cli_Help_NoFiles");
        WriteHelpLine("--no-registry", "Cli_Help_NoRegistry");
        WriteHelpLine("--no-branding", "Cli_Help_NoBranding");
        WriteHelpLine("--no-children", "Cli_Help_NoChildren");
        WriteHelpLine("--wait", "Cli_Help_Wait");
        WriteHelpLine("--test", "Cli_Help_Test");
        WriteHelpLine("--lang <code>", "Cli_Help_Lang");
        WriteHelpLine("-- <exe> [args...]", "Cli_Help_Target");
    }

    private void WriteHelpLine(string option, string descriptionKey)
    {
        _out.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"  {option,-26} {localization.GetString(descriptionKey)}"));
    }
}
