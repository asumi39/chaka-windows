using System.IO.Compression;
using Chaka.CoreClient;
using Xunit;

namespace Chaka.CoreClient.Tests;

public sealed class AppUpdaterTests
{
    [Fact]
    public void CanAutoStage_RequiresHttpsZipAndSha256()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"chaka-upd-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var validHash = new string('a', 64);
            var ok = new UpdateInfo(ProtocolV1.UpdateAvailable, "0.2.0", "0.3.0",
                DownloadUrl: "https://example.com/Chaka-0.3.0-windows-amd64.zip", Sha256: validHash);
            Assert.True(AppUpdaterCore.CanAutoStage(ok, dir));

            var noHash = ok with { Sha256 = null };
            Assert.False(AppUpdaterCore.CanAutoStage(noHash, dir));
            Assert.True(AppUpdaterCore.CanInteractiveInstall(noHash, dir));

            var http = ok with { DownloadUrl = "http://example.com/Chaka-0.3.0.zip" };
            Assert.False(AppUpdaterCore.CanAutoStage(http, dir));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void VerifyAndStageLocalZip_ChecksHashAndExtractsBundle()
    {
        var root = Path.Combine(Path.GetTempPath(), $"chaka-zip-{Guid.NewGuid():N}");
        var payloadDir = Path.Combine(root, "payload");
        Directory.CreateDirectory(payloadDir);
        try
        {
            File.WriteAllText(Path.Combine(payloadDir, "Chaka.exe"), "app");
            File.WriteAllText(Path.Combine(payloadDir, "chaka-daemon.exe"), "daemon");

            var zipPath = Path.Combine(root, "update.zip");
            ZipFile.CreateFromDirectory(payloadDir, zipPath);
            var realHash = AppUpdaterCore.ComputeFileSha256(zipPath)!;
            var badHash = new string('f', 64);
            var dest = Path.Combine(root, "staged");

            Assert.Throws<InvalidDataException>(() =>
                AppUpdaterCore.VerifyAndStageLocalZip(zipPath, badHash, dest));

            var stagedRoot = AppUpdaterCore.VerifyAndStageLocalZip(zipPath, realHash, dest);
            Assert.True(File.Exists(Path.Combine(stagedRoot, "Chaka.exe")));
            Assert.True(File.Exists(Path.Combine(stagedRoot, "chaka-daemon.exe")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
