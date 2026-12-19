using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Services;

public sealed class ProfileValidator(IFileSystem fileSystem, IPresetCatalog? presetCatalog = null) : IProfileValidator
{
    public ValidationResult Validate(SpoofProfile profile, bool requireTargetPath)
    {
        var errors = new List<ValidationError>();

        if (profile.Major == 0 || profile.Major > 99)
        {
            errors.Add(new ValidationError("Field_Major", "Validation_MajorRange"));
        }

        if (profile.Minor > 99)
        {
            errors.Add(new ValidationError("Field_Minor", "Validation_MinorRange"));
        }

        if (profile.Build == 0 || profile.Build > 65535)
        {
            errors.Add(new ValidationError("Field_Build", "Validation_BuildRange"));
        }

        if (profile.ServicePack > 99)
        {
            errors.Add(new ValidationError("Field_ServicePack", "Validation_ServicePackRange"));
        }

        if (profile.DisplayVersion.Length >= 64)
        {
            errors.Add(new ValidationError("Field_DisplayVersion", "Validation_TooLong"));
        }

        if (profile.ReleaseId.Length >= 32)
        {
            errors.Add(new ValidationError("Field_ReleaseId", "Validation_TooLong"));
        }

        if (profile.ProductName.Length >= 128)
        {
            errors.Add(new ValidationError("Field_ProductName", "Validation_TooLong"));
        }

        if (profile.EditionId.Length >= 64)
        {
            errors.Add(new ValidationError("Field_EditionId", "Validation_TooLong"));
        }

        if (profile.ExtraSystemFiles.Length >= 512)
        {
            errors.Add(new ValidationError("Field_ExtraSystemFiles", "Validation_TooLong"));
        }

        if (requireTargetPath)
        {
            if (string.IsNullOrWhiteSpace(profile.TargetPath))
            {
                errors.Add(new ValidationError("Field_TargetPath", "Validation_TargetRequired"));
            }
            else if (profile.TargetPath.Length >= 520)
            {
                errors.Add(new ValidationError("Field_TargetPath", "Validation_TooLong"));
            }
            else if (!fileSystem.FileExists(profile.TargetPath))
            {
                errors.Add(new ValidationError("Field_TargetPath", "Validation_TargetNotFound"));
            }
        }

        if (profile.Arguments.Length >= 2048)
        {
            errors.Add(new ValidationError("Field_Arguments", "Validation_TooLong"));
        }

        if (!string.IsNullOrWhiteSpace(profile.WorkingDirectory))
        {
            if (profile.WorkingDirectory.Length >= 520)
            {
                errors.Add(new ValidationError("Field_WorkingDirectory", "Validation_TooLong"));
            }
            else if (!fileSystem.DirectoryExists(profile.WorkingDirectory))
            {
                errors.Add(new ValidationError("Field_WorkingDirectory", "Validation_WorkDirNotFound"));
            }
        }

        return new ValidationResult { Errors = errors, Warnings = GetVersionWarnings(profile) };
    }

    public IReadOnlyList<ValidationWarning> GetVersionWarnings(SpoofProfile profile)
    {
        var warnings = new List<ValidationWarning>();
        if (presetCatalog is null)
        {
            return warnings;
        }

        var candidates = presetCatalog.GetAll().Where(p => p.Id != "custom"
            && p.Major == profile.Major && p.Minor == profile.Minor && p.Build == profile.Build).ToArray();
        var preset = presetCatalog.GetById(profile.PresetId);
        if (preset is not null && preset.Id != "custom")
        {
            if (preset.Major != profile.Major || preset.Minor != profile.Minor || preset.Build != profile.Build)
            {
                warnings.Add(new("Field_Build", "Validation_WarnPresetBuild"));
            }

            candidates = [preset];
        }

        if (candidates.Length == 0)
        {
            return warnings;
        }

        if (!string.IsNullOrWhiteSpace(profile.DisplayVersion) &&
            candidates.All(p => !string.Equals(p.DisplayVersion, profile.DisplayVersion.Trim(), StringComparison.OrdinalIgnoreCase)
                && (!string.IsNullOrEmpty(p.DisplayVersion) ||
                    !string.Equals(p.ReleaseId, profile.DisplayVersion.Trim(), StringComparison.OrdinalIgnoreCase))))
        {
            warnings.Add(new("Field_DisplayVersion", "Validation_WarnDisplayVersion"));
        }

        var family = WindowsProductFamily(profile.ProductName);
        if (family is not null && candidates.All(p => !string.Equals(
            WindowsProductFamily(p.ProductName), family, StringComparison.OrdinalIgnoreCase)))
        {
            warnings.Add(new("Field_ProductName", "Validation_WarnProductFamily"));
        }

        return warnings;
    }

    private static string? WindowsProductFamily(string productName)
    {
        var words = productName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2 || !string.Equals(words[0], "Windows", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return words[1].Equals("Server", StringComparison.OrdinalIgnoreCase) && words.Length >= 3
            ? $"{words[1]} {words[2]}"
            : words[1];
    }
}
