# chaka-windows

Native Windows 11 client for **Chaka** (`WinUI 3`, Obsidian Indigo V2-2d design system, pure Win32 system tray, native WebView2 H5 notices, and decoupled Windows Service TUN helper), sharing `protocol/v1` with `chaka-core` over Named Pipes (`\\.\pipe\chaka-core` / `\\.\pipe\chaka-kernel`).

## Feature Parity with `chaka-macos`

- **Decoupled Control Plane & TUN Helper**: User-owned `chaka-daemon.exe` runs on `\\.\pipe\chaka-core` with automatic SHA-256 refresh on app upgrades (zero UAC). Privileged TUN routing runs in `ChakaKernelHelper` (`chaka-daemon.exe --kernel-helper` on `\\.\pipe\chaka-kernel`), installed once via UAC and upgraded only when explicit semantic versions change.
- **Zero Hardcoded Domains**: Native onboarding via `chaka://auth?base=<origin>&token=<token>` links or subscription URLs, driven exclusively by backend live runtime JSON (including periodic sync, `update_interval_secs`, update feed URLs, and optional announcements).
- **Obsidian Indigo (V2-2d) UI**: Single elevated 60px Hero connection deck, de-boxed monthly quota & 14-day interactive hover sparkline, single-active Tailnet switcher strip, grouped lines list with 4-tier HTTPS URL-test latency colors (`<300` / `<700` / `<1200` / `>=1200 ms`), and 28px-parity Smart/Global + System/TUN footer.
- **Official Tailscale Browser OAuth**: Dedicated `AddTailnetWindow` with live browser auth waiting state plus expandable Advanced options (hostname, auth key, exit node, subnet routes).
- **Dedicated Settings Window (4 Tabs)**: General (Language, Launch at Login, Start Silently), Network (TUN helper management, Connection Check, Manage Tailnets), Updates (in-app `.zip` + SHA-256 auto-updater with background auto-download), and Account (sign out, aligned Service & Runtime Details).
- **Native WebView2 H5 Announcements**: Optional backend-pushed H5 notice popup with zero white flash, injected `--chaka-*` tokens, `window.chaka` JS bridge (`version`, `locale`, `close()`, `openExternal(url)`), and stripped browser context menu.
- **Headless Mode & Bundled `chaka-cli.exe`**: Ships console-subsystem `chaka-cli.exe` alongside `chaka-daemon.exe --headless` with Windows Service/scheduled-task management (`chaka-cli service install`), optional user `PATH` setup in the Inno Setup installer, and clean GUI/headless coexistence (quitting the GUI detaches without disrupting an external headless daemon).
- **Hidden Real-Time Debug Console**: Press `Ctrl+Shift+D` or tap the version label 5 times in Settings → Updates to stream live redacted `core`, `mihomo`, `helper`, and client logs with `RuntimeStats`.
- **Trilingual UI**: `English`, `简体中文`, and `繁體中文` with automatic system locale detection and manual switcher.

## Layout

- `src/Chaka.CoreClient/` — `net8.0` library containing `ProtocolV1` models, `NamedPipeTransport`, trilingual `Localization`, `AppPreferences`, `LatencyTier`, and `AppUpdaterCore`.
- `src/Chaka.App/` — Unpackaged `net8.0-windows10.0.19041.0` WinUI 3 client with Win32 tray icon, WebView2 popup, Windows Service manager, and in-app updater.
- `src/Chaka.Service/` — Documentation for the `ChakaKernelHelper` Windows SCM service (hosted directly by `chaka-daemon.exe --kernel-helper`).
- `tests/Chaka.CoreClient.Tests/` — xUnit test suite covering protocol decoding, equality, latency tiers, localization parity, preferences, and SHA-256 zip staging.
- `installer/chaka.iss` — Inno Setup 6 per-user installer script (primary distribution for ARM64 and x64).
- `scripts/build-windows.ps1` — Local Windows build, installer, and portable `.zip` packaging script.
- `.github/workflows/ci.yml` — Automated `windows-latest` CI build, test, installer compilation, and artifact packaging.

## Build Requirements (Windows)

- Windows 10/11 (x64 or ARM64) SDK + .NET 8 SDK + Go 1.24 (for compiling `chaka-daemon.exe`) + Inno Setup 6 (for `-setup.exe` installers; optional with `-SkipInstaller`).

```powershell
# Build installers (primary) and portable zips for both windows-amd64 and windows-arm64
.\scripts\build-windows.ps1

# Or build a single architecture (skip installer with -SkipInstaller)
.\scripts\build-windows.ps1 -Arch arm64
.\scripts\build-windows.ps1 -Arch amd64 -SkipInstaller
```
