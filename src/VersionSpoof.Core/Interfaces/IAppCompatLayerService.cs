namespace VersionSpoof.Core.Interfaces;

public interface IAppCompatLayerService
{
    string? GetLayer(string executablePath);
    void SetLayer(string executablePath, string layerToken);
    void ClearLayer(string executablePath);
}
