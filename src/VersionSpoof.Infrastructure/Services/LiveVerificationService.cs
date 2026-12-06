using System.Globalization;
using System.Text;
using System.Text.Json;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Infrastructure.Services;

public sealed class LiveVerificationService(
    ISpoofLauncher launcher,
    ILocalizationService localization,
    IProbePayloadEvaluator payloadEvaluator) : IVerificationService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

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

            var launchResult = launcher.Launch(probeProfile);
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
                    ErrorMessage = localization.Format("Verify_OutputMissing", launchResult.ProcessExitCode)
                };
            }

            var rawJson = File.ReadAllText(outputPath, Encoding.UTF8);
            var payload = JsonSerializer.Deserialize<ProbePayload>(rawJson, JsonOptions);
            if (payload is null)
            {
                return new ProbeReport
                {
                    Success = false,
                    ErrorMessage = localization.GetString("Verify_ParseFailed"),
                    RawOutput = rawJson
                };
            }

            var checks = payloadEvaluator.Evaluate(profile, payload);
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
        var escapedOutput = outputPath.Replace("'", "''", StringComparison.Ordinal);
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
        sb.AppendLine(CultureInfo.InvariantCulture, $"$data | ConvertTo-Json -Depth 4 | Set-Content -Path '{escapedOutput}' -Encoding UTF8");
        return sb.ToString();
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
}
