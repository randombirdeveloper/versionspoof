# VersionSpoofApp Engineering & Agent Guidelines

## Project Overview

`VersionSpoofApp` is a Windows 10/11 OS version layer spoofing controller consisting of:

- **`src/VersionSpoof.Core`** (`net10.0`): Pure domain models, interfaces, preset catalog, profile validation, CLI argument parsing/formatting, and probe payload evaluation. Zero platform or UI dependencies.
- **`src/VersionSpoof.Infrastructure`** (`net10.0-windows`): JSON profile/settings persistence, localization catalog loader, physical file system adapter, native bridge P/Invoke launcher, and live PowerShell verification runner.
- **`src/VersionSpoof.App`** (`net10.0-windows`, WPF): Dual-theme (Obsidian Carbon Dark / Alabaster Frost Light) MVVM desktop application and dual-mode CLI runner.
- **`native/`** (C++23 / Clang 20): 32-bit & 64-bit hook DLLs, injection helpers, and `VersionSpoofBridge64.dll`.
- **`tests/VersionSpoof.Tests`** (`net10.0-windows`, xUnit): Unit, integration, localization parity, and zero-comment compliance tests.

## Non-Negotiable Rules

### 1. Zero Code Comments
- **Never write comments** (`//`, `/* ... */`, `<!-- ... -->`, `#` comments in scripts) in any C#, XAML, C++, or script source file.
- Code must be completely self-documenting through clear naming, small cohesive types, and explicit abstractions.
- Automated test `CodeQualityComplianceTests` enforces zero comments across `src/` and `tests/`.

### 2. SOLID Principles & Clean Architecture
- **Single Responsibility (SRP)**: Every class and service owns one well-defined responsibility. Keep WPF code-behind thin (`MainWindow.xaml.cs` only wires UI events/drag-drop; dialogs, clipboard, and DWM window chrome live in dedicated services).
- **Open/Closed (OCP)**: Adding a new locale `.json` file or OS preset must work without modifying UI control logic or branching on hardcoded language names.
- **Liskov Substitution (LSP)**: All implementations must honor interface contracts strictly with predictable nullability and return values.
- **Interface Segregation (ISP)**: Keep interfaces focused (`IProfileRepository` separated from `ISettingsRepository`; `IFileSystem`, `IProbePayloadEvaluator`, `ICliCommandFormatter`, `IDialogService`, `IThemeService`, `IClipboardService`, `IDiagnosticsLogService`).
- **Dependency Inversion (DIP)**: Depend on abstractions in `VersionSpoof.Core.Interfaces`. Wire concrete implementations exclusively inside `AppBootstrapper`.

### 3. 2026 Code Standards (.NET 10 / C# 14 & C++23)
- `Directory.Build.props` enforces `Nullable=enable`, `ImplicitUsings=enable`, `LangVersion=latest`, `TreatWarningsAsErrors=true`, `EnableNETAnalyzers=true`, and `AnalysisLevel=latest-recommended`.
- Use file-scoped namespaces, `sealed` classes by default, records for immutable value objects, primary constructors, collection expressions (`[]`), pattern matching, `System.Threading.Lock`, and `[LibraryImport]` source-generated P/Invoke where supported.
- Native C++ targets `-std=c++23 -Wall -Wextra -Werror`.

### 4. Native C++23 Memory Safety (Zero Memory Violations)
- **Zero memory violations, zero undefined behavior (UB), zero leaks** across all files in `native/include/` and `native/src/`.
- Validate every pointer, buffer length, and output pointer before dereferencing (`if (!ptr) return ...;`).
- Never use unbounded string/memory functions (`wcscpy`, `strcpy`, `wcscat`, `strcat`, `sprintf`, `swprintf` without size). Always use bounded operations (`wcsnlen`, `strnlen`, `CopyWideTruncated`, `memcpy` with verified bounds).
- Check for integer underflow/overflow on all pointer arithmetic, PE header offsets, registry buffer lengths, and `VirtualAllocEx` / `WriteProcessMemory` size calculations.
- Verify every struct ABI boundary with `static_assert(sizeof(...))` and zero-initialize all structs (`= {}`) before use.
- Protect all shared mutable state (tracked memory blocks, handles, configs) with `SRWLOCK` and release locks on every return path.
- Ensure every Win32 `HANDLE`, `HKEY`, virtual memory allocation (`VirtualAllocEx` -> `VirtualFreeEx`), and memory protection change (`VirtualProtect`) is deterministically cleaned up / restored on both success and failure paths (RAII or strict cleanup).
- Never return pointers to freed, stack-local, or unlocked mutable storage.
- After any native change, rebuild all 5 native targets (`x64`/`x86` hook DLLs, helpers, bridge) via `native/build_native.ps1` with `-Wall -Wextra -Werror`.

### 4. Multi-Language Support (i18n)
- **Zero hardcoded user-facing strings** in C# or XAML (including CLI `--help`, CLI parser errors, validation errors, file dialog filters, theme names, and diagnostics labels).
- Every locale file in `src/VersionSpoof.Infrastructure/Locales/*.json` (`tr.json`, `en.json`, `de.json`, `fr.json`, `es.json`) MUST use proper UTF-8 native diacritics and maintain **100% key parity**.
- `JsonLocalizationServiceTests` automatically verifies identical key sets and non-empty values across all locale files.

### 5. UI & Theme Excellence
- Maintain both **Obsidian Carbon (Dark)** and **Alabaster Frost (Light)** themes with semantic design tokens (`DynamicResource` brushes for live theme switching without restart).
- Synchronize Windows DWM titlebar dark/light mode and rounded corner preference whenever the theme changes.
- Keep layouts responsive, crisp, and accessible with clear visual hierarchy, vector SVG icons, and status feedback.

### 6. Testing & Verification
- Every new feature, refactor, or bug fix requires automated xUnit tests in `tests/VersionSpoof.Tests`.
- Never commit broken builds, compiler warnings, or failing tests.

### 7. Git Commit Conventions
- Make small, atomic commits following Conventional Commits:
  - `feat(scope): ...`
  - `fix(scope): ...`
  - `refactor(scope): ...`
  - `test(scope): ...`
  - `chore(scope): ...`
- Run full `dotnet build -c Release` and `dotnet test -c Release` before committing.

## Build & Test Commands

```powershell
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
& $dotnet build VersionSpoofApp.sln -c Release
& $dotnet test VersionSpoofApp.sln -c Release
```

Native rebuild (requires Windhawk Clang 20):

```powershell
powershell -ExecutionPolicy Bypass -File .\native\build_native.ps1
```
