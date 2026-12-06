using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Interfaces;

public interface IProfileValidator
{
    ValidationResult Validate(SpoofProfile profile, bool requireTargetPath);
}
