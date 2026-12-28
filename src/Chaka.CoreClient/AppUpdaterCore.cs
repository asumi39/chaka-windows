using System.IO.Compression;
using System.Security.Cryptography;

namespace Chaka.CoreClient;

public enum AppUpdateStage
{
    Idle,
    Downloading,
    Verifying,
    ReadyToRestart,
    Installing,
    Failed,
}

public sealed record AppUpdatePhase(
    AppUpdateStage Stage,
    double Progress = 0,
    string? Version = null,
    string? StagedDir = null,
    string? Error = null
)
{
    public static AppUpdatePhase Idle { get; } = new(AppUpdateStage.Idle);
    public bool IsTransferring => Stage is AppUpdateStage.Downloading or AppUpdateStage.Verifying or AppUpdateStage.Installing;
}

/// <summary>
/// Cross-platform verification and zip staging helpers shared by WindowsAppUpdater and unit tests.
/// </summary>
public static class AppUpdaterCore
{
    public static bool IsValidArchiveUrl(Uri? uri)
    {
        if (uri is null || !uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(uri.Host))
            return false;
        return uri.AbsolutePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsValidSha256Hex(string? raw)
    {
        var s = raw?.Trim().ToLowerInvariant();
        if (s is null || s.Length != 64) return false;
        foreach (var ch in s)
        {
            bool isHex = (ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f');
            if (!isHex) return false;
        }
        return true;
    }

    public static string? ComputeFileSha256(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var hash = SHA256.HashData(stream);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
        catch
        {
            return null;
        }
    }

    public static bool IsDirectoryWritable(string dirPath)
    {
        try
        {
            if (string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath)) return false;
            var probe = Path.Combine(dirPath, $".chaka-write-probe-{Guid.NewGuid():N}");
            using (File.Create(probe, 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool CanAutoStage(UpdateInfo info, string appDir) =>
        IsDirectoryWritable(appDir)
        && Uri.TryCreate(info.DownloadUrl?.Trim(), UriKind.Absolute, out var uri)
        && IsValidArchiveUrl(uri)
        && IsValidSha256Hex(info.Sha256);

    public static bool CanInteractiveInstall(UpdateInfo info, string appDir) =>
        IsDirectoryWritable(appDir)
        && Uri.TryCreate(info.DownloadUrl?.Trim(), UriKind.Absolute, out var uri)
        && IsValidArchiveUrl(uri);

    public static string SanitizeVersionFolder(string? raw)
    {
        var s = new string((raw ?? "latest").Select(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '-').ToArray()).Trim('-', '.');
        return string.IsNullOrEmpty(s) ? "latest" : s;
    }

    /// <summary>
    /// Verifies archive SHA-256 (when required or provided), extracts into destinationDir,
    /// and validates the extracted directory contains Chaka.exe and chaka-daemon.exe.
    /// </summary>
    public static string VerifyAndStageLocalZip(string archivePath, string? expectedSha256, string destinationDir, bool requireSha256 = true)
    {
        var actual = ComputeFileSha256(archivePath)
            ?? throw new InvalidDataException("Unable to read downloaded update archive.");
        var expected = expectedSha256?.Trim().ToLowerInvariant();
        if (requireSha256 && !IsValidSha256Hex(expected))
            throw new InvalidDataException("Automatic staging requires a valid SHA-256 checksum.");
        if (!string.IsNullOrEmpty(expected) && actual != expected)
            throw new InvalidDataException($"Update checksum mismatch (expected {expected[..Math.Min(12, expected.Length)]}, got {actual[..Math.Min(12, actual.Length)]}).");

        if (Directory.Exists(destinationDir))
            Directory.Delete(destinationDir, recursive: true);
        Directory.CreateDirectory(destinationDir);

        ZipFile.ExtractToDirectory(archivePath, destinationDir, overwriteFiles: true);

        // Locate root folder containing Chaka.exe (handles optional single top-level directory).
        var appRoot = FindAppRoot(destinationDir)
            ?? throw new InvalidDataException("Archive does not contain Chaka.exe and chaka-daemon.exe.");
        return appRoot;
    }

    private static string? FindAppRoot(string dir)
    {
        if (File.Exists(Path.Combine(dir, "Chaka.exe")) && File.Exists(Path.Combine(dir, "chaka-daemon.exe")))
            return dir;
        foreach (var sub in Directory.EnumerateDirectories(dir))
        {
            if (File.Exists(Path.Combine(sub, "Chaka.exe")) && File.Exists(Path.Combine(sub, "chaka-daemon.exe")))
                return sub;
        }
        return null;
    }
}
