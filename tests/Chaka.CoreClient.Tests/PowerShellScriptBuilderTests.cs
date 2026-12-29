using Chaka.CoreClient;
using Xunit;

namespace Chaka.CoreClient.Tests;

public sealed class PowerShellScriptBuilderTests
{
    [Fact]
    public void WriteScriptUtf8Bom_EmitsBomAndPreservesUnicodePaths()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"chaka-ps-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var scriptPath = Path.Combine(dir, "test.ps1");
            var content = "$p = 'C:\\Users\\测试用户\\Chaka\\chaka-daemon.exe'";
            PowerShellScriptBuilder.WriteScriptUtf8Bom(scriptPath, content);

            var raw = File.ReadAllBytes(scriptPath);
            Assert.True(raw.Length >= 3);
            Assert.Equal(0xEF, raw[0]);
            Assert.Equal(0xBB, raw[1]);
            Assert.Equal(0xBF, raw[2]);

            var decoded = File.ReadAllText(scriptPath, PowerShellScriptBuilder.Utf8WithBom);
            Assert.Equal(content, decoded);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void BuildInstallKernelServiceScript_IncludesSafetyChecksAndEscaping()
    {
        var script = PowerShellScriptBuilder.BuildInstallKernelServiceScript(
            serviceName: "ChakaKernelHelper",
            sourceBinary: @"C:\Users\O'Brien\测试\chaka-daemon.exe",
            destBinary: @"C:\ProgramData\Chaka\chaka-kernel-helper.exe",
            dataDir: @"C:\ProgramData\Chaka",
            pipePath: @"\\.\pipe\chaka-kernel",
            logPath: @"C:\Temp\helper.log");

        Assert.Contains(@"C:\Users\O''Brien\测试\chaka-daemon.exe", script);
        Assert.Contains("if ($LASTEXITCODE -eq 1060)", script);
        Assert.Contains("Start-Process -FilePath \"sc.exe\"", script);
        Assert.Contains("if ($proc.ExitCode -ne 0)", script);
        Assert.Contains("${dst}:", script);
        Assert.DoesNotContain("$dst:", script);
        Assert.Contains("Out-File -Encoding utf8 -FilePath $logPath", script);
        Assert.Contains("exit 1", script);
    }

    [Fact]
    public void BuildUninstallKernelServiceScript_WaitsForDeleteAndLogsFailures()
    {
        var script = PowerShellScriptBuilder.BuildUninstallKernelServiceScript(
            serviceName: "ChakaKernelHelper",
            destBinary: @"C:\ProgramData\Chaka\chaka-kernel-helper.exe",
            logPath: @"C:\Temp\uninstall.log");

        Assert.Contains("Get-Service -Name $svc", script);
        Assert.Contains("if ($LASTEXITCODE -eq 1060)", script);
        Assert.Contains("Remove-Item -Force -Path $dst", script);
        Assert.Contains("Out-File -Encoding utf8 -FilePath $logPath", script);
    }

    [Fact]
    public void BuildAppSwapScript_RetriesCopyAndRelaunches()
    {
        var script = PowerShellScriptBuilder.BuildAppSwapScript(
            processId: 4242,
            stagedDir: @"C:\Users\测试\AppData\Local\Chaka\Updates\0.2.1",
            targetDir: @"C:\Users\O'Brien\Apps\Chaka",
            exePath: @"C:\Users\O'Brien\Apps\Chaka\Chaka.exe");

        Assert.Contains("$procId = 4242", script);
        Assert.Contains("C:\\Users\\O''Brien\\Apps\\Chaka", script);
        Assert.Contains("for ($i = 0; $i -lt 15; $i++)", script);
        Assert.Contains("if ($copied)", script);
        Assert.Contains("Start-Process -FilePath $exe", script);
        Assert.Contains("$MyInvocation.MyCommand.Path", script);
        Assert.DoesNotContain("DisplayVersion", script);
    }

    [Fact]
    public void BuildAppSwapScript_UpdatesDisplayVersionOnlyWhenProvidedAndMatching()
    {
        var script = PowerShellScriptBuilder.BuildAppSwapScript(
            processId: 4242,
            stagedDir: @"C:\Temp\staged",
            targetDir: @"C:\Users\alice\AppData\Local\Programs\Chaka",
            exePath: @"C:\Users\alice\AppData\Local\Programs\Chaka\Chaka.exe",
            newVersion: "v0.1.1");

        Assert.Contains(PowerShellScriptBuilder.InstallerUninstallKeyPath, script);
        Assert.Contains("if ($loc.TrimEnd('\\') -ieq $target.TrimEnd('\\'))", script);
        Assert.Contains("-Name 'DisplayVersion' -Value '0.1.1'", script);
        Assert.DoesNotContain("-Value 'v0.1.1'", script);
    }
}
