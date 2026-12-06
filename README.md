<div align="center">
  <img src="docs/versionspoof-icon.png" alt="VersionSpoof" width="72" height="72" />
  <h1>VersionSpoof</h1>
  <p>
    <strong>Windows version virtualization for x86 &amp; x64 processes — per app, per session, or computer-wide.</strong><br />
    <sub>Shipped as a true single-file executable. Zero system file edits. Zero disk registry changes.</sub>
  </p>

  <br />

  <p align="center">
    <a href="#architecture"><img src="https://img.shields.io/badge/.NET_10-0F172A?style=for-the-badge&logo=dotnet&logoColor=818CF8" alt=".NET 10" height="24" /></a>&nbsp;<a href="#capabilities"><img src="https://img.shields.io/badge/WPF-0F172A?style=for-the-badge&logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAxNiAxNiIgZmlsbD0iIzM4QkRGOCI%2BPHBhdGggZD0iTTAgMGg3LjV2Ny41SDB6bTguNSAwSDE2djcuNUg4LjV6TTAgOC41aDcuNVYxNkgwem04LjUgMEgxNlYxNkg4LjV6Ii8%2BPC9zdmc%2B" alt="WPF" height="24" /></a>&nbsp;<a href="#architecture"><img src="https://img.shields.io/badge/C%2B%2B23-0F172A?style=for-the-badge&logo=cplusplus&logoColor=60A5FA" alt="C++23" height="24" /></a>&nbsp;<a href="#capabilities"><img src="https://img.shields.io/badge/x86_%7C_x64-0F172A?style=for-the-badge&logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjMkRENEJGIiBzdHJva2Utd2lkdGg9IjIuMiIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIj48cmVjdCB4PSI0IiB5PSI0IiB3aWR0aD0iMTYiIGhlaWdodD0iMTYiIHJ4PSIyIi8%2BPHJlY3QgeD0iOSIgeT0iOSIgd2lkdGg9IjYiIGhlaWdodD0iNiIvPjxwYXRoIGQ9Ik05IDF2M00xNSAxdjNNOSAyMHYzTTE1IDIwdjNNMjAgOWgzTTIwIDE0aDNNMSA5aDNNMSAxNGgzIi8%2BPC9zdmc%2B" alt="x86 and x64" height="24" /></a>&nbsp;<a href="#single-exe-builds"><img src="https://img.shields.io/badge/Single_EXE-0F172A?style=for-the-badge&logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjQTc4QkZBIiBzdHJva2Utd2lkdGg9IjIuMiIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIj48cGF0aCBkPSJNMjEgOGEyIDIgMCAwIDAtMS0xLjczbC03LTRhMiAyIDAgMCAwLTIgMGwtNyA0QTIgMiAwIDAgMCAzIDh2OGEyIDIgMCAwIDAgMSAxLjczbDcgNGEyIDIgMCAwIDAgMiAwbDctNEEyIDIgMCAwIDAgMjEgMTZaIi8%2BPHBhdGggZD0ibTMuMyA3IDguNyA1IDguNy01TTEyIDIyVjEyIi8%2BPC9zdmc%2B" alt="Single EXE" height="24" /></a>&nbsp;<a href="#license"><img src="https://img.shields.io/badge/MIT_License-0F172A?style=for-the-badge&logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjMzREMzk5IiBzdHJva2Utd2lkdGg9IjIuMiIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIj48cGF0aCBkPSJNMTIgMjJzOC00IDgtMTBWNWwtOC0zLTggM3Y3YzAgNiA4IDEwIDggMTB6Ii8%2BPHBhdGggZD0ibTkgMTIgMiAyIDQtNCIvPjwvc3ZnPg%3D%3D" alt="MIT License" height="24" /></a>
  </p>

  <br />

  <p>
    <sub>
      <a href="#operating-modes">Modes</a> &nbsp;·&nbsp;
      <a href="#capabilities">Capabilities</a> &nbsp;·&nbsp;
      <a href="#how-global-mode-works">How It Works</a> &nbsp;·&nbsp;
      <a href="#preview">Preview</a> &nbsp;·&nbsp;
      <a href="#single-exe-builds">Single-EXE</a> &nbsp;·&nbsp;
      <a href="#architecture">Architecture</a> &nbsp;·&nbsp;
      <a href="#cli-and-development">CLI &amp; Dev</a> &nbsp;·&nbsp;
      <a href="#license">License</a>
    </sub>
  </p>
</div>

<br />

<p align="center">
  <img src="docs/screenshots/overview.png" alt="VersionSpoof main workspace" width="96%" />
</p>

> [!NOTE]
> **Non-destructive by design:** VersionSpoof virtualizes OS version reporting strictly inside user-mode target processes. It never patches system binaries on disk or edits Windows `CurrentVersion` registry keys. When you need true kernel-mode syscall differences from another Windows release, use a virtual machine.

---

## Operating Modes

Choose the exact isolation boundary you need — from a single shell window up to zero-race computer-wide interception.

| Mode | Scope | Admin Required | Reboot Persistence | Best For |
| --- | --- | --- | --- | --- |
| **Command Prompt Session** | One spoofed `cmd.exe` window and every compatible child process launched from it | No | No | Testing installers, build scripts, `ver`, `systeminfo`, PowerShell, and CLI tools |
| **Specific Application** | One chosen `.exe` (or `.lnk` shortcut via Explorer right-click menu) and its children | No | No | Running a single app, game launcher, or legacy tool with a custom Windows build |
| **Computer-Wide Global Mode** | All compatible x86/x64 processes started in the active user session (or all sessions), with optional per-app rules | Yes (one-time UAC for `LocalSystem` Service) | Optional (`--global-persist`) | Multi-process apps, background updaters, UAC installers, and per-app compatibility rules |

---

## Capabilities

<table>
  <tr>
    <td width="50%" valign="top">
      <h3>Pre-Execution Global Mode</h3>
      <p>
        A hardened <code>LocalSystem</code> Windows Service captures newly created processes <strong>before their entry point executes</strong> — eliminating startup race conditions where apps cache the Windows version on launch.
      </p>
      <ul>
        <li>Lightweight <code>MonitorChildrenOnly</code> shell hooks on <code>explorer.exe</code>, <code>WindowsTerminal.exe</code>, <code>conhost.exe</code>, and <code>OpenConsole.exe</code> (shells themselves remain unspoofed)</li>
        <li>Lock-free shared-memory policy (v2, seqlock) supporting up to <strong>16 per-app profile rules</strong> and an optional <em>Only matching rules</em> mode</li>
        <li>Live captured process table with one-click <strong>Exclude</strong>, <strong>Add to IFEO</strong>, and <strong>Create Rule</strong> actions</li>
      </ul>
    </td>
    <td width="50%" valign="top">
      <h3>Full-Stack Version Virtualization</h3>
      <p>
        Consistent spoofing across kernel, registry, system file version blocks, network APIs, branding, WMI/CIM, and inherited child processes for both <strong>x86</strong> and <strong>x64</strong> targets.
      </p>
      <ul>
        <li><strong>22 built-in OS presets</strong> spanning Windows 7 SP1 through Windows 11 26H2 and Windows Server 2025</li>
        <li><strong>Live Verify</strong> executes an isolated probe comparing unmodified baseline, expected, and observed values across <strong>13 checks</strong></li>
        <li>Granular per-layer toggles (PEB/Kernel, System Files, Registry, Branding, Child Processes) plus JSON profile import &amp; export</li>
      </ul>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <h3>Desktop &amp; Shell Integration</h3>
      <p>
        Built for fast daily testing without polluting the operating system or requiring elevated rights for common actions.
      </p>
      <ul>
        <li><strong>Explorer context menu</strong> (<code>HKCU</code>, zero UAC) on both <code>.exe</code> executables and <code>.lnk</code> shortcuts with 16 quick presets</li>
        <li>Native Win32 <strong>System Tray</strong> icon with Start/Stop Global Mode, Refresh Status, Open, and Exit actions</li>
        <li><strong>Obsidian Carbon Dark</strong> &amp; <strong>Alabaster Frost Light</strong> themes with DWM titlebar sync and 5 full locales (EN, TR, DE, FR, ES)</li>
      </ul>
    </td>
    <td width="50%" valign="top">
      <h3>Single-EXE &amp; Clean Removal</h3>
      <p>
        Every managed assembly, embedded locale catalog, all 5 native C++23 binaries, and the single-file Windows Service ship inside one executable.
      </p>
      <ul>
        <li>Zero companion DLLs, <code>Locales/</code>, or <code>ServicePayload/</code> folders alongside <code>VersionSpoof.exe</code></li>
        <li>Automatic stale service directory cleanup &amp; fail-open policy lease expiration</li>
        <li><strong>Selectable System Cleanup</strong> tab with <em>Select All</em> to selectively remove the service, context menu, IFEO entries, auto-start policy, service files, or saved profiles</li>
      </ul>
    </td>
  </tr>
</table>

### Spoofing Surface

| Layer | Intercepted APIs &amp; Targets | Example Consumers |
| --- | --- | --- |
| **PEB &amp; Kernel** | `PEB` (`OSMajorVersion`, `OSMinorVersion`, `OSBuildNumber`, `OSCSDVersion`), `RtlGetVersion`, `GetVersion`, `GetVersionExA/W`, `RtlVerifyVersionInfo`, `VerifyVersionInfoA/W` | Native C/C++, .NET `Environment.OSVersion`, Go, Rust, Python, `cmd.exe /c ver` |
| **Network &amp; Branding** | `NetWkstaGetInfo`, `NetServerGetInfo`, `winbrand.dll` (`BrandingFormatString`), `RtlGetDeviceFamilyInfoEnum` | `winver.exe`, UWP/WinRT device-family checks, enterprise inventory tools |
| **Registry** | `NtQueryValueKey` / `RegQueryValueEx` virtualized for `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion` (`CurrentBuild`, `CurrentBuildNumber`, `UBR`, `DisplayVersion`, `ReleaseId`, `ProductName`, `EditionID`, `CurrentMajorVersionNumber`, `CurrentMinorVersionNumber`) | Electron, Chromium, installers, PowerShell registry scripts |
| **System Files** | `GetFileVersionInfo*` / `VerQueryValue*` for `ntoskrnl.exe`, `kernel32.dll`, `kernelbase.dll`, `ntdll.dll`, plus configurable extra system files | Anti-version-lie checks inspecting `kernel32.dll` / `ntoskrnl.exe` `VS_FIXEDFILEINFO` |
| **WMI / CIM** | Dynamic `LoadLibraryExW` hook on `fastprox.dll` (`CWbemObject::Get` &amp; `Next`) targeting `Win32_OperatingSystem` (`Version`, `BuildNumber`, `Caption`, `CSVersion`) | `systeminfo.exe`, `wmic os`, `Get-WmiObject`, `Get-CimInstance` |
| **Child Processes** | `CreateProcessInternalW` + deferred `ntdll!NtResumeThread` injection | Spawned helpers, `cmd.exe /c ver`, PowerShell child invocations, multi-stage installers |

---

## How Global Mode Works

Computer-wide mode combines four coordinated mechanisms so processes are spoofed **before their first user instruction runs** while remaining completely fail-open:

```mermaid
sequenceDiagram
    participant Shell as Desktop Shell (explorer / Terminal)
    participant Broker as VersionSpoof.Service (Broker + ETW)
    participant Worker as Warm x64/x86 Injector Worker
    participant Target as Target Process (Suspended)

    Shell->>Target: CreateProcessInternalW (CREATE_SUSPENDED)
    Shell->>Broker: Named pipe request (PID, session, arch)
    Broker->>Broker: Resolve GlobalSharedPolicy v2 & Per-App Rules
    Broker->>Worker: Dispatch inject frame over LocalSystem pipe
    Worker->>Target: Inject VersionSpoofHook64/32.dll + apply config
    Worker-->>Broker: Ready
    Broker-->>Shell: Resume allowed
    Shell->>Target: NtResumeThread (entry point runs spoofed)
```

### Safety &amp; Stability Boundaries

- **Chromium &amp; Electron sandbox protection:** Deferred `NtResumeThread` injection combined with `AppContainer`, restricted token, low-integrity, `CIG` (Code Integrity Guard), and `ACG` (Arbitrary Code Guard) inspection automatically skips sandboxed renderer/network/GPU subprocesses so Google Chrome, Microsoft Edge, Discord, and VS Code never crash or hang.
- **System &amp; PPL isolation:** Protected processes (`PPL`), core OS daemons (`csrss`, `lsass`, `services`, `smss`, `dwm`, `MsMpEng`), and anti-cheat services are strictly excluded, while safe diagnostic CLI utilities (`cmd.exe`, `powershell.exe`, `pwsh.exe`, `systeminfo.exe`, `wmic.exe`, `winver.exe`, `reg.exe`, `msinfo32.exe`, `dxdiag.exe`) receive full spoofing.
- **Fail-open lease &amp; instant teardown:** The shared-memory section carries a rolling heartbeat timestamp (`Global\VersionSpoofPolicy_v1`). If the service stops or crashes, hooks immediately observe the expired lease and revert to pass-through native Windows behavior. Stopping Global Mode cleanly disables hooks and restores all temporary IFEO entries.

---

## Preview

<table>
  <tr>
    <td align="center" width="50%">
      <a href="docs/screenshots/global-mode.png"><img src="docs/screenshots/global-mode.png" alt="Computer-Wide Global Mode" width="100%" /></a><br />
      <strong>Computer-Wide Global Mode</strong><br />
      <sub>Start/Stop toggle, per-app rules, IFEO targets &amp; live captured process feed</sub>
    </td>
    <td align="center" width="50%">
      <a href="docs/screenshots/verification.png"><img src="docs/screenshots/verification.png" alt="Live Verification Results" width="100%" /></a><br />
      <strong>Live Verification (13 Checks)</strong><br />
      <sub>Baseline, expected &amp; observed values including WMI and child <code>cmd.exe /c ver</code></sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <a href="docs/screenshots/profiles.png"><img src="docs/screenshots/profiles.png" alt="Detailed Profile Editor" width="100%" /></a><br />
      <strong>Detailed Profile Editor</strong><br />
      <sub>Granular version fields, UBR, device family &amp; spoof layer toggles</sub>
    </td>
    <td align="center" width="50%">
      <a href="docs/screenshots/system-cleanup.png"><img src="docs/screenshots/system-cleanup.png" alt="System Integration and Selectable Cleanup" width="100%" /></a><br />
      <strong>System Integration &amp; Selectable Cleanup</strong><br />
      <sub>Tray minimize, Explorer context menu &amp; selective service/IFEO/file removal</sub>
    </td>
  </tr>
</table>

<details>
  <summary><strong>View Alabaster Frost Light Theme</strong></summary>
  <br />
  <p align="center">
    <a href="docs/screenshots/light.png"><img src="docs/screenshots/light.png" alt="Alabaster Frost Light Theme" width="82%" /></a>
  </p>
</details>

<details>
  <summary><strong>View All 22 Built-in OS Presets</strong></summary>
  <br />

| Preset ID | Display Name | Version (`Major.Minor.Build.UBR`) | Display / Release | Edition |
| --- | --- | --- | --- | --- |
| `win11_26h2` | Windows 11 26H2 | `10.0.26300.9457` | `26H2` / `2009` | `Professional` |
| `win11_26h1` | Windows 11 26H1 | `10.0.28000.2340` | `26H1` / `2009` | `Professional` |
| `win11_25h2` | Windows 11 25H2 | `10.0.26200.2894` | `25H2` / `2009` | `Professional` |
| `win11_24h2` | Windows 11 24H2 | `10.0.26100.2033` | `24H2` / `2009` | `Professional` |
| `win11_ltsc2024` | Windows 11 LTSC 2024 | `10.0.26100.2033` | `24H2` / `2009` | `EnterpriseS` |
| `win11_23h2` | Windows 11 23H2 | `10.0.22631.4317` | `23H2` / `2009` | `Professional` |
| `win11_22h2` | Windows 11 22H2 | `10.0.22621.4317` | `22H2` / `2009` | `Professional` |
| `win11_21h2` | Windows 11 21H2 | `10.0.22000.1100` | `21H2` / `2009` | `Professional` |
| `winserver_2025` | Windows Server 2025 | `10.0.26100.2033` | `24H2` / `2009` | `ServerStandard` |
| `winserver_2022` | Windows Server 2022 | `10.0.20348.1487` | `21H2` / `2009` | `ServerStandard` |
| `winserver_2019` | Windows Server 2019 | `10.0.17763.1971` | `—` / `1809` | `ServerStandard` |
| `winserver_2016` | Windows Server 2016 | `10.0.14393.3242` | `—` / `1607` | `ServerStandard` |
| `win10_22h2` | Windows 10 22H2 | `10.0.19045.5011` | `22H2` / `2009` | `Professional` |
| `win10_21h2` | Windows 10 21H2 | `10.0.19044.3086` | `21H2` / `2009` | `Professional` |
| `win10_ltsc2021` | Windows 10 LTSC 2021 | `10.0.19044.5011` | `21H2` / `2009` | `EnterpriseS` |
| `win10_21h1` | Windows 10 21H1 | `10.0.19043.2364` | `21H1` / `2009` | `Professional` |
| `win10_20h2` | Windows 10 20H2 | `10.0.19042.572` | `20H2` / `2009` | `Professional` |
| `win10_2004` | Windows 10 2004 | `10.0.19041.1415` | `—` / `2004` | `Professional` |
| `win10_1909` | Windows 10 1909 | `10.0.18363.2274` | `—` / `1909` | `Professional` |
| `win10_ltsc2019` | Windows 10 LTSC 2019 | `10.0.17763.1971` | `—` / `1809` | `EnterpriseS` |
| `win81` | Windows 8.1 Pro | `6.3.9600.20820` | `—` / `—` | `Professional` |
| `win7_sp1` | Windows 7 SP1 | `6.1.7601.24545` | `—` / `—` | `Ultimate` |

</details>

---

## Single-EXE Builds

Build both true single-file distributions cleanly in one command:

```powershell
powershell -ExecutionPolicy Bypass -File .\publish-single-exe.ps1
```

| Distribution | Output Path | Runtime Requirement | Size |
| --- | --- | --- | --- |
| **Framework-Dependent** | `dist\single-exe-net10\VersionSpoof.exe` | .NET 10 Desktop Runtime | `~5.4 MB` |
| **Standalone** | `dist\single-exe-standalone\VersionSpoof.exe` | None (any 64-bit Windows 10/11) | `~97.5 MB` |

**How single-EXE packaging works at runtime:**
1. All 5 localization JSON catalogs (`en`, `tr`, `de`, `fr`, `es`) are compiled directly as embedded assembly resources and read from memory.
2. The 5 native C++23 binaries (`VersionSpoofBridge64.dll`, `VersionSpoofHook64.dll`, `VersionSpoofHook32.dll`, `VersionSpoofHelper64.exe`, `VersionSpoofHelper32.exe`) are extracted once into `%LocalAppData%\VersionSpoof\Runtime\<sha256>\` with SHA-256 integrity checks and loaded via `NativeLibrary.SetDllImportResolver`.
3. When Computer-Wide Mode is started, the embedded single-file `VersionSpoof.Service.exe` and its native payload are staged to a temporary folder, installed into `%ProgramFiles%\VersionSpoof\Service\`, and the temporary stage is immediately removed.

---

## Architecture

```mermaid
flowchart LR
    UI["WPF / Tray / CLI"] --> App["VersionSpoof.App<br/>Single-file Host & UAC Relays"]
    App --> Core["VersionSpoof.Core<br/>Models, Presets & Evaluator"]
    App --> Infra["VersionSpoof.Infrastructure<br/>Embedded Runtime, Locales & Cleanup"]
    App -.->|"Named Pipe"| Svc["VersionSpoof.Service<br/>SharedPolicy v2, Workers, ETW & IFEO"]
    Svc --> Native["Native C++23 Binaries<br/>Hook64/32 · Helper64/32 · Bridge64"]
    Infra --> Native
```

<details>
  <summary><strong>Project Structure</strong></summary>

```text
VersionSpoofApp/
├── docs/
│   ├── global-mode.md             # Computer-wide pre-execution architecture guide
│   └── screenshots/               # English UI gallery (dark & light themes)
├── native/
│   ├── include/                   # C++23 hooks (OS, PEB, Registry, Files, WMI, Child, Policy)
│   ├── src/                       # HookDllMain, HelperMain, BridgeMain
│   ├── build_native.ps1           # Clang 20 x64 & x86 native build script
│   ├── Install-GlobalService.ps1  # Manual service installer helper
│   └── Uninstall-GlobalService.ps1
├── src/
│   ├── VersionSpoof.Core/         # Pure domain models, 22 presets, CLI parser & evaluator
│   ├── VersionSpoof.Infrastructure/
│   │   ├── Interop/               # Managed ABI structs & LibraryImport/DllImport resolver
│   │   ├── Locales/               # Embedded EN, TR, DE, FR, ES catalogs (355 keys each)
│   │   └── Services/              # Launcher, Live Verify, context menu, cleanup & extractor
│   ├── VersionSpoof.Service/      # LocalSystem Windows Service pre-execution engine
│   └── VersionSpoof.App/          # WPF MVVM workspace, native Win32 tray & CLI runner
├── tests/
│   ├── CompatibilityMatrix/       # x86/x64 probe fixtures and runners
│   └── VersionSpoof.Tests/        # xUnit suite (124 tests)
├── third_party/                   # Lucide & flag-icons notices (MinHook cloned locally)
├── publish-single-exe.ps1         # Clean single-EXE build script (net10 + standalone)
├── LICENSE                        # MIT License
└── VersionSpoofApp.sln
```

</details>

---

## CLI and Development

### Common CLI Recipes

```powershell
# Run the 13-check Live Verification probe against Windows 11 25H2
VersionSpoof.exe --preset win11_25h2 --test

# Open a spoofed Command Prompt session (try: ver, systeminfo, powershell)
VersionSpoof.exe --preset win11_25h2 --session

# Launch a specific executable with a spoofed build and wait for exit
VersionSpoof.exe --preset win10_22h2 --wait -- "C:\Path\To\App.exe" --flag

# Start computer-wide mode with persistence, IFEO target, and a per-app rule
VersionSpoof.exe --preset win11_25h2 --global --global-persist --global-ifeo "Unity Hub.exe" --global-rule "setup.exe=win7_sp1"

# Inspect live computer-wide service status or stop global mode cleanly
VersionSpoof.exe --global-status
VersionSpoof.exe --global-stop
```

<details>
  <summary><strong>Full CLI Flag Reference</strong></summary>
  <br />

| Flag | Description |
| --- | --- |
| `--preset <id>` | Select one of the 22 built-in presets (use `--list-presets` to inspect IDs) |
| `--profile <name>` | Load a saved local profile by name (use `--list-profiles` to inspect) |
| `--lang <code\|en\|tr\|de\|fr\|es>` | Override the UI / CLI language (defaults to Windows UI language, falling back to `en`) |
| `--test` | Run the isolated 13-check Live Verification probe and print detailed results |
| `--session` | Launch an interactive spoofed Command Prompt session |
| `-- <exe> [args...]` | Launch a specific target executable (and pass remaining arguments to it) |
| `--wait` | Wait for the launched target executable to exit and forward its exit code |
| `--global` / `--global-stop` / `--global-status` | Enable, stop, or query the computer-wide Windows Service engine |
| `--global-rule <exe>=<preset>` | Apply a dedicated preset to a specific executable (repeatable, up to 16 rules) |
| `--global-only-rules` | Spoof only executables matching `--global-rule` entries instead of all apps |
| `--global-exclude <exe>` | Exclude an executable name or path from computer-wide spoofing (repeatable) |
| `--global-ifeo <exe>` | Register a temporary pre-start IFEO hook for UAC/Start-Menu targets (repeatable) |
| `--global-persist` | Persist active computer-wide mode across Windows restarts |
| `--global-existing` / `--global-all-sessions` | Also attach to compatible running processes / include all interactive sessions |
| `--no-peb`, `--no-files`, `--no-registry`, `--no-branding`, `--no-children` | Selectively disable individual spoofing layers |

</details>

### Build &amp; Test from Source

**Prerequisites**
- 64-bit Windows 10 or Windows 11 with the **.NET 10 SDK**
- **PowerShell** (Windows PowerShell 5.1+ or PowerShell 7+)
- **Windhawk Clang 20** (`C:\Program Files\Windhawk\Compiler\bin`)
- A local checkout of [MinHook](https://github.com/TsudaKageyu/minhook) at `third_party/minhook`

```powershell
git clone https://github.com/TsudaKageyu/minhook.git third_party/minhook
powershell -ExecutionPolicy Bypass -File .\native\build_native.ps1
dotnet build .\VersionSpoofApp.sln -c Release
dotnet test .\VersionSpoofApp.sln -c Release
```

<details>
  <summary><strong>Test Suite Coverage — 124 xUnit tests passing (0 warnings, 0 errors)</strong></summary>
  <br />

- **Native ABI &amp; Interop Parity:** Exact byte size and field offset verification for `NativeLaunchConfig`, v2 `GlobalSharedPolicy` (145,568 bytes, 16 rule slots), Broker frames, and Warm Worker frames.
- **Shared Memory &amp; Global Engine:** Seqlock publish/read round-trips, heartbeat expiry fail-open checks, read-only status detection, per-app rule resolution, IFEO safety validation, persisted policy store, and stale service cleanup.
- **Verification &amp; Integration:** 13-check Live Verification evaluator (including WMI `Win32_OperatingSystem` and spawned `cmd.exe /c ver`), `HKCU` Explorer context menu &amp; `.lnk` resolution, and selectable `SystemCleanupService`.
- **Quality &amp; Localization Gates:** 100% key parity across all 5 languages (355 keys each) and automated zero-comment / strict analyzer compliance (`TreatWarningsAsErrors=true`, `Nullable=enable`).

</details>

---

## FAQ &amp; Troubleshooting

<details>
  <summary><strong>Why does an app launched from Start Menu or UAC sometimes miss shell hooks?</strong></summary>
  <p>Some installers and elevated launchers are spawned by system brokers (such as <code>svchost.exe</code> / DCOM) rather than <code>explorer.exe</code>. Add the executable name to <strong>IFEO Pre-Start Targets</strong> (or pass <code>--global-ifeo "App.exe"</code>) so Windows launches it directly through the VersionSpoof debugger trampoline before entry point execution.</p>
</details>

<details>
  <summary><strong>Does Global Mode break Google Chrome, Edge, or Electron apps?</strong></summary>
  <p>No. VersionSpoof automatically detects <code>AppContainer</code>, restricted tokens, low-integrity levels, CIG, and ACG mitigations and skips sandboxed helper subprocesses while deferring suspended child injection until <code>NtResumeThread</code>.</p>
</details>

<details>
  <summary><strong>How do I completely uninstall everything VersionSpoof registered?</strong></summary>
  <p>Open the <strong>System &amp; Cleanup</strong> tab inside VersionSpoof, click <strong>Select All</strong> (or pick individual components: Windows Service, Explorer context menu, IFEO entries, persisted auto-start policy, installed service files, and saved profiles), and click <strong>Remove Selected</strong>.</p>
</details>

---

## Documentation

| Guide | Description |
| --- | --- |
| [Computer-Wide Mode Guide](docs/global-mode.md) | Pre-execution interception, shared memory v2, warm workers, ETW, IFEO &amp; security boundaries |
| [Engineering Guide](AGENT.md) | Coding conventions, memory safety, localization parity &amp; strict build requirements |
| [Compatibility Matrix Guide](tests/CompatibilityMatrix/README.md) | x86/x64 probe fixtures, report schema &amp; VM comparisons |
| [Single-EXE Publisher](publish-single-exe.ps1) | Rebuilds native binaries and publishes both `.NET 10` and `Standalone` single EXEs |

---

## License

Released under the [MIT License](LICENSE).

<sub>
  Third-party notices:
  <a href="https://github.com/TsudaKageyu/minhook/blob/master/LICENSE.txt">MinHook</a> (BSD-2-Clause) ·
  <a href="third_party/lucide/LICENSE">Lucide</a> (ISC / MIT) ·
  <a href="third_party/flag-icons/LICENSE">flag-icons</a> (MIT)
</sub>
