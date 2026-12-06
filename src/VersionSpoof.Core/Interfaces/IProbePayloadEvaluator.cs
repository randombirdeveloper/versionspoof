using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Interfaces;

public interface IProbePayloadEvaluator
{
    IReadOnlyList<ProbeCheckItem> Evaluate(SpoofProfile profile, ProbePayload payload);
}
