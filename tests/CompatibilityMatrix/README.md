# Windows compatibility matrix

The probe records Windows version readings from a test program built for x86 and x64. Each architecture is built with a legacy manifest and with a manifest that declares Windows 10 and Windows 11 compatibility. The report records the real host version alongside values the probe sees.

Build VersionSpoof in Release and run from the repository root in PowerShell.

```powershell
./tests/CompatibilityMatrix/Run-Matrix.ps1
```

The default run measures both the Windows 11 25H2 and Windows 7 SP1 profiles on the test binaries it just built. It runs each probe directly under the profile and from a profiled Command Prompt session. The JSON contains the outside baseline, requested version, observed version, and comparison status for each reading. Each `Session` entry reports the shell launch separately from the child process readings. Use `-BaselineOnly` for an unmodified run or `-VersionSpoofPath` to select a different local Release build.

The script requires the .NET 10 SDK and access to its runtime packs for both architectures. It writes `report.json` under a new run directory in `dist/compatibility-matrix`. Use `-OutputRoot` to choose a different location and `-DotnetPath` to select the SDK. A nonzero exit code indicates a build failure, missing measurement, or a session profile mismatch.

Run the same command inside each Windows VM that supports the .NET 10 runtime and compare the reports. Each report describes the machine where it was recorded. The script targets only its own probe binaries.
