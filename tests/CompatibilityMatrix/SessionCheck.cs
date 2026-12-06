using System.Runtime.InteropServices;
using System.Text.Json;
using VersionSpoof.Core.Models;
using VersionSpoof.Core.Services;
using VersionSpoof.Infrastructure.Services;

internal static class SessionCheck
{
    public static int Run(string binDirectory, string scenarioDirectory, string presetId)
    {
        var catalog = new BuiltInPresetCatalog();
        var preset = catalog.GetById(presetId);
        if (preset is null)
        {
            return 2;
        }

        NativeLibrary.SetDllImportResolver(typeof(NativeSpoofLauncher).Assembly, (name, _, _) =>
            name == "VersionSpoofBridge64.dll" ? NativeLibrary.Load(Path.Combine(binDirectory, name)) : IntPtr.Zero);

        var profile = new SpoofProfile
        {
            TargetScope = TargetScope.AllApplications,
            WorkingDirectory = scenarioDirectory,
            Arguments = $"/D /C application\\CompatibilityProbe.exe {preset.Id}.session.json",
            WaitForExit = true
        };
        catalog.ApplyPreset(profile, preset);
        profile.Flags &= ~SpoofLayerFlags.PropagateToChildren;

        var localization = new JsonLocalizationService(Path.Combine(binDirectory, "Locales"), "en");
        var result = new NativeSpoofLauncher(localization, binDirectory).Launch(profile);
        Console.WriteLine(JsonSerializer.Serialize(result));
        return result.Success ? 0 : 1;
    }
}
