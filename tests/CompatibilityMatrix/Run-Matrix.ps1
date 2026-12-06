param(
    [string]$OutputRoot = (Join-Path $PSScriptRoot '../../dist/compatibility-matrix'),
    [string]$DotnetPath = $(if ($env:DOTNET_ROOT) { Join-Path $env:DOTNET_ROOT 'dotnet.exe' } else { 'dotnet' }),
    [string]$VersionSpoofPath = (Join-Path $PSScriptRoot '../../src/VersionSpoof.App/bin/Release/net10.0-windows/VersionSpoof.exe'),
    [switch]$BaselineOnly
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'CompatibilityProbe.csproj'
$profiles = [ordered]@{
    win11_25h2 = '10.0.26200'
    win7_sp1 = '6.1.7601'
}
if (-not $BaselineOnly) {
    $VersionSpoofPath = (Resolve-Path -LiteralPath $VersionSpoofPath).Path
}

function Compare-Reading($baseline, $observed, [string]$expected) {
    $normalVersion = $baseline -as [version]
    $observedVersion = $observed -as [version]
    $status = if ($null -eq $observedVersion -or $observedVersion.Build -lt 0) {
        'notMeasured'
    }
    elseif ($observedVersion.ToString(3) -ne $expected) {
        'mismatch'
    }
    elseif ($null -ne $normalVersion -and $normalVersion.Build -ge 0 -and $normalVersion.ToString(3) -eq $expected) {
        'alreadyMatched'
    }
    else {
        'verified'
    }

    [pscustomobject]@{ Baseline = $baseline; Expected = $expected; Observed = $observed; Result = $status }
}

$runPath = Join-Path ([IO.Path]::GetFullPath($OutputRoot)) ("run-" + [guid]::NewGuid().ToString('N'))
$null = New-Item -Path $runPath -ItemType Directory

$sessionHarness = $null
$results = foreach ($architecture in 'x64', 'x86') {
    foreach ($manifest in 'Modern', 'Legacy') {
        $scenario = "$architecture-$($manifest.ToLowerInvariant())"
        $scenarioPath = Join-Path $runPath $scenario
        $binaryPath = Join-Path $scenarioPath 'application'
        $artifactsPath = Join-Path $scenarioPath 'build'
        $null = New-Item -Path $scenarioPath -ItemType Directory
        $log = @(& $DotnetPath publish $project -c Release -r "win-$architecture" --self-contained true --artifacts-path $artifactsPath -o $binaryPath "-p:ProbeManifest=$manifest.manifest" --nologo)
        $buildExitCode = $LASTEXITCODE
        $log | Set-Content -LiteralPath (Join-Path $scenarioPath 'build.log') -Encoding UTF8
        if ($buildExitCode -ne 0) {
            [pscustomobject]@{ Scenario = $scenario; Outcome = 'buildFailed'; ExitCode = $buildExitCode }
            continue
        }

        $executable = Join-Path $binaryPath 'CompatibilityProbe.exe'
        if ($architecture -eq 'x64' -and $null -eq $sessionHarness) {
            $sessionHarness = $executable
        }
        try {
            $raw = & $executable
            $exitCode = $LASTEXITCODE
            $measurement = $raw | ConvertFrom-Json
        }
        catch {
            [pscustomobject]@{ Scenario = $scenario; Outcome = 'notMeasured'; Error = $_.Exception.Message }
            continue
        }
        $matched = $exitCode -eq 0 -and $measurement.ProcessArchitecture -ieq $architecture
        $profileResults = if ($matched -and -not $BaselineOnly) {
            foreach ($profile in $profiles.Keys) {
                $measurementPath = Join-Path $scenarioPath "$profile.json"
                $profileLog = Join-Path $scenarioPath "$profile.log"
                $launcherArguments = @('--lang', 'en', '--preset', $profile, '--no-children', '--wait', '--',
                    ('"{0}"' -f $executable), ('"{0}"' -f $measurementPath))
                $launcher = Start-Process -FilePath $VersionSpoofPath -ArgumentList $launcherArguments -PassThru -Wait `
                    -WindowStyle Hidden -RedirectStandardOutput $profileLog -RedirectStandardError (Join-Path $scenarioPath "$profile.error.log")
                $profileExitCode = $launcher.ExitCode
                $profileMeasurement = $null
                if ($profileExitCode -eq 0 -and (Test-Path -LiteralPath $measurementPath -PathType Leaf)) {
                    try {
                        $profileMeasurement = Get-Content -LiteralPath $measurementPath -Raw | ConvertFrom-Json
                    }
                    catch {
                        $profileMeasurement = $null
                    }
                }

                $profileResult = [ordered]@{
                    Profile = $profile
                    Outcome = if ($profileMeasurement.ProcessArchitecture -ieq $architecture) { 'measured' } else { 'notMeasured' }
                    ExitCode = $profileExitCode
                    Log = "$scenario/$profile.log"
                    Win32 = Compare-Reading $measurement.Win32ReportedVersion $profileMeasurement.Win32ReportedVersion $profiles[$profile]
                    Managed = Compare-Reading $measurement.ManagedVersion $profileMeasurement.ManagedVersion $profiles[$profile]
                }
                $sessionLaunch = $null
                $sessionMeasurement = $null
                $sessionMeasurementPath = Join-Path $scenarioPath "$profile.session.json"
                try {
                    if ($null -ne $sessionHarness) {
                        $sessionLaunch = & $sessionHarness --session-check (Split-Path -Parent $VersionSpoofPath) $scenarioPath $profile | ConvertFrom-Json
                    }
                    if (Test-Path -LiteralPath $sessionMeasurementPath -PathType Leaf) {
                        $sessionMeasurement = Get-Content -LiteralPath $sessionMeasurementPath -Raw | ConvertFrom-Json
                    }
                }
                catch {
                    Write-Warning $_.Exception.Message
                }
                $profileResult.Session = [pscustomobject]@{
                    Shell = $sessionLaunch
                    Outcome = if ($sessionMeasurement.ProcessArchitecture -ieq $architecture) { 'measured' } else { 'notMeasured' }
                    Win32 = Compare-Reading $measurement.Win32ReportedVersion $sessionMeasurement.Win32ReportedVersion $profiles[$profile]
                    Managed = Compare-Reading $measurement.ManagedVersion $sessionMeasurement.ManagedVersion $profiles[$profile]
                }
                [pscustomobject]$profileResult
            }
        }

        [pscustomobject]@{
            Scenario = $scenario
            Outcome = if ($matched) { 'measured' } else { 'notMeasured' }
            ExitCode = $exitCode
            Measurement = $measurement
            Profiles = @($profileResults | Where-Object { $null -ne $_ })
        }
    }
}

$reportPath = Join-Path $runPath 'report.json'
$report = [pscustomobject]@{
    SchemaVersion = 3
    CapturedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
    HostVersion = (Get-CimInstance Win32_OperatingSystem).Version
    Scenarios = @($results)
}
[IO.File]::WriteAllText($reportPath, ($report | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
Write-Output $reportPath
if ($results.Outcome -contains 'buildFailed' -or $results.Outcome -contains 'notMeasured' -or
    ($results.Profiles.Outcome -contains 'notMeasured')) { exit 1 }
$failedSessions = $results.Profiles.Session | Where-Object {
    $_.Outcome -ne 'measured' -or -not $_.Shell.Success -or $_.Shell.ProcessExitCode -ne 0 -or
    $_.Win32.Result -notin 'verified', 'alreadyMatched' -or $_.Managed.Result -notin 'verified', 'alreadyMatched'
}
if ($failedSessions) { exit 1 }
