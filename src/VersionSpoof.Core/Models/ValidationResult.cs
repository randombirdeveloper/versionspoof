namespace VersionSpoof.Core.Models;

public sealed record ValidationError(string FieldKey, string MessageKey);

public sealed class ValidationResult
{
    public bool IsValid => Errors.Count == 0;
    public IReadOnlyList<ValidationError> Errors { get; init; } = Array.Empty<ValidationError>();

    public static ValidationResult Valid() => new();

    public static ValidationResult Invalid(IReadOnlyList<ValidationError> errors) => new()
    {
        Errors = errors
    };
}
