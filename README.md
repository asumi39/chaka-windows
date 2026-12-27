# chaka-windows

Native Windows 11 client for **Chaka** (`WinUI 3` / Mica + system tray + Windows TUN Service), consuming `chaka-core` via `protocol/v1` over Named Pipe (`\\.\pipe\chaka-core`).

## Layout

- `src/Chaka.CoreClient/` — C# records mirroring `chaka-core/protocol/v1` + Named Pipe JSON-RPC client skeleton.
- `src/Chaka.App/` — WinUI 3 single-screen Mica tray application (power switch + quota bar, grouped nodes, single-tap Tailnet switcher, minimal settings).
- `src/Chaka.Service/` — Windows Service hosting `chaka-daemon.exe` for seamless TUN elevation without repeated UAC prompts.

## Build Requirements (Windows)

- Windows 11 SDK + .NET 8 SDK + Windows App SDK (WinUI 3).
