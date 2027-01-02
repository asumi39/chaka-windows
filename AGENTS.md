# AGENTS.md — chaka-windows · Agent Handoff Handbook

`chaka-windows` is the native Windows 10/11 client for **Chaka** (`.NET 8`, unpackaged self-contained `WinUI 3`, pure Win32 tray, native `WebView2`), targeting both **ARM64** (`win-arm64`) and **x86-64** (`win-x64`) with feature parity to `chaka-macos` `v0.1.0`.

> Any AI agent taking over this repository should read this file together with `chaka-core/AGENTS.md`, `chaka-core/docs/ARCHITECTURE.md`, and `chaka-core/docs/DESIGN-SYSTEM.md`. No prior chat history is required.

## Ecosystem Map

| Repository | Visibility | Stack | Status |
| --- | --- | --- | --- |
| `asumi39/chaka-core` | Public (MIT) | Go 1.24 · `mihomo v1.19.36` · `sing-tun@v0.4.30` | **Production · `v0.2.1`** |
| `asumi39/chaka-macos` | Public (MIT) | SwiftPM · SwiftUI · AppKit · WKWebView | **Production · `v0.2.1`** |
| `asumi39/chaka-windows` | Public (MIT) | .NET 8 · WinUI 3 (`ARM64` + `x64`) · WebView2 · Inno Setup 6 | **Preview · `v0.2.1` (`ARM64` + `x64`)** |
| `asumi39/chaka-linux` | Public (MIT) | Rust · GTK4 / Libadwaita · systemd | **Preview · `v0.2.1`** |
| `asumi39/chaka-android` | Public (MIT) | Kotlin · Jetpack Compose · VpnService | **Preview · `v0.2.0`** |
| `asumi39/chaka-ios` | Public (MIT) | SwiftUI · `NEPacketTunnelProvider` | **Preview · `v0.2.0`** |

## Shared Product Principles & Non-Negotiable Invariants

- **"Less is More" minimalism** + **V2-2d Obsidian Indigo** palette (`#0E1320` canvas, `#161E31` surface, `#7B9CFF` accent), Chakana emblem, and intentional country flag emojis.
- **Versioning policy**: Major/minor bumps (`X.Y.0`) are full-stack feature updates synchronized across all repositories; patch bumps (`X.Y.Z`) are per-repo bug fixes and do **not** bump unrelated repositories. Client CI / `build-core.sh` checks validate major.minor (`X.Y.*`) compatibility against `chaka-core`.
- **Zero hardcoded service domains**: Never embed private backend hostnames, IPs, or tokens in public source, tests, docs, CI logs, or release notes. Everything (endpoints, sync interval, update feed URL, minimum version, optional H5 announcement) comes from backend live runtime JSON (no manual update-source override UI).
- **Decoupled daemon vs. privileged TUN helper**:
  - User-space `chaka-daemon.exe` runs on `\\.\pipe\chaka-core` and refreshes silently when bundled `BinarySHA256` changes.
  - Elevated Windows SCM service `ChakaKernelHelper` (`chaka-daemon.exe --kernel-helper` on `\\.\pipe\chaka-kernel`) is installed/upgraded on demand via a single UAC prompt. Staleness is judged **exclusively** by `(ProtocolVersion, HelperVersion, MihomoVersion)` — **never** `BinarySHA256`.
  - No external `wintun.dll` is required: `sing-tun@v0.4.30` embeds architecture-specific `wintun.dll` directly inside `chaka-daemon.exe`.
- **Official Tailscale browser OAuth** + single-active multi-tailnet switching.
- **4-tier HTTPS latency color scale** (`LatencyTier.cs`): `< 300 ms` green `#3ECF8E`, `300–699 ms` amber `#F0B429`, `700–1199 ms` warm orange `#F0883E`, `>= 1200 ms` / timeout red `#EF7A82`.
- **Trilingual UI**: `en`, `zh-Hans`, `zh-Hant` (`Localization.cs`), parity enforced by `LocalizationTests.cs`.
- **Clean synchronous teardown**: `DaemonManager.ShutdownDaemonSync()` sends `core.shutdown` over Named Pipe on Quit to disconnect, disable WinINet proxy, and flush Windows DNS cache.

## Architecture & Key Files

- `Chaka.sln`: Solution supporting `Debug|Release` × `x64|ARM64`.
- `src/Chaka.CoreClient/` (`net8.0`, platform-neutral so tests run on macOS/Linux/Windows):
  - `ProtocolV1.cs`, `ICoreTransport.cs`, `NamedPipeTransport.cs`
  - `AppPreferences.cs`, `LatencyTier.cs`, `Localization.cs`, `AppUpdaterCore.cs`, `PowerShellScriptBuilder.cs`
- `src/Chaka.App/` (`net8.0-windows10.0.19041.0`, unpackaged self-contained WinUI 3, `Platforms`: `x64;ARM64`, `RuntimeIdentifiers`: `win-x64;win-arm64`):
  - `Services/AppStore.cs`: Observable state (detects `windows-arm64` vs `windows-amd64` at runtime).
  - `Services/DaemonManager.cs`: User daemon lifecycle + UAC `ChakaKernelHelper` SCM service install/uninstall.
  - `Services/TrayIconManager.cs`: Pure Win32 `Shell_NotifyIconW` 3-state tray icon (zero WinForms dependency).
  - `Services/WindowsAppUpdater.cs`: Streaming HTTPS `.zip` download, mandatory SHA-256 verification, detached PowerShell swap-and-relaunch (syncing Inno Setup `DisplayVersion` when installed).
  - `Services/WindowsPlatform.cs`: Run registry autostart (`--silent`, enabled only after successful sign-in), `chaka://` / `asumi://` URI scheme registration, single-instance Named Pipe handoff (`--quit` supported for graceful shutdown), DWM dark obsidian caption bar.
  - `Windows/`: `SettingsWindow` (4 tabs: General / Network / Updates / Account), `AddTailnetWindow` (OAuth + Advanced), `AnnouncementWindow` (native WebView2 with `#0E1320` background, injected `--chaka-*` CSS tokens + `window.chaka` bridge).
  - `Theme/`: `ChakaColors.cs`, `ObsidianIndigo.xaml`.
  - `Controls/`: `ChakanaEmblem`, `DailyActivityStrip`, `PriorityBannerControl`.
- `src/Chaka.Service/`: Notes on `ChakaKernelHelper` SCM service (hosted by `chaka-daemon.exe --kernel-helper`).
- `installer/chaka.iss`: Inno Setup 6 per-user installer script (`-setup.exe`, primary distribution, writable `%LocalAppData%\Programs\Chaka` for in-app auto-updates, native-arch enforcement).
- `tests/Chaka.CoreClient.Tests/` (xUnit): `ProtocolV1Tests`, `LocalizationTests`, `PreferencesTests`, `AppUpdaterTests`, `PowerShellScriptBuilderTests`.
- `scripts/build-windows.ps1`: Dual-arch local build/test/PE-verify/installer/portable-zip script (`-Arch all|arm64|amd64`, `-SkipInstaller`).
- `.github/workflows/ci.yml`:
  - `test`: runs xUnit tests on `windows-latest`.
  - `build` (matrix, `fail-fast: false`): compiles `chaka-daemon.exe` + publishes WinUI 3 for `amd64`/`win-x64` (`0x8664`) and `arm64`/`win-arm64` (`0xAA64`), verifies PE machine headers and `resources.pri`, packages `-portable.zip` and Inno Setup `-setup.exe`.
  - `package`: downloads both artifacts, merges into LF-only 4-line `SHA256SUMS.txt` (installers first, then portable zips), verifies checksums, uploads `Chaka-0.1.0-windows-all`.

## Build, Test, CI & Release Commands

```powershell
# Windows local build (both ARM64 and x64 installers + portable zips + LF SHA256SUMS.txt)
.\scripts\build-windows.ps1
.\scripts\build-windows.ps1 -Arch arm64
.\scripts\build-windows.ps1 -Arch amd64 -SkipInstaller

# Cross-platform unit tests (runs on macOS/Linux/Windows)
dotnet test tests\Chaka.CoreClient.Tests\Chaka.CoreClient.Tests.csproj -c Release
```

```bash
# Watch CI & inspect artifacts (from macOS/Linux with gh CLI)
set -euo pipefail
gh run list -R asumi39/chaka-windows --limit 5
gh run watch <run_id> -R asumi39/chaka-windows --exit-status --interval 15
gh run download <run_id> -R asumi39/chaka-windows -n Chaka-0.1.0-windows-all -D /tmp/chaka-win-release
(cd /tmp/chaka-win-release && shasum -a 256 -c SHA256SUMS.txt)
```

## Known Pitfalls & Lessons Learned

1. **Always keep `<EnableMsixTooling>true</EnableMsixTooling>` (even with `<WindowsPackageType>None</WindowsPackageType>`)**: Setting it to `false` falls back to legacy `MrtCore.PriGen.targets`, which fails under `dotnet publish` (`MSB4062: Microsoft.Build.Packaging.Pri.Tasks.dll`) AND silently omits `resources.pri` from `msbuild /t:Publish`, causing a fatal `XamlParseException` (`0xc000027b`) in `MainWindow.InitializeComponent()`. With `EnableMsixTooling=true`, `Microsoft.Build.Msix.Pri.targets` embeds and publishes `resources.pri` cleanly under both `dotnet publish` and Visual Studio `msbuild /t:Publish`. Both `ci.yml` and `scripts/build-windows.ps1` assert `resources.pri` exists before packaging.
2. **`Windows.UI.Color` namespace collision**: Inside `Chaka.App.Windows`, always qualify as `global::Windows.UI.Color`.
3. **PowerShell `$var:` interpolation**: In double-quoted strings, always write `${var}:` (not `$var:`) to avoid `ParserError`.
4. **LF line endings in `SHA256SUMS.txt`**: Windows `Set-Content` emits CRLF, breaking `shasum -a 256 -c` on macOS/Linux. Always write with `[System.IO.File]::WriteAllText(..., [System.Text.UTF8Encoding]::new($false))` and explicit `` `n ``.
5. **Short commit SHAs rejected by GitHub Releases API**: Pass the full 40-char SHA to `gh release create --target`.
6. **Current CI trigger**: `.github/workflows/ci.yml` runs on every push to `main` (including doc-only commits); it does not modify GitHub Releases automatically.
7. **Target test environment**: **Windows ARM64** (`Chaka-0.1.0-windows-arm64-setup.exe`, PE `0xAA64`) is the primary initial real-device testing environment; x86-64 (`Chaka-0.1.0-windows-amd64-setup.exe`, PE `0x8664`) must always remain built in parity.

## Current Status & Next Steps

- **Release status**: `v0.2.1` release (paired with `chaka-core v0.2.1`) — bundles console-subsystem `chaka-cli.exe` alongside `chaka-daemon.exe` (PE-verified for both ARM64 and x64), adds optional user `PATH` registration in the Inno Setup installer, optional headless `VersionInfo` fields, and GUI/headless daemon coexistence (`IsAttachedToExternalHeadless` detaches on quit without disrupting an external headless service), on top of the `v0.2.0` hidden real-time Debug Console.
- **Next steps**:
  - Run real-device smoke tests on Windows ARM64 (installer + `chaka-cli` PATH task, upgrade, uninstall, startup, tray, `chaka://` onboarding, System Proxy, UAC `ChakaKernelHelper` TUN toggle, headless `ChakaDaemon` service coexistence, Tailscale OAuth, WebView2 announcement popup, hidden Debug Console, clean disconnect/quit DNS restoration, in-app `.zip` auto-updater).
  - Fix any runtime issues discovered during testing and cut a follow-up patch release.
