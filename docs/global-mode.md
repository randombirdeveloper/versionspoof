# Computer-wide mode

## Installation and elevation

Build the native binaries with `native/build_native.ps1`. Building or publishing the desktop application also produces a self-contained service bundle in its `ServicePayload` directory. Keep this directory beside the executable. Enabling global mode automatically installs a missing service under `%ProgramFiles%/VersionSpoof/Service`, starts a stopped service, and sends the requested policy. Windows requests administrator approval when the desktop application is not elevated. Cancelling approval leaves global mode unchanged. Read and disable requests do not install a missing service.

The desktop application relays global requests through a short-lived elevated instance, so the current window and edited profile remain open. Status and disable requests also need administrator access to the service; an unelevated application may request approval again. Launching the app as administrator avoids these repeated prompts. Installation uses packaged binaries and does not require an SDK or PowerShell publishing on the user's computer. The older `native/Install-GlobalService.ps1` remains available for manual developer installation. Actual UAC and service installation must be validated in a Windows administrator session.

Activation also checks the packaged service files against the installed files using SHA-256. If an update is needed, it stops the previous service, copies the package into a new protected version directory, updates the service path and restarts it. Old directories are retained because running applications can still hold their DLLs. The policy is submitted after setup completes.

## Pre-execution global architecture

Computer-wide mode uses a layered zero-delay pre-execution architecture so eligible desktop applications observe the spoofed OS identity before their entry point executes:

1. **Shared memory policy (`Global\VersionSpoofPolicy_v1`)**: When global mode is enabled, the service publishes the active policy—version fields, spoofing layer flags, session scope, exclusion rules, and policy generation—into the `Global\VersionSpoofPolicy_v1` shared memory section. Target processes and launcher hooks map this section read-only for immediate policy evaluation without per-launch IPC round-trips. When global mode is disabled, the policy is deactivated immediately.
2. **`MonitorChildrenOnly` launcher hooks (`CreateProcessInternalW`)**: The service attaches lightweight `MonitorChildrenOnly` hooks to interactive desktop launchers such as `explorer.exe` and terminals (`cmd.exe`, `powershell.exe`, `pwsh.exe`, `WindowsTerminal.exe`, and similar shells). These hooks do not alter the launcher's own reported OS version. Instead, they intercept `CreateProcessInternalW`, create eligible child processes suspended, apply the active profile before the main thread runs, and resume execution (`PreStart` capture mode).
3. **Child process propagation**: Spoofed applications retain `PropagateToChildren` (both when intercepted by launchers and when started via **Choose app and launch with global mode**). Multi-process application trees—such as Unity Hub launching Unity Editor or Electron/browser helper processes—propagate pre-start spoofing to spawned children automatically.
4. **Warm x64/x86 injector workers and broker pipe (`VersionSpoof.Broker.v1`)**: The service maintains persistent warm x64 and x86 injector workers to eliminate per-launch helper startup latency. When a hooked launcher or process needs cross-architecture or elevated pre-start injection, it delegates to the service over the local `VersionSpoof.Broker.v1` named pipe, which dispatches directly to the matching warm worker.
5. **Real-time ETW monitor (`Microsoft-Windows-Kernel-Process`)**: In parallel with launcher hooks, the service subscribes to real-time process start events from the `Microsoft-Windows-Kernel-Process` ETW provider. Processes launched outside hooked launchers are captured immediately on the `EtwFallback` path, backed by periodic reconciliation and lease renewal (and optional `ExistingScan` for already running apps when explicitly enabled).
6. **Optional IFEO pre-start targets (`--global-ifeo`)**: Applications started through Start Menu AppModel activation, UAC elevation (`Appinfo`), scheduled tasks, or other non-hookable launchers can be registered by executable filename (for example `Unity Hub.exe`). The service configures temporary Image File Execution Options (IFEO) debugger entries pointing to its installed helper so Windows launches those executables through pre-start interception (`IfeoPreStart`). All IFEO entries created by the service are cleaned up automatically when global mode is disabled or when the service stops.

## Desktop UI and CLI usage

Choose **Computer-wide**, select a profile, and enable the mode. The default scope is the current user session and applications started after activation. Enable **Also apply to running apps** or **All user sessions** explicitly to expand that scope.

- **Excluded full file paths**: Full executable paths, one per line, that must never be spoofed.
- **IFEO pre-start targets**: Optional executable filenames (one per line, such as `Unity Hub.exe`) that require guaranteed pre-start interception even when started from the Start Menu or via UAC elevation.
- **Refresh status**: Displays active/error/unsupported process counts, live engine telemetry (Shared Policy, ETW monitor, x64/x86 warm workers, active launcher hooks, registered IFEO targets), and per-process status with capture mode (`PreStart`, `Launcher`, `ETW`, `Existing`, `IFEO pre-start`) in diagnostics.
- **Choose app and launch with global mode**: Optional direct launch helper that enables the active global policy, launches the chosen executable suspended with the profile and child propagation enabled, and resumes its main thread. Excluded applications are rejected before activation.

CLI examples, from an administrator terminal:

```powershell
VersionSpoof.exe --preset win11_25h2 --global
VersionSpoof.exe --preset win7_sp1 --global --global-existing --global-all-sessions --global-exclude 'C:\Tools\Excluded.exe'
VersionSpoof.exe --preset win11_25h2 --global --global-ifeo 'Unity Hub.exe' --global-ifeo 'Unity.exe'
VersionSpoof.exe --global-status
VersionSpoof.exe --global-stop
```

Enabling or disabling updates the service policy immediately and reconciles state asynchronously. Closing the desktop window leaves the service running. Global mode starts disabled whenever the service boots; activation is not persisted across service restarts.

## Fail-open guarantees

Pre-execution interception is engineered to fail open at every stage so applications are never deadlocked or blocked from starting:

- If the shared memory policy is inactive, stale, or unreadable, launcher hooks immediately pass `CreateProcessInternalW` through unmodified.
- If the `VersionSpoof.Broker.v1` pipe is busy, unavailable, or times out, or if a warm worker cannot inject (for example due to DLL signature or dynamic code policies), the suspended child process is resumed unmodified.
- If an IFEO target is launched while global mode is disabled or the service is unreachable, the IFEO helper launches the original executable normally without spoofing and removes stale registrations on service shutdown.
- Excluded executables, Windows-directory binaries, and unsupported architectures bypass injection without blocking process startup.

## Security boundaries and limitations

- **Control pipe**: The service's administrative control pipe accepts only `LocalSystem` and `BuiltinAdministrators`, explicitly denies `Network` logons, limits request size, and enforces a read deadline. Clients submit profiles, exclusions, and IFEO filenames; helper and DLL paths come exclusively from the administrator-protected service installation directory.
- **Shared memory policy (`Global\VersionSpoofPolicy_v1`)**: Writable only by `LocalSystem` (the service) and mapped read-only by interactive processes.
- **Broker pipe (`VersionSpoof.Broker.v1`)**: Denies `Network` logons, validates caller and target process eligibility against the active service policy, and rejects Session 0, Windows-directory, excluded, VersionSpoof-owned, or protected processes.
- **IFEO input validation**: Only bare executable filenames (no directory separators, traversal segments, or protected Windows system binaries) are accepted for IFEO registration.
- **Platform boundaries**: Only supported x86/x64 desktop applications in interactive sessions are considered. Session 0, Windows-directory applications, VersionSpoof itself, its installation directory, and configured exclusions are skipped. Protected processes (PPL) and restrictive DLL signature or dynamic-code policies may reject injection and are classified as unsupported. ARM64 is unsupported. System files and OS version registry keys on disk are not modified (only temporary IFEO debugger values for explicitly requested targets are written and removed on disable/stop). WMI providers, kernel queries, and other out-of-process sources can still return the real operating-system version.

## Lifecycle, leases, and removal

The native protocol supports apply, query, and deactivate. Apply/query compare an actual in-process `RtlGetVersion` reading with the selected profile. Changing layer flags after initial setup requires restarting the target; version values can be updated in place. Published version strings have immutable storage for up to 128 distinct version values per target lifetime; exhaustion is reported as an error.

Service-managed profiles expire after approximately 30 seconds without renewal, plus timer scheduling delay. The service renews active processes on reconciliation passes with a nominal 10-second interval. Failed renewals do not extend the displayed lease; expired entries are no longer counted as active. A deactivated profile leaves its DLL resident, and values cached by a target before deactivation cannot be retroactively undone.

Graceful service stop cleans up IFEO entries, deactivates the shared memory policy, stops warm workers and ETW monitoring, and attempts process deactivation. For removal, disable global mode, inspect remaining process errors, and run `native/Uninstall-GlobalService.ps1` as administrator. Installed files are retained, and the installer refuses to overwrite an existing service installation.

Validation: `tests/CompatibilityMatrix/Run-NativeControl.ps1` exercises profile application to an already running process using the external helper, updates, status, deactivation, and invalid requests for both architectures. Service installation, machine-wide activation, UAC elevation, IFEO cleanup, and multi-user behavior require validation in a dedicated Windows administrator session.
