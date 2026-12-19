using VersionSpoof.Core.Models;
using VersionSpoof.Core.Services;
using VersionSpoof.Tests.Fakes;
using Xunit;

namespace VersionSpoof.Tests.Core;

public sealed class ProfileValidatorTests
{
    private readonly FakeFileSystem _fileSystem = new();
    private readonly ProfileValidator _validator;

    public ProfileValidatorTests()
    {
        _validator = new ProfileValidator(_fileSystem, new BuiltInPresetCatalog());
    }

    [Fact]
    public void ValidateSucceedsForValidProfileAndExistingPaths()
    {
        _fileSystem.ExistingFiles.Add(@"C:\Apps\app.exe");
        _fileSystem.ExistingDirectories.Add(@"C:\Apps");

        var profile = new SpoofProfile
        {
            TargetPath = @"C:\Apps\app.exe",
            WorkingDirectory = @"C:\Apps"
        };

        var result = _validator.Validate(profile, requireTargetPath: true);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void ValidateReportsRangeErrors()
    {
        var profile = new SpoofProfile
        {
            Major = 0,
            Minor = 100,
            Build = 0,
            ServicePack = 100
        };

        var result = _validator.Validate(profile, requireTargetPath: false);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.FieldKey == "Field_Major" && e.MessageKey == "Validation_MajorRange");
        Assert.Contains(result.Errors, e => e.FieldKey == "Field_Minor" && e.MessageKey == "Validation_MinorRange");
        Assert.Contains(result.Errors, e => e.FieldKey == "Field_Build" && e.MessageKey == "Validation_BuildRange");
        Assert.Contains(result.Errors, e => e.FieldKey == "Field_ServicePack" && e.MessageKey == "Validation_ServicePackRange");
    }

    [Fact]
    public void ValidateReportsBufferOverflowLengths()
    {
        var profile = new SpoofProfile
        {
            DisplayVersion = new string('a', 64),
            ReleaseId = new string('b', 32),
            ProductName = new string('c', 128),
            EditionId = new string('d', 64),
            ExtraSystemFiles = new string('e', 512),
            Arguments = new string('f', 2048)
        };

        var result = _validator.Validate(profile, requireTargetPath: false);

        Assert.False(result.IsValid);
        Assert.Equal(6, result.Errors.Count);
        Assert.All(result.Errors, e => Assert.Equal("Validation_TooLong", e.MessageKey));
    }

    [Fact]
    public void ValidateReportsMissingTargetAndWorkingDirectory()
    {
        var profile = new SpoofProfile
        {
            TargetPath = @"C:\missing.exe",
            WorkingDirectory = @"C:\missing_dir"
        };

        var result = _validator.Validate(profile, requireTargetPath: true);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.FieldKey == "Field_TargetPath" && e.MessageKey == "Validation_TargetNotFound");
        Assert.Contains(result.Errors, e => e.FieldKey == "Field_WorkingDirectory" && e.MessageKey == "Validation_WorkDirNotFound");
    }

    [Fact]
    public void ValidateReportsRequiredTargetWhenBlank()
    {
        var profile = new SpoofProfile { TargetPath = "   " };

        var result = _validator.Validate(profile, requireTargetPath: true);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.FieldKey == "Field_TargetPath" && e.MessageKey == "Validation_TargetRequired");
    }

    [Fact]
    public void EditedPresetReportsConflictingIdentityWithoutBlockingExecution()
    {
        var profile = new SpoofProfile
        {
            Build = 19045,
            DisplayVersion = "22H2",
            ProductName = "Windows 10 Pro"
        };

        var result = _validator.Validate(profile, requireTargetPath: false);

        Assert.True(result.IsValid);
        Assert.Equal(3, result.Warnings.Count);
    }

    [Fact]
    public void CustomProfileChecksKnownBuildWithoutForcingAnEdition()
    {
        var profile = new SpoofProfile
        {
            PresetId = "custom",
            Build = 26100,
            DisplayVersion = "24H2",
            ProductName = "Windows 11 Home"
        };

        Assert.Empty(_validator.GetVersionWarnings(profile));
        profile.ProductName = "Windows 10 Home";
        Assert.Equal("Field_ProductName", Assert.Single(_validator.GetVersionWarnings(profile)).FieldKey);
    }

    [Fact]
    public void ValidateBuildUpperBoundAccepts65535AndRejects65536()
    {
        var maxValid = new SpoofProfile { Build = 65535 };
        var validResult = _validator.Validate(maxValid, requireTargetPath: false);
        Assert.True(validResult.IsValid);
        Assert.DoesNotContain(validResult.Errors, e => e.FieldKey == "Field_Build");

        var tooHigh = new SpoofProfile { Build = 65536 };
        var invalidResult = _validator.Validate(tooHigh, requireTargetPath: false);
        Assert.False(invalidResult.IsValid);
        Assert.Contains(invalidResult.Errors, e => e.FieldKey == "Field_Build" && e.MessageKey == "Validation_BuildRange");
    }
}
