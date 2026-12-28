# Chaka.Service (Windows Privileged TUN Kernel Helper)

On Windows, the decoupled privileged TUN helper runs directly from the same Go binary built by `chaka-core` using `--kernel-helper`:

```
chaka-kernel-helper.exe --kernel-helper --socket \\.\pipe\chaka-kernel --data-dir C:\ProgramData\Chaka
```

`Chaka.App` installs and manages this binary as the Windows SCM service `ChakaKernelHelper` (`sc.exe create` / `start` / `stop` / `delete`) with a single UAC prompt. All control-plane logic (`runtime.json`, subscriptions, updates, announcements, Tailnet OAuth, and HKCU/WinINet system proxy) stays in the user-owned `chaka-daemon.exe` running on `\\.\pipe\chaka-core`.
