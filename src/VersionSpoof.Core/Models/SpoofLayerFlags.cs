namespace VersionSpoof.Core.Models;

[Flags]
public enum SpoofLayerFlags : uint
{
    None = 0,
    SpoofPeb = 1u << 0,
    SpoofSystemFiles = 1u << 1,
    SpoofRegistry = 1u << 2,
    SpoofBranding = 1u << 3,
    PropagateToChildren = 1u << 4,
    All = SpoofPeb | SpoofSystemFiles | SpoofRegistry | SpoofBranding | PropagateToChildren
}
