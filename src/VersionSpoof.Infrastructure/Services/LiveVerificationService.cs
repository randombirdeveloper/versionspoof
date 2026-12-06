using System.Text;
using System.Text.Json;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Infrastructure.Services;

public sealed class LiveVerificationService : IVerificationService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ISpoofLauncher _launcher;
    private readonly ILocalizationService _localization;

    public LiveVerificationService(ISpoofLauncher launcher, ILocalizationService localization)
    {
        _launcher = launcher;
        _localization = localization;
    }

    public Task<ProbeReport> RunLiveProbeAsync(SpoofProfile profile, CancellationToken cancellationToken = default)
    {
        return Task.Run(() => ExecuteProbe(profile, cancellationToken), cancellationToken);
    }

    private ProbeReport ExecuteProbe(SpoofProfile profile, CancellationToken cancellationToken)
    {
        var token = Guid.NewGuid().ToString("N");
        var tempDir = Path.GetTempPath();
        var scriptPath = Path.Combine(tempDir, $"vs_probe_{token}.ps1");
        var outputPath = Path.Combine(tempDir, $"vs_probe_{token}.json");

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var script = BuildProbeScript(outputPath);
            File.WriteAllText(scriptPath, script, new UTF8Encoding(false));

            var psPath = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!File.Exists(psPath))
            {
                psPath = "powershell.exe";
            }

            var probeProfile = profile.Clone();
            probeProfile.TargetPath = psPath;
            probeProfile.Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{scriptPath}\"";
            probeProfile.WorkingDirectory = tempDir;
            probeProfile.WaitForExit = true;

            var launchResult = _launcher.Launch(probeProfile);
            if (!launchResult.Success)
            {
                return new ProbeReport
                {
                    Success = false,
                    ErrorMessage = launchResult.ErrorMessage
                };
            }

            if (!File.Exists(outputPath))
            {
                return new ProbeReport
                {
                    Success = false,
                    ErrorMessage = _localization.Format("Verify_OutputMissing", launchResult.ProcessExitCode)
                };
            }

            var rawJson = File.ReadAllText(outputPath, Encoding.UTF8);
            var payload = JsonSerializer.Deserialize<ProbePayload>(rawJson, JsonOptions);
            if (payload is null)
            {
                return new ProbeReport
                {
                    Success = false,
                    ErrorMessage = _localization.GetString("Verify_ParseFailed"),
                    RawOutput = rawJson
                };
            }

            var checks = EvaluatePayload(profile, payload);
            var allPassed = checks.All(c => c.Passed || c.Skipped);

            return new ProbeReport
            {
                Success = allPassed,
                RawOutput = rawJson,
                Checks = checks
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new ProbeReport
            {
                Success = false,
                ErrorMessage = ex.Message
            };
        }
        finally
        {
            TryDelete(scriptPath);
            TryDelete(outputPath);
        }
    }

    private static string BuildProbeScript(string outputPath)
    {
        var escapedOutput = outputPath.Replace("'", "''");
        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'SilentlyContinue'");
        sb.AppendLine("$os = [System.Environment]::OSVersion.Version");
        sb.AppendLine("$ntosPath = Join-Path $env:windir 'System32\\ntoskrnl.exe'");
        sb.AppendLine("$ntos = (Get-Item $ntosPath).VersionInfo");
        sb.AppendLine("$reg = Get-ItemProperty 'HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion'");
        sb.AppendLine("$devFamily = -1");
        sb.AppendLine("try {");
        sb.AppendLine("  Add-Type -Namespace VsProbe -Name Native -MemberDefinition '[DllImport(\"ntdll.dll\")] public static extern void RtlGetDeviceFamilyInfoEnum(out ulong uap, out uint fam, out uint form);'");
        sb.AppendLine("  $uap = [uint64]0; $fam = [uint32]0; $form = [uint32]0");
        sb.AppendLine("  [VsProbe.Native]::RtlGetDeviceFamilyInfoEnum([ref]$uap, [ref]$fam, [ref]$form)");
        sb.AppendLine("  $devFamily = [int]$fam");
        sb.AppendLine("} catch {}");
        sb.AppendLine("$data = [ordered]@{");
        sb.AppendLine("  OsMajor = $os.Major");
        sb.AppendLine("  OsMinor = $os.Minor");
        sb.AppendLine("  OsBuild = $os.Build");
        sb.AppendLine("  OsRevision = $os.Revision");
        sb.AppendLine("  NtosFileVersion = $ntos.FileVersion");
        sb.AppendLine("  NtosMajor = $ntos.FileMajorPart");
        sb.AppendLine("  NtosMinor = $ntos.FileMinorPart");
        sb.AppendLine("  NtosBuild = $ntos.FileBuildPart");
        sb.AppendLine("  NtosPrivate = $ntos.FilePrivatePart");
        sb.AppendLine("  RegCurrentBuild = [string]$reg.CurrentBuild");
        sb.AppendLine("  RegUbr = [string]$reg.UBR");
        sb.AppendLine("  RegDisplayVersion = [string]$reg.DisplayVersion");
        sb.AppendLine("  RegProductName = [string]$reg.ProductName");
        sb.AppendLine("  RegReleaseId = [string]$reg.ReleaseId");
        sb.AppendLine("  RegEditionId = [string]$reg.EditionID");
        sb.AppendLine("  DeviceFamily = $devFamily");
        sb.AppendLine("}");
        sb.AppendLine($"$data | ConvertTo-Json -Depth 4 | Set-Content -Path '{escapedOutput}' -Encoding UTF8");
        return sb.ToString();
    }

    private List<ProbeCheckItem> EvaluatePayload(SpoofProfile profile, ProbePayload payload)
    {
        var checks = new List<ProbeCheckItem>();
        var flags = profile.Flags;

        var expectedOs = $"{profile.Major}.{profile.Minor}.{profile.Build}";
        var actualOs = $"{payload.OsMajor}.{payload.OsMinor}.{payload.OsBuild}";
        var pebEnabled = flags.HasFlag(SpoofLayerFlags.SpoofPeb);
        checks.Add(new ProbeCheckItem(
            _localization.GetString("Verify_Layer_OsVersion"),
            expectedOs,
            actualOs,
            string.Equals(expectedOs, actualOs, StringComparison.OrdinalIgnoreCase),
            !pebEnabled));

        var expectedNtos = $"{profile.Major}.{profile.Minor}.{profile.Build}.{profile.Revision}";
        var actualNtos = $"{payload.NtosMajor}.{payload.NtosMinor}.{payload.NtosBuild}.{payload.NtosPrivate}";
        var filesEnabled = flags.HasFlag(SpoofLayerFlags.SpoofSystemFiles);
        var ntosMatch = string.Equals(expectedNtos, actualNtos, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrWhiteSpace(payload.NtosFileVersion) &&
                         payload.NtosFileVersion.StartsWith(expectedNtos, StringComparison.OrdinalIgnoreCase));
        checks.Add(new ProbeCheckItem(
            _localization.GetString("Verify_Layer_Ntoskrnl"),
            expectedNtos,
            string.IsNullOrWhiteSpace(payload.NtosFileVersion) ? actualNtos : payload.NtosFileVersion,
            ntosMatch,
            !filesEnabled));

        var regEnabled = flags.HasFlag(SpoofLayerFlags.SpoofRegistry);
        var expectedBuild = profile.Build.ToString();
        checks.Add(new ProbeCheckItem(
            _localization.GetString("Verify_Layer_RegBuild"),
            expectedBuild,
            payload.RegCurrentBuild ?? string.Empty,
            string.Equals(expectedBuild, payload.RegCurrentBuild?.Trim(), StringComparison.OrdinalIgnoreCase),
            !regEnabled));

        var expectedUbr = profile.Revision.ToString();
        checks.Add(new ProbeCheckItem(
            _localization.GetString("Verify_Layer_RegUbr"),
            expectedUbr,
            payload.RegUbr ?? string.Empty,
            string.Equals(expectedUbr, payload.RegUbr?.Trim(), StringComparison.OrdinalIgnoreCase),
            !regEnabled));

        if (!string.IsNullOrWhiteSpace(profile.DisplayVersion))
        {
            checks.Add(new ProbeCheckItem(
                _localization.GetString("Verify_Layer_RegDisplayVersion"),
                profile.DisplayVersion,
                payload.RegDisplayVersion ?? string.Empty,
                string.Equals(profile.DisplayVersion, payload.RegDisplayVersion?.Trim(), StringComparison.OrdinalIgnoreCase),
                !regEnabled));
        }

        if (!string.IsNullOrWhiteSpace(profile.ProductName))
        {
            checks.Add(new ProbeCheckItem(
                _localization.GetString("Verify_Layer_RegProductName"),
                profile.ProductName,
                payload.RegProductName ?? string.Empty,
                string.Equals(profile.ProductName, payload.RegProductName?.Trim(), StringComparison.OrdinalIgnoreCase),
                !regEnabled));
        }

        var brandingEnabled = flags.HasFlag(SpoofLayerFlags.SpoofBranding) && profile.DeviceFamily > 0;
        checks.Add(new ProbeCheckItem(
            _localization.GetString("Verify_Layer_DeviceFamily"),
            profile.DeviceFamily.ToString(),
            payload.DeviceFamily >= 0 ? payload.DeviceFamily.ToString() : "N/A",
            payload.DeviceFamily == (int)profile.DeviceFamily,
            !brandingEnabled));

        return checks;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    private sealed class ProbePayload
    {
        public int OsMajor { get; set; }
        public int OsMinor { get; set; }
        public int OsBuild { get; set; }
        public int OsRevision { get; set; }
        public string? NtosFileVersion { get; set; }
        public int NtosMajor { get; set; }
        public int NtosMinor { get; set; }
        public int NtosBuild { get; set; }
        public int NtosPrivate { get; set; }
        public string? RegCurrentBuild { get; set; }
        public string? RegUbr { get; set; }
        public string? RegDisplayVersion { get; set; }
        public string? RegProductName { get; set; }
        public string? RegReleaseId { get; set; }
        public string? RegEditionId { get; set; }
        public int DeviceFamily { get; set; }
    }
}
