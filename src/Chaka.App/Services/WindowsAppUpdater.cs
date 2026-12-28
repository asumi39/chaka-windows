using System.Diagnostics;
using System.Security.Cryptography;
using Chaka.CoreClient;

namespace Chaka.App.Services;

/// <summary>
/// Streaming HTTPS downloader, SHA-256 verifier, zip extractor, and detached
/// PowerShell swap-and-relaunch updater for unpackaged Windows installs.
/// </summary>
public sealed class WindowsAppUpdater
{
    public static WindowsAppUpdater Shared { get; } = new();
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(3) };

    public static string CurrentAppDir => AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    public bool CanAutoStage(UpdateInfo info) => AppUpdaterCore.CanAutoStage(info, CurrentAppDir);
    public bool CanInteractiveInstall(UpdateInfo info) => AppUpdaterCore.CanInteractiveInstall(info, CurrentAppDir);

    public async Task<string> DownloadAndStageAsync(
        UpdateInfo info,
        bool requireSha256,
        Action<double> onProgress,
        Action onVerifying,
        CancellationToken ct = default)
    {
        if (!Uri.TryCreate(info.DownloadUrl?.Trim(), UriKind.Absolute, out var uri) || !AppUpdaterCore.IsValidArchiveUrl(uri))
            throw new InvalidDataException("Update download URL must be a valid HTTPS .zip archive.");

        var expectedSha = info.Sha256?.Trim().ToLowerInvariant();
        if (requireSha256 && !AppUpdaterCore.IsValidSha256Hex(expectedSha))
            throw new InvalidDataException("Automatic staging requires a valid SHA-256 checksum.");

        var workDir = Path.Combine(Path.GetTempPath(), $"chaka-update-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workDir);
        var zipPath = Path.Combine(workDir, "payload.zip");
        try
        {
            using var resp = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();

            var total = resp.Content.Headers.ContentLength ?? -1;
            long received = 0;
            double lastReported = -1;
            var buffer = new byte[64 * 1024];

            await using (var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var dst = File.Create(zipPath))
            {
                int read;
                while ((read = await src.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    received += read;
                    if (total > 0)
                    {
                        var frac = Math.Clamp((double)received / total, 0, 1);
                        if (frac - lastReported >= 0.02 || frac >= 1.0)
                        {
                            lastReported = frac;
                            onProgress(frac);
                        }
                    }
                }
            }
            onProgress(1.0);
            onVerifying();

            var versionFolder = AppUpdaterCore.SanitizeVersionFolder(info.LatestVersion);
            var stageRoot = Path.Combine(AppPreferences.DefaultDataDir, "Updates", versionFolder);
            return await Task.Run(() => AppUpdaterCore.VerifyAndStageLocalZip(zipPath, expectedSha, stageRoot, requireSha256), ct)
                .ConfigureAwait(false);
        }
        finally
        {
            try { if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true); } catch { }
        }
    }

    public void ApplyStagedAndRelaunch(string stagedDir, Action beforeExit)
    {
        if (!AppUpdaterCore.IsDirectoryWritable(CurrentAppDir))
            throw new InvalidOperationException("Current app folder is read-only and cannot be updated in place.");
        if (!File.Exists(Path.Combine(stagedDir, "Chaka.exe")))
            throw new InvalidDataException("Staged update folder is missing Chaka.exe.");

        var pid = Environment.ProcessId;
        var target = CurrentAppDir.Replace("'", "''");
        var staged = stagedDir.Replace("'", "''");
        var exe = Path.Combine(CurrentAppDir, "Chaka.exe").Replace("'", "''");
        var scriptPath = Path.Combine(Path.GetTempPath(), $"chaka-swap-{Guid.NewGuid():N}.ps1");

        var script = $$"""
            $ErrorActionPreference = 'Stop'
            $procId = {{pid}}
            for ($i = 0; $i -lt 150; $i++) {
              if (-not (Get-Process -Id $procId -ErrorAction SilentlyContinue)) { break }
              Start-Sleep -Milliseconds 100
            }
            Copy-Item -Recurse -Force -Path '{{staged}}\*' -Destination '{{target}}\'
            Remove-Item -Recurse -Force -ErrorAction SilentlyContinue -Path '{{staged}}'
            Start-Process -FilePath '{{exe}}'
            Remove-Item -Force -ErrorAction SilentlyContinue -Path $MyInvocation.MyCommand.Path
            """;

        File.WriteAllText(scriptPath, script);
        Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
        });

        beforeExit();
    }
}
