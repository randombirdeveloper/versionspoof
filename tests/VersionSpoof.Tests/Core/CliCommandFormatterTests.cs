using System.Runtime.InteropServices;
using VersionSpoof.Core.Models;
using VersionSpoof.Core.Services;
using Xunit;

namespace VersionSpoof.Tests.Core;

public sealed partial class CliCommandFormatterTests
{
    private readonly BuiltInPresetCatalog _catalog = new();
    private readonly CliCommandFormatter _formatter;

    public CliCommandFormatterTests()
    {
        _formatter = new CliCommandFormatter(_catalog);
    }

    [Fact]
    public void FormatCommandEmitsConcisePresetCommand()
    {
        var profile = new SpoofProfile();
        var preset = _catalog.GetById("win11_25h2");
        Assert.NotNull(preset);
        _catalog.ApplyPreset(profile, preset);

        var command = _formatter.FormatCommand(profile);

        Assert.Equal("VersionSpoof.exe --preset win11_25h2 --session", command);
    }

    [Fact]
    public void FormatCommandIncludesOverridesDisabledFlagsAndQuotedTarget()
    {
        var profile = new SpoofProfile
        {
            PresetId = "win11_24h2",
            Major = 10,
            Minor = 0,
            Build = 26199,
            Revision = 2033,
            ServicePack = 0,
            DeviceFamily = 3,
            DisplayVersion = "24H2",
            ReleaseId = "2009",
            ProductName = "Windows 11 Pro",
            EditionId = "Professional",
            Flags = SpoofLayerFlags.SpoofPeb | SpoofLayerFlags.SpoofRegistry,
            WaitForExit = true,
            TargetPath = @"C:\Program Files\Demo\demo.exe",
            Arguments = "--verbose"
        };

        var command = _formatter.FormatCommand(profile);

        Assert.Contains("--preset win11_24h2", command, StringComparison.Ordinal);
        Assert.Contains("--build 26199", command, StringComparison.Ordinal);
        Assert.Contains("--no-files", command, StringComparison.Ordinal);
        Assert.Contains("--no-branding", command, StringComparison.Ordinal);
        Assert.Contains("--no-children", command, StringComparison.Ordinal);
        Assert.Contains("--wait", command, StringComparison.Ordinal);
        Assert.Contains("-- \"C:\\Program Files\\Demo\\demo.exe\" --verbose", command, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatCommandEmitsExplicitFieldsForCustomPreset()
    {
        var profile = new SpoofProfile
        {
            PresetId = "custom",
            Major = 6,
            Minor = 3,
            Build = 9600,
            Revision = 1234,
            ProductName = "Custom OS"
        };

        var command = _formatter.FormatCommand(profile);

        Assert.Contains("--preset custom", command, StringComparison.Ordinal);
        Assert.Contains("--major 6", command, StringComparison.Ordinal);
        Assert.Contains("--minor 3", command, StringComparison.Ordinal);
        Assert.Contains("--build 9600", command, StringComparison.Ordinal);
        Assert.Contains("--revision 1234", command, StringComparison.Ordinal);
        Assert.Contains("--product-name \"Custom OS\"", command, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatCommandOmitsTargetWhenScopeIsMachineWide()
    {
        var profile = new SpoofProfile
        {
            PresetId = "win11_25h2",
            TargetScope = TargetScope.MachineWide,
            TargetPath = @"C:\Apps\should_not_emit.exe",
            Arguments = "--verbose"
        };

        var command = _formatter.FormatCommand(profile);

        Assert.Contains(" --global", command, StringComparison.Ordinal);
        Assert.DoesNotContain(" -- ", command, StringComparison.Ordinal);
        Assert.DoesNotContain("should_not_emit.exe", command, StringComparison.Ordinal);
        Assert.DoesNotContain("--verbose", command, StringComparison.Ordinal);
    }

    [Fact]
    public void TrailingBackslashAndEmbeddedQuoteRoundTripThroughCommandLineToArgvW()
    {
        var parser = new CliArgumentParser();
        const string trailingBackslashPath = @"C:\My App\";
        const string escapedQuoteArg = "foo\\\"bar";

        var parsedInput = parser.Parse(["--", @"C:\Apps\demo.exe", trailingBackslashPath, escapedQuoteArg]);
        var profile = new SpoofProfile
        {
            PresetId = "win11_25h2",
            TargetScope = TargetScope.SpecificApplication,
            TargetPath = trailingBackslashPath,
            Arguments = parsedInput.Arguments,
            WorkingDirectory = trailingBackslashPath
        };

        var command = _formatter.FormatCommand(profile);
        var argv = SplitCommandLineWindows(command);
        var roundTripped = parser.Parse(argv[1..]);

        Assert.False(roundTripped.HasErrors);
        Assert.Equal(trailingBackslashPath, roundTripped.WorkingDirectory);
        Assert.Equal(trailingBackslashPath, roundTripped.TargetPath);
        Assert.Equal(parsedInput.Arguments, roundTripped.Arguments);

        var separatorIndex = Array.IndexOf(argv, "--");
        Assert.True(separatorIndex >= 0);
        Assert.Equal(trailingBackslashPath, argv[separatorIndex + 1]);
        Assert.Equal(trailingBackslashPath, argv[separatorIndex + 2]);
        Assert.Equal(escapedQuoteArg, argv[separatorIndex + 3]);
    }

    private static string[] SplitCommandLineWindows(string commandLine)
    {
        var argvPtr = CommandLineToArgvW(commandLine, out var count);
        Assert.NotEqual(nint.Zero, argvPtr);
        try
        {
            var result = new string[count];
            for (var i = 0; i < count; i++)
            {
                var entryPtr = Marshal.ReadIntPtr(argvPtr, i * nint.Size);
                result[i] = Marshal.PtrToStringUni(entryPtr) ?? string.Empty;
            }
            return result;
        }
        finally
        {
            _ = LocalFree(argvPtr);
        }
    }

    [LibraryImport("shell32.dll", EntryPoint = "CommandLineToArgvW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CommandLineToArgvW(string lpCmdLine, out int pNumArgs);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint LocalFree(nint hMem);
}
