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
    TextWriter? error = null,
    IGlobalSpoofController? globalController = null)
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

        if (options.StartSession && (!string.IsNullOrWhiteSpace(options.TargetPath) || options.NoChildren || options.RunVerificationTest))
        {
            _err.WriteLine(localization.GetString("Cli_Error_SessionConflict"));
            return 2;
        }

        if (!string.IsNullOrWhiteSpace(options.PresetId) && presetCatalog.GetById(options.PresetId) is null)
        {
            _err.WriteLine(localization.Format("Cli_PresetNotFound", options.PresetId));
            return 2;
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

        if (options.GlobalOperation is not null ||
            (profile.TargetScope == TargetScope.MachineWide &&
             !options.RunVerificationTest &&
             !options.StartSession &&
             string.IsNullOrWhiteSpace(options.TargetPath)))
        {
            if (globalController is null || options.StartSession || options.RunVerificationTest || !string.IsNullOrWhiteSpace(options.TargetPath))
            {
                _err.WriteLine(localization.GetString("Global_Conflict"));
                return 2;
            }
            var operation = options.GlobalOperation ?? "enable";
            if (operation == "enable" && !validator.Validate(profile, false).IsValid)
            {
                PrintValidationErrors(validator.Validate(profile, false));
                return 2;
            }
            try
            {
                string[]? ifeoTargets = null;
                if (options.GlobalIfeoTargets.Count > 0)
                {
                    ifeoTargets = [.. options.GlobalIfeoTargets];
                }
                GlobalAppRule[]? appRules = null;
                if (operation == "enable" && options.GlobalAppRuleSpecs.Count > 0)
                {
                    var parsedRules = new List<GlobalAppRule>(options.GlobalAppRuleSpecs.Count);
                    foreach (var spec in options.GlobalAppRuleSpecs)
                    {
                        var separatorIndex = spec.IndexOf('=');
                        if (separatorIndex <= 0 || separatorIndex >= spec.Length - 1)
                        {
                            _err.WriteLine(localization.Format("Global_InvalidRule", spec));
                            return 2;
                        }

                        var target = spec[..separatorIndex].Trim();
                        var presetId = spec[(separatorIndex + 1)..].Trim();
                        var preset = string.IsNullOrWhiteSpace(presetId) ? null : presetCatalog.GetById(presetId);
                        if (string.IsNullOrWhiteSpace(target) || preset is null)
                        {
                            _err.WriteLine(localization.Format("Global_InvalidRule", spec));
                            return 2;
                        }

                        var ruleProfile = new SpoofProfile();
                        presetCatalog.ApplyPreset(ruleProfile, preset);
                        parsedRules.Add(new GlobalAppRule(target, ruleProfile));
                    }

                    appRules = [.. parsedRules];
                }
                var policy = operation == "enable" ? new GlobalSpoofPolicy(profile,
                    options.GlobalAllSessions ? null : System.Diagnostics.Process.GetCurrentProcess().SessionId,
                    options.GlobalIncludeExisting, [.. options.GlobalExcludedPaths], ifeoTargets,
                    appRules, options.GlobalOnlyMatchingRules, options.GlobalPersist) : null;
                var response = globalController.ExecuteAsync(new(operation, policy)).GetAwaiter().GetResult();
                _out.WriteLine(localization.Format("Global_Status", localization.GetString(response.Status.Enabled ? "Global_Enabled" : "Global_Disabled"),
                    response.Status.Processes.Count(state => state.Active), response.Status.Processes.Count(state => state.Error != 0 && !state.Unsupported), response.Status.Processes.Count(state => state.Unsupported)));
                if (response.Status.Telemetry is { } telemetry)
                {
                    _out.WriteLine(FormatGlobalTelemetry(telemetry));
                }
                foreach (var state in response.Status.Processes)
                {
                    _out.WriteLine(localization.Format("Global_ProcessMode", state.ProcessId, state.Path, localization.GetString(state.StatusKey), localization.GetString(state.CaptureModeKey), state.Error));
                }
                if (response.Error != 0 && !string.IsNullOrWhiteSpace(response.ErrorDetail))
                {
                    _err.WriteLine(response.ErrorDetail);
                }
                return response.Error == 0 ? 0 : 1;
            }
            catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException or OperationCanceledException or System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                _err.WriteLine(exception is System.ComponentModel.Win32Exception { NativeErrorCode: 1223 }
                    ? localization.GetString("Global_Cancelled")
                    : localization.Format("Global_Unavailable", exception.Message));
                return 1;
            }
        }

        if (options.RunVerificationTest)
        {
            var validation = validator.Validate(profile, requireTargetPath: false);
            if (!validation.IsValid)
            {
                PrintValidationErrors(validation);
                return 2;
            }

            PrintValidationWarnings(validation);
            _out.WriteLine(localization.GetString("Log_VerifyStarted"));
            var report = verificationService.RunLiveProbeAsync(profile).GetAwaiter().GetResult();
            if (!string.IsNullOrWhiteSpace(report.ErrorMessage))
            {
                _err.WriteLine(localization.Format("Log_VerifyError", report.ErrorMessage));
                return 1;
            }

            if (!string.IsNullOrWhiteSpace(report.BaselineError))
            {
                _err.WriteLine(report.BaselineError);
            }

            foreach (var item in report.Checks)
            {
                var badge = localization.GetString(item.Skipped ? "Verify_Skip" :
                    item.Unavailable ? "Verify_Unavailable" :
                    item.WasAlreadyMatching ? "Verify_AlreadyMatched" :
                    item.Passed ? "Verify_Pass" : "Verify_Fail");
                var actual = item.Unavailable ? localization.GetString("Verify_Unavailable") : item.ActualValue;
                _out.WriteLine(localization.Format("Log_VerifyLine", badge, item.LayerName, item.ExpectedValue, actual));
                _out.WriteLine(localization.Format("Verify_BaselineLine",
                    item.BaselineValue ?? localization.GetString("Verify_Unavailable")));
            }

            _out.WriteLine(localization.Format("Log_VerifySummary", report.PassedCount, report.FailedCount, report.SkippedCount));
            if (report.IsInconclusive)
            {
                _out.WriteLine(localization.GetString("Verify_Unavailable"));
            }

            if (report.UnavailableCount > 0)
            {
                _out.WriteLine(localization.Format("Verify_UnavailableCount", report.UnavailableCount));
            }

            return report.Success && !report.IsInconclusive ? 0 : 1;
        }

        var startsSession = profile.StartsCommandSession() &&
            (options.StartSession || !string.IsNullOrWhiteSpace(options.ProfileName));
        if (startsSession && options.NoChildren)
        {
            _err.WriteLine(localization.GetString("Cli_Error_SessionConflict"));
            return 2;
        }

        if (!startsSession && string.IsNullOrWhiteSpace(profile.TargetPath))
        {
            _err.WriteLine(localization.GetString("Cli_MissingTarget"));
            return 2;
        }

        if (!startsSession &&
            VersionSpoof.Infrastructure.Services.ShortcutResolver.TryResolve(profile.TargetPath, out var resolvedShortcut))
        {
            profile.TargetPath = resolvedShortcut.TargetPath;
            if (string.IsNullOrWhiteSpace(profile.Arguments) && !string.IsNullOrWhiteSpace(resolvedShortcut.Arguments))
            {
                profile.Arguments = resolvedShortcut.Arguments;
            }
            if (string.IsNullOrWhiteSpace(profile.WorkingDirectory) && !string.IsNullOrWhiteSpace(resolvedShortcut.WorkingDirectory))
            {
                profile.WorkingDirectory = resolvedShortcut.WorkingDirectory;
            }
        }

        var launchValidation = validator.Validate(profile, requireTargetPath: !startsSession);
        if (!launchValidation.IsValid)
        {
            PrintValidationErrors(launchValidation);
            return 2;
        }

        PrintValidationWarnings(launchValidation);
        _out.WriteLine(localization.Format(
            "Log_LaunchStarted",
            startsSession ? localization.GetString("Label_SessionScope") : profile.TargetPath,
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

    private void PrintValidationWarnings(ValidationResult validation)
    {
        foreach (var warning in validation.Warnings)
        {
            _err.WriteLine(localization.GetString(warning.MessageKey));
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
        WriteHelpLine("--session", "Cli_Help_Session");
        WriteHelpLine("--major <uint>", "Cli_Help_Major");
        WriteHelpLine("--minor <uint>", "Cli_Help_Minor");
        WriteHelpLine("--build <uint>", "Cli_Help_Build");
        WriteHelpLine("--revision <uint>", "Cli_Help_Revision");
        WriteHelpLine("--sp <uint>", "Cli_Help_Sp");
        WriteHelpLine("--device-family <uint>", "Cli_Help_DeviceFamily");
        WriteHelpLine("--global | --global-stop | --global-status", "Global_Help");
        WriteHelpLine("--global-all-sessions | --global-existing | --global-exclude <path>", "Global_HelpOptions");
        WriteHelpLine("--global-ifeo <exe>", "Global_HelpIfeo");
        WriteHelpLine("--global-rule <exe=preset>", "Global_HelpRule");
        WriteHelpLine("--global-only-rules", "Global_HelpOnlyRules");
        WriteHelpLine("--global-persist", "Global_HelpPersist");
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

    private string FormatGlobalTelemetry(GlobalEngineTelemetry telemetry)
    {
        return localization.Format(
            "Global_EngineTelemetry",
            localization.GetString(telemetry.SharedPolicyActive ? "Global_Enabled" : "Global_Disabled"),
            localization.GetString(telemetry.EtwMonitorActive ? "Global_Enabled" : "Global_Disabled"),
            localization.GetString(telemetry.WarmWorker64Ready ? "Global_Enabled" : "Global_Disabled"),
            localization.GetString(telemetry.WarmWorker32Ready ? "Global_Enabled" : "Global_Disabled"),
            telemetry.ActiveLauncherHooks,
            telemetry.RegisteredIfeoTargets);
    }

    private void WriteHelpLine(string option, string descriptionKey)
    {
        _out.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"  {option,-26} {localization.GetString(descriptionKey)}"));
    }
}
