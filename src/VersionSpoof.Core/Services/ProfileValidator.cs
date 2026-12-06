using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Services;

public sealed class ProfileValidator(IFileSystem fileSystem) : IProfileValidator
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

        if (profile.Build == 0)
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

        return errors.Count == 0 ? ValidationResult.Valid() : ValidationResult.Invalid(errors);
    }
}
