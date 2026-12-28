using System.Diagnostics;
using Chaka.CoreClient;

namespace Chaka.App.Services;

/// <summary>
/// Manages the user-owned chaka-daemon.exe control plane (always matching the bundled
/// SHA-256) and the decoupled ChakaKernelHelper Windows Service for TUN mode.
/// </summary>
public sealed class DaemonManager
{
    public const string KernelServiceName = "ChakaKernelHelper";
    public static readonly string KernelDataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Chaka");
    public static readonly string KernelBinaryPath = Path.Combine(KernelDataDir, "chaka-kernel-helper.exe");

    private const long MaxLogBytes = 2 * 1024 * 1024;
    private readonly object _lock = new();
    private Process? _process;

    public string? FindDaemonBinary()
    {
        var candidates = new List<string>();
        var env = Environment.GetEnvironmentVariable("CHAKA_DAEMON_PATH");
        if (!string.IsNullOrWhiteSpace(env))
            candidates.Add(env);
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "chaka-daemon.exe"));
        candidates.Add(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "chaka-core", "bin", "chaka-daemon.exe")));
        return candidates.FirstOrDefault(File.Exists);
    }

    public async Task<VersionInfo> EnsureRunningAsync(
        NamedPipeTransport transport,
        string? pipeName = null,
        string? dataDir = null,
        CancellationToken ct = default)
    {
        var targetPipe = pipeName ?? NamedPipeTransport.DefaultPipeName;
        var targetPipePath = $@"\\.\pipe\{NamedPipeTransport.NormalizePipeName(targetPipe)}";
        var targetData = dataDir ?? AppPreferences.DefaultDataDir;
        transport.SetPipeName(targetPipe);

        var probe = new NamedPipeTransport(targetPipe, timeoutMs: 2000);
        var binary = FindDaemonBinary();
        var bundledSha = binary is not null ? AppUpdaterCore.ComputeFileSha256(binary) : null;

        try
        {
            var info = await probe.GetVersionAsync(ct).ConfigureAwait(false);
            if (bundledSha is null || string.Equals(info.BinarySha256, bundledSha, StringComparison.OrdinalIgnoreCase))
                return info;
            await StopStaleUserDaemonAsync(probe, info.Pid, ct).ConfigureAwait(false);
        }
        catch
        {
            // Not running yet; start a fresh bundled daemon below.
        }

        if (binary is null)
            throw new RpcException("daemon_missing", "Cannot find chaka-daemon.exe alongside Chaka.exe.");

        Directory.CreateDirectory(targetData);
        var logPath = RotateLogIfNeeded(Path.Combine(targetData, "chaka-daemon.log"));

        var psi = new ProcessStartInfo
        {
            FileName = binary,
            Arguments = $"--socket \"{targetPipePath}\" --data-dir \"{targetData}\" --kernel-helper-socket \"{NamedPipeTransport.KernelPipePath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var logLock = new object();
        void AppendLog(string? line)
        {
            if (line is null) return;
            lock (logLock)
            {
                try { File.AppendAllText(logPath, line + Environment.NewLine); } catch { }
            }
        }
        proc.OutputDataReceived += (_, e) => AppendLog(e.Data);
        proc.ErrorDataReceived += (_, e) => AppendLog(e.Data);

        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        lock (_lock) _process = proc;

        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(100, ct).ConfigureAwait(false);
            if (proc.HasExited)
            {
                var tail = ReadLogTail(logPath);
                throw new RpcException("daemon_exited", string.IsNullOrEmpty(tail)
                    ? $"chaka-daemon.exe exited during startup (code {proc.ExitCode})."
                    : tail);
            }
            try
            {
                return await probe.GetVersionAsync(ct).ConfigureAwait(false);
            }
            catch
            {
                // Still booting.
            }
        }
        throw new RpcException("daemon_timeout", $"Timed out waiting for chaka-daemon pipe at {targetPipePath}.");
    }

    private static async Task StopStaleUserDaemonAsync(NamedPipeTransport probe, int? pid, CancellationToken ct)
    {
        try { await probe.ShutdownDaemonAsync(ct).ConfigureAwait(false); } catch { }
        for (int i = 0; i < 25; i++)
        {
            await Task.Delay(100, ct).ConfigureAwait(false);
            try { _ = await probe.GetVersionAsync(ct).ConfigureAwait(false); }
            catch { return; }
            if (i == 10 && pid is > 0)
            {
                try { Process.GetProcessById(pid.Value).Kill(); } catch { }
            }
        }
    }

    /// <summary>
    /// Installs or upgrades the minimal elevated ChakaKernelHelper Windows Service
    /// via a single UAC prompt while keeping the user-space control plane running.
    /// </summary>
    public async Task<StateSnapshot> InstallPrivilegedServiceAsync(NamedPipeTransport transport, CancellationToken ct = default)
    {
        var binary = FindDaemonBinary()
            ?? throw new RpcException("daemon_missing", "Cannot find chaka-daemon.exe to install TUN kernel helper.");

        var binPathEsc = binary.Replace("'", "''");
        var dataDirEsc = KernelDataDir.Replace("'", "''");
        var dstBinEsc = KernelBinaryPath.Replace("'", "''");
        var pipeEsc = NamedPipeTransport.KernelPipePath.Replace("'", "''");

        var script = $$"""
            $ErrorActionPreference = 'Stop'
            $svc = '{{KernelServiceName}}'
            $dataDir = '{{dataDirEsc}}'
            $dst = '{{dstBinEsc}}'
            sc.exe stop $svc | Out-Null
            Start-Sleep -Milliseconds 400
            sc.exe delete $svc | Out-Null
            Start-Sleep -Milliseconds 300
            New-Item -ItemType Directory -Force -Path $dataDir | Out-Null
            Copy-Item -Force -Path '{{binPathEsc}}' -Destination $dst
            $binArg = "`"$dst`" --kernel-helper --socket `"{{pipeEsc}}`" --data-dir `"$dataDir`""
            sc.exe create $svc binPath= $binArg start= auto DisplayName= "Chaka TUN Kernel Helper" | Out-Null
            sc.exe failure $svc reset= 86400 actions= restart/3000/restart/5000/restart/10000 | Out-Null
            sc.exe start $svc | Out-Null
            """;

        await RunElevatedPowerShellAsync(script, ct).ConfigureAwait(false);

        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(150, ct).ConfigureAwait(false);
            try
            {
                var snap = await transport.FetchStateAsync(ct).ConfigureAwait(false);
                if (snap.Helper?.Status == ProtocolV1.HelperReady && snap.IsTunPrivileged)
                    return snap;
            }
            catch { }
        }
        var finalSnap = await transport.FetchStateAsync(ct).ConfigureAwait(false);
        if (finalSnap.IsTunPrivileged) return finalSnap;
        throw new RpcException("tun_service_timeout", "TUN kernel helper started but pipe did not respond.");
    }

    public async Task UninstallPrivilegedServiceAsync(CancellationToken ct = default)
    {
        var dstBinEsc = KernelBinaryPath.Replace("'", "''");
        var script = $$"""
            sc.exe stop {{KernelServiceName}} | Out-Null
            Start-Sleep -Milliseconds 400
            sc.exe delete {{KernelServiceName}} | Out-Null
            Start-Sleep -Milliseconds 300
            Remove-Item -Force -ErrorAction SilentlyContinue -Path '{{dstBinEsc}}'
            """;
        await RunElevatedPowerShellAsync(script, ct).ConfigureAwait(false);
    }

    private static async Task RunElevatedPowerShellAsync(string script, CancellationToken ct)
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"chaka-helper-{Guid.NewGuid():N}.ps1");
        await File.WriteAllTextAsync(tmp, script, ct).ConfigureAwait(false);
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{tmp}\"",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            using var proc = Process.Start(psi)
                ?? throw new RpcException("auth_failed", "Failed to start elevated helper script.");
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            if (proc.ExitCode != 0)
                throw new RpcException("auth_failed", $"Helper installation failed (exit code {proc.ExitCode}).");
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new RpcException("auth_failed", "Administrator authorization was canceled.");
        }
        finally
        {
            try { File.Delete(tmp); } catch { }
        }
    }

    /// <summary>
    /// Synchronously disconnects and shuts down chaka-daemon.exe (owned or reused) on Quit.
    /// </summary>
    public void ShutdownDaemonSync(string pipeName = NamedPipeTransport.DefaultPipeName)
    {
        NamedPipeTransport.SendShutdownSync(pipeName, timeoutMs: 4000);
        Process? proc;
        lock (_lock)
        {
            proc = _process;
            _process = null;
        }
        if (proc is null || proc.HasExited) return;
        if (!proc.WaitForExit(400))
        {
            try { proc.Kill(); } catch { }
            try { proc.WaitForExit(500); } catch { }
        }
    }

    private static string RotateLogIfNeeded(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            if (fi.Exists && fi.Length > MaxLogBytes)
                File.WriteAllText(path, "");
        }
        catch { }
        return path;
    }

    private static string ReadLogTail(string path)
    {
        try
        {
            if (!File.Exists(path)) return "";
            var text = File.ReadAllText(path);
            return text.Length <= 600 ? text.Trim() : text[^600..].Trim();
        }
        catch
        {
            return "";
        }
    }
}
