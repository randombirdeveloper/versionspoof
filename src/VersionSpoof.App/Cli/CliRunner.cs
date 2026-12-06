using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.App.Cli;

public sealed class CliRunner
{
    private readonly ICliParser _cliParser;
    private readonly IPresetCatalog _presetCatalog;
    private readonly IProfileValidator _validator;
    private readonly ISpoofLauncher _launcher;
    private readonly IVerificationService _verificationService;
    private readonly ILocalizationService _localization;

    public CliRunner(
        ICliParser cliParser,
        IPresetCatalog presetCatalog,
        IProfileValidator validator,
        ISpoofLauncher launcher,
        IVerificationService verificationService,
        ILocalizationService localization)
    {
        _cliParser = cliParser;
        _presetCatalog = presetCatalog;
        _validator = validator;
        _launcher = launcher;
        _verificationService = verificationService;
        _localization = localization;
    }

    public int Run(string[] args)
    {
        var options = _cliParser.Parse(args);
        if (!string.IsNullOrWhiteSpace(options.Language))
        {
            _localization.SetLanguage(options.Language);
        }

        if (options.HasErrors)
        {
            Console.Error.WriteLine(options.ErrorMessage);
            PrintHelp();
            return 2;
        }

        if (options.ShowHelp)
        {
            PrintHelp();
            return 0;
        }

        var profile = _cliParser.BuildProfile(options, _presetCatalog);

        if (options.RunVerificationTest)
        {
            var validation = _validator.Validate(profile, requireTargetPath: false);
            if (!validation.IsValid)
            {
                PrintValidationErrors(validation);
                return 2;
            }

            Console.WriteLine(_localization.GetString("Log_VerifyStarted"));
            var report = _verificationService.RunLiveProbeAsync(profile).GetAwaiter().GetResult();
            if (!string.IsNullOrWhiteSpace(report.ErrorMessage))
            {
                Console.Error.WriteLine(_localization.Format("Log_VerifyError", report.ErrorMessage));
                return 1;
            }

            foreach (var item in report.Checks)
            {
                var badge = item.Skipped
                    ? _localization.GetString("Verify_Skip")
                    : item.Passed
                        ? _localization.GetString("Verify_Pass")
                        : _localization.GetString("Verify_Fail");
                Console.WriteLine(_localization.Format("Log_VerifyLine", badge, item.LayerName, item.ExpectedValue, item.ActualValue));
            }

            Console.WriteLine(_localization.Format("Log_VerifySummary", report.PassedCount, report.FailedCount, report.SkippedCount));
            return report.Success ? 0 : 1;
        }

        if (string.IsNullOrWhiteSpace(profile.TargetPath))
        {
            Console.Error.WriteLine(_localization.GetString("Cli_MissingTarget"));
            return 2;
        }

        var launchValidation = _validator.Validate(profile, requireTargetPath: true);
        if (!launchValidation.IsValid)
        {
            PrintValidationErrors(launchValidation);
            return 2;
        }

        Console.WriteLine(_localization.Format(
            "Log_LaunchStarted",
            profile.TargetPath,
            profile.Major,
            profile.Minor,
            profile.Build,
            profile.Revision));

        var result = _launcher.Launch(profile);
        if (!result.Success)
        {
            Console.Error.WriteLine(_localization.Format("Log_LaunchFailed", result.ErrorMessage));
            return result.Win32Error != 0 ? (int)result.Win32Error : 1;
        }

        Console.WriteLine(_localization.Format("Log_LaunchSucceeded", result.ProcessId, result.TargetArchitecture));
        if (profile.WaitForExit)
        {
            Console.WriteLine(_localization.Format("Log_LaunchExitCode", result.ProcessExitCode));
            return result.ProcessExitCode;
        }

        return 0;
    }

    private void PrintValidationErrors(ValidationResult validation)
    {
        foreach (var err in validation.Errors)
        {
            Console.Error.WriteLine(_localization.Format(
                "Log_ValidationFailed",
                _localization.GetString(err.FieldKey),
                _localization.GetString(err.MessageKey)));
        }
    }

    private void PrintHelp()
    {
        Console.WriteLine(_localization.GetString("Cli_UsageHeader"));
        Console.WriteLine();
        Console.WriteLine("  --help, -h                  Show help message");
        Console.WriteLine("  --preset <id>               win11_24h2 | win11_23h2 | win11_22h2 | win10_22h2 | win10_ltsc2021 | win81 | win7_sp1 | custom");
        Console.WriteLine("  --major <uint>              Override OS major version");
        Console.WriteLine("  --minor <uint>              Override OS minor version");
        Console.WriteLine("  --build <uint>              Override OS build number");
        Console.WriteLine("  --revision <uint>           Override OS revision (UBR)");
        Console.WriteLine("  --sp <uint>                 Override Service Pack major");
        Console.WriteLine("  --device-family <uint>      Override Device Family ID (3=Desktop, 4=Server, etc.)");
        Console.WriteLine("  --display-version <str>     Override DisplayVersion (e.g. 24H2)");
        Console.WriteLine("  --release-id <str>          Override ReleaseId (e.g. 2009)");
        Console.WriteLine("  --product-name <str>        Override ProductName");
        Console.WriteLine("  --edition-id <str>          Override EditionID");
        Console.WriteLine("  --extra-files <csv>         Comma-separated extra system files to spoof");
        Console.WriteLine("  --workdir <path>            Working directory for target process");
        Console.WriteLine("  --no-peb                    Disable PEB & kernel API spoofing");
        Console.WriteLine("  --no-files                  Disable system file version spoofing");
        Console.WriteLine("  --no-registry               Disable registry CurrentVersion spoofing");
        Console.WriteLine("  --no-branding               Disable branding & device family spoofing");
        Console.WriteLine("  --no-children               Disable child process propagation");
        Console.WriteLine("  --wait                      Wait for target process exit and return its exit code");
        Console.WriteLine("  --test                      Run live PowerShell verification probe");
        Console.WriteLine("  --lang <code>               Language code (tr | en | de)");
        Console.WriteLine("  -- <exe> [args...]          Target executable and its arguments");
    }
}
