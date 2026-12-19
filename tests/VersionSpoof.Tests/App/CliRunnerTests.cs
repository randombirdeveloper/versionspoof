using System.IO;
using VersionSpoof.App.Cli;
using VersionSpoof.Core.Models;
using VersionSpoof.Core.Services;
using VersionSpoof.Tests.Fakes;
using Xunit;

namespace VersionSpoof.Tests.App;

public sealed class CliRunnerTests
{
    private readonly FakeFileSystem _fileSystem = new();
    private readonly InMemoryProfileRepository _repository = new();
    private readonly FakeSpoofLauncher _launcher = new();
    private readonly FakeVerificationService _verifier = new();
    private readonly BuiltInPresetCatalog _presets = new();
    private readonly CliArgumentParser _parser = new();

    private (CliRunner Runner, StringWriter Out, StringWriter Err) CreateRunner(string language = "en")
    {
        var localization = TestPaths.CreateLocalization(language);
        var validator = new ProfileValidator(_fileSystem);
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var runner = new CliRunner(
            _parser,
            _presets,
            _repository,
            validator,
            _launcher,
            _verifier,
            localization,
            stdout,
            stderr);
        return (runner, stdout, stderr);
    }

    [Fact]
    public void HelpPrintsLocalizedOutputAndReturnsZero()
    {
        var (runner, stdout, stderr) = CreateRunner("en");

        var code = runner.Run(["--lang", "tr", "--help"]);

        Assert.Equal(0, code);
        Assert.Contains("Kullanım:", stdout.ToString(), StringComparison.Ordinal);
        Assert.Contains("--list-presets", stdout.ToString(), StringComparison.Ordinal);
        Assert.Equal(string.Empty, stderr.ToString());
    }

    [Fact]
    public void ListPresetsOutputsBuiltInPresets()
    {
        var (runner, stdout, _) = CreateRunner("en");

        var code = runner.Run(["--list-presets"]);

        Assert.Equal(0, code);
        Assert.Contains("win11_25h2", stdout.ToString(), StringComparison.Ordinal);
        Assert.Contains("winserver_2025", stdout.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ListProfilesOutputsSavedProfiles()
    {
        _repository.SaveProfile(new SpoofProfile { Name = "DevProfile", Build = 26200 });
        var (runner, stdout, _) = CreateRunner("en");

        var code = runner.Run(["--list-profiles"]);

        Assert.Equal(0, code);
        Assert.Contains("DevProfile", stdout.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownOptionReturnsTwoWithLocalizedError()
    {
        var (runner, _, stderr) = CreateRunner("de");

        var code = runner.Run(["--bogus"]);

        Assert.Equal(2, code);
        Assert.Contains("Unbekannte Option: --bogus", stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void LaunchWithSavedProfileAndWaitReturnsExitCode()
    {
        _fileSystem.ExistingFiles.Add(@"C:\Apps\tool.exe");
        _repository.SaveProfile(new SpoofProfile
        {
            Name = "ToolProfile",
            PresetId = "win10_22h2",
            Major = 10,
            Build = 19045,
            TargetPath = @"C:\Apps\tool.exe"
        });
        _launcher.LaunchResultToReturn = new LaunchResult
        {
            Success = true,
            ProcessId = 777,
            TargetArchitecture = 64,
            ProcessExitCode = 42
        };

        var (runner, stdout, _) = CreateRunner("en");
        var code = runner.Run(["--profile", "ToolProfile", "--wait"]);

        Assert.Equal(42, code);
        Assert.NotNull(_launcher.LastLaunchedProfile);
        Assert.Equal(19045u, _launcher.LastLaunchedProfile.Build);
        Assert.Contains("PID=777", stdout.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void MissingProfileReturnsTwo()
    {
        var (runner, _, stderr) = CreateRunner("en");

        var code = runner.Run(["--profile", "DoesNotExist"]);

        Assert.Equal(2, code);
        Assert.Contains("DoesNotExist", stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void SessionPreviewLaunchesWithoutATarget()
    {
        var profile = _parser.BuildProfile(_parser.Parse(["--session", "--preset", "win10_22h2"]), _presets);
        profile.Flags &= ~SpoofLayerFlags.PropagateToChildren;
        var preview = new CliCommandFormatter(_presets).FormatCommand(profile);
        var (runner, stdout, stderr) = CreateRunner();

        Assert.Equal("VersionSpoof.exe --preset win10_22h2 --session", preview);
        Assert.Equal(0, runner.Run(preview.Split(' ').Skip(1).ToArray()));
        Assert.True(_launcher.LastLaunchedProfile?.StartsCommandSession());
        Assert.Contains("Command Prompt session", stdout.ToString(), StringComparison.Ordinal);
        Assert.Empty(stderr.ToString());
    }

    [Fact]
    public void SavedSessionProfileLaunchesWithoutATarget()
    {
        var profile = _parser.BuildProfile(_parser.Parse(["--session"]), _presets);
        profile.Name = "LegacySession";
        _repository.SaveProfile(profile);
        var (runner, _, _) = CreateRunner();

        Assert.Equal(0, runner.Run(["--profile", profile.Name]));
        Assert.True(_launcher.LastLaunchedProfile?.StartsCommandSession());
    }

    [Theory]
    [InlineData("--no-children")]
    [InlineData("--test")]
    [InlineData(@"C:\Apps\tool.exe")]
    public void SessionRejectsConflictingArguments(string argument)
    {
        var (runner, _, stderr) = CreateRunner();

        Assert.Equal(2, runner.Run(["--session", argument]));
        Assert.Contains("--session cannot be combined", stderr.ToString(), StringComparison.Ordinal);
        Assert.Null(_launcher.LastLaunchedProfile);
    }

    [Fact]
    public void LaunchWithoutSessionOrTargetReturnsTwo()
    {
        var (runner, _, _) = CreateRunner();

        Assert.Equal(2, runner.Run(["--preset", "win10_22h2"]));
        Assert.Null(_launcher.LastLaunchedProfile);
    }

    [Fact]
    public void VerificationTestReturnsZeroOnPassAndOneOnFailure()
    {
        var (runner, stdout, _) = CreateRunner("en");
        Assert.Equal(0, runner.Run(["--test"]));
        Assert.Contains("2 passed", stdout.ToString(), StringComparison.Ordinal);

        _verifier.ReportToReturn = new ProbeReport
        {
            Success = false,
            Checks = [new ProbeCheckItem("PEB", "10.0.26200", "10.0.19045", false)]
        };

        var (runner2, _, _) = CreateRunner("en");
        Assert.Equal(1, runner2.Run(["--test"]));
    }

    [Fact]
    public void UnknownPresetWithTestReturnsTwoAndWritesPresetNotFound()
    {
        var localization = TestPaths.CreateLocalization("en");
        var (runner, _, stderr) = CreateRunner("en");

        var code = runner.Run(["--preset", "nonexistent_preset_xyz", "--test"]);

        Assert.Equal(2, code);
        Assert.Contains(localization.Format("Cli_PresetNotFound", "nonexistent_preset_xyz"), stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void SavedMachineWideProfileWithTestRunsVerificationInsteadOfConflict()
    {
        var localization = TestPaths.CreateLocalization("en");
        _repository.SaveProfile(new SpoofProfile
        {
            Name = "GlobalProfile",
            PresetId = "win11_25h2",
            Major = 10,
            Build = 26200,
            TargetScope = TargetScope.MachineWide
        });
        var (runner, stdout, stderr) = CreateRunner("en");

        var code = runner.Run(["--profile", "GlobalProfile", "--test"]);

        Assert.Equal(0, code);
        Assert.Contains("2 passed", stdout.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(localization.GetString("Global_Conflict"), stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ExplicitGlobalWithTestReturnsTwoAndWritesGlobalConflict()
    {
        var localization = TestPaths.CreateLocalization("en");
        var (runner, _, stderr) = CreateRunner("en");

        var code = runner.Run(["--global", "--test"]);

        Assert.Equal(2, code);
        Assert.Contains(localization.GetString("Global_Conflict"), stderr.ToString(), StringComparison.Ordinal);
    }
}
