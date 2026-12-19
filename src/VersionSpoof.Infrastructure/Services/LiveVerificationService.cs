using System.Diagnostics;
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
        return Task.Run(() => ExecuteProbeAsync(profile, cancellationToken), cancellationToken);
    }

    private async Task<ProbeReport> ExecuteProbeAsync(SpoofProfile profile, CancellationToken cancellationToken)
    {
        var token = Guid.NewGuid().ToString("N");
        var tempDir = Path.GetTempPath();
        var scriptPath = Path.Combine(tempDir, $"vs_probe_{token}.ps1");
        var outputPath = Path.Combine(tempDir, $"vs_probe_{token}.json");
        var baselinePath = Path.Combine(tempDir, $"vs_probe_{token}_baseline.json");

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

            var (baselinePayload, baselineError) = await ReadBaselineAsync(psPath, baselinePath, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            var probeProfile = profile.Clone();
            probeProfile.TargetScope = TargetScope.SpecificApplication;
            probeProfile.TargetPath = psPath;
            probeProfile.Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{scriptPath}\"";
            probeProfile.WorkingDirectory = tempDir;
            probeProfile.WaitForExit = false;

            var launchResult = launcher.Launch(probeProfile);
            if (!launchResult.Success)
            {
                return new ProbeReport
                {
                    Success = false,
                    ErrorMessage = launchResult.ErrorMessage
                };
            }

            var exitCode = launchResult.ProcessExitCode;
            if (launchResult.ProcessId > 0)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                try
                {
                    using var process = Process.GetProcessById((int)launchResult.ProcessId);
                    try
                    {
                        await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        if (!process.HasExited)
                        {
                            process.Kill(entireProcessTree: true);
                            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                        }

                        throw;
                    }

                    exitCode = process.ExitCode;
                }
                catch (ArgumentException)
                {
                }
                catch (InvalidOperationException)
                {
                }
            }

            if (!File.Exists(outputPath))
            {
                return new ProbeReport
                {
                    Success = false,
                    ErrorMessage = localization.Format("Verify_OutputMissing", exitCode)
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
            if (baselinePayload is not null)
            {
                var baselineChecks = payloadEvaluator.Evaluate(profile, baselinePayload);
                var baselineByLayer = new Dictionary<string, ProbeCheckItem>(StringComparer.Ordinal);
                foreach (var baseline in baselineChecks)
                {
                    baselineByLayer.TryAdd(baseline.LayerName, baseline);
                }

                checks = checks.Select((check, index) =>
                {
                    if (baselineByLayer.TryGetValue(check.LayerName, out var baseline))
                    {
                        return check with { BaselineValue = baseline.Unavailable ? null : baseline.ActualValue };
                    }

                    if (index < baselineChecks.Count)
                    {
                        var fallback = baselineChecks[index];
                        return check with { BaselineValue = fallback.Unavailable ? null : fallback.ActualValue };
                    }

                    return check;
                }).ToArray();
            }

            var allPassed = checks.Any(c => c.Passed && !c.Skipped && !c.Unavailable) &&
                checks.All(c => c.Skipped || c.Passed && !c.Unavailable);

            return new ProbeReport
            {
                Success = allPassed,
                BaselineError = baselineError,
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
            TryDelete(baselinePath);
        }
    }

    private async Task<(ProbePayload? Payload, string Error)> ReadBaselineAsync(
        string executable, string outputPath, CancellationToken cancellationToken)
    {
        if (!Path.IsPathFullyQualified(executable))
        {
            return (null, localization.GetString("Verify_BaselineUnavailable"));
        }

        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command", BuildProbeScript(outputPath) })
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return (null, localization.GetString("Verify_BaselineUnavailable"));
            }

            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                }

                throw;
            }

            if (process.ExitCode == 0 && File.Exists(outputPath))
            {
                var json = await File.ReadAllTextAsync(outputPath, cancellationToken).ConfigureAwait(false);
                var payload = JsonSerializer.Deserialize<ProbePayload>(json, JsonOptions);
                if (payload is not null)
                {
                    return (payload, string.Empty);
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or UnauthorizedAccessException
            or System.ComponentModel.Win32Exception or InvalidOperationException or JsonException)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        return (null, localization.GetString("Verify_BaselineUnavailable"));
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
        sb.AppendLine("$wmiVersion = ''");
        sb.AppendLine("$wmiCaption = ''");
        sb.AppendLine("try {");
        sb.AppendLine("  $wmi = Get-WmiObject Win32_OperatingSystem");
        sb.AppendLine("  if ($null -ne $wmi) {");
        sb.AppendLine("    $wmiVersion = [string]$wmi.Version");
        sb.AppendLine("    $wmiCaption = [string]$wmi.Caption");
        sb.AppendLine("  }");
        sb.AppendLine("} catch {}");
        sb.AppendLine("$cmdVer = ''");
        sb.AppendLine("try {");
        sb.AppendLine("  $cmdVer = (& cmd.exe /c ver | Out-String).Trim()");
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
        sb.AppendLine("  WmiVersion = $wmiVersion");
        sb.AppendLine("  WmiCaption = $wmiCaption");
        sb.AppendLine("  ChildCmdVer = $cmdVer");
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
