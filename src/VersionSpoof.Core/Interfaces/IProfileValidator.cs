using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Interfaces;

public interface IProfileValidator
{
    IReadOnlyList<ValidationWarning> GetVersionWarnings(SpoofProfile profile);

    ValidationResult Validate(SpoofProfile profile, bool requireTargetPath);
}
