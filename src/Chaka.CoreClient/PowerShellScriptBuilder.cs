using System.Text;

namespace Chaka.CoreClient;

/// <summary>
/// Generates Windows PowerShell 5.1-safe scripts for privileged ChakaKernelHelper
/// SCM service management and in-place app updates. Always writes UTF-8 with BOM
/// so Windows PowerShell 5.1 preserves non-ASCII (e.g. CJK) paths.
/// </summary>
public static class PowerShellScriptBuilder
{
    public static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);

    public static void WriteScriptUtf8Bom(string path, string content) =>
        File.WriteAllText(path, content, Utf8WithBom);

    public static string EscapeSingleQuoted(string value) => value.Replace("'", "''");

    public static string EscapeDoubleQuotedForScExe(string value) =>
        value.Replace("\"", "\\\"");

    public static string BuildInstallKernelServiceScript(
        string serviceName,
        string sourceBinary,
        string destBinary,
        string dataDir,
        string pipePath,
        string logPath)
    {
        var svcEsc = EscapeSingleQuoted(serviceName);
        var srcEsc = EscapeSingleQuoted(sourceBinary);
        var dstEsc = EscapeSingleQuoted(destBinary);
        var dataEsc = EscapeSingleQuoted(dataDir);
        var pipeEsc = EscapeSingleQuoted(pipePath);
        var logEsc = EscapeSingleQuoted(logPath);

        return $$"""
            $ErrorActionPreference = 'Stop'
            $svc = '{{svcEsc}}'
            $src = '{{srcEsc}}'
            $dst = '{{dstEsc}}'
            $dataDir = '{{dataEsc}}'
            $pipe = '{{pipeEsc}}'
            $logPath = '{{logEsc}}'

            try {
              # Stop existing service and wait up to 8s for full stop.
              $existing = Get-Service -Name $svc -ErrorAction SilentlyContinue
              if ($existing) {
                sc.exe stop $svc | Out-Null
                for ($i = 0; $i -lt 40; $i++) {
                  $cur = Get-Service -Name $svc -ErrorAction SilentlyContinue
                  if (-not $cur -or $cur.Status -eq 'Stopped') { break }
                  Start-Sleep -Milliseconds 200
                }
                # Delete and wait until query returns 1060 (service does not exist) to avoid error 1072.
                sc.exe delete $svc | Out-Null
                for ($i = 0; $i -lt 40; $i++) {
                  sc.exe query $svc | Out-Null
                  if ($LASTEXITCODE -eq 1060) { break }
                  Start-Sleep -Milliseconds 200
                }
              }

              New-Item -ItemType Directory -Force -Path $dataDir | Out-Null

              # Copy binary with retry loop in case the old helper process is releasing its lock.
              $copied = $false
              $lastCopyErr = $null
              for ($i = 0; $i -lt 10; $i++) {
                try {
                  Copy-Item -Force -Path $src -Destination $dst
                  $copied = $true
                  break
                } catch {
                  $lastCopyErr = $_
                  Start-Sleep -Milliseconds 300
                }
              }
              if (-not $copied) {
                throw "Failed to copy kernel helper binary to ${dst}: $lastCopyErr"
              }

              # Invoke sc.exe via Start-Process so PowerShell 5.1 does not strip inner quotes in binPath=.
              $binPathValue = "`"$dst`" --kernel-helper --socket `"$pipe`" --data-dir `"$dataDir`""
              $scCreateArgs = "create $svc binPath= `"$($binPathValue.Replace('"', '\"'))`" start= auto DisplayName= `"Chaka TUN Kernel Helper`""
              $proc = Start-Process -FilePath "sc.exe" -ArgumentList $scCreateArgs -NoNewWindow -Wait -PassThru
              if ($proc.ExitCode -ne 0) {
                throw "sc.exe create failed with exit code $($proc.ExitCode)"
              }

              sc.exe failure $svc reset= 86400 actions= restart/3000/restart/5000/restart/10000 | Out-Null
              sc.exe start $svc | Out-Null
              if ($LASTEXITCODE -ne 0) {
                throw "sc.exe start failed with exit code $LASTEXITCODE"
              }
            } catch {
              try {
                $_ | Out-String | Out-File -Encoding utf8 -FilePath $logPath
              } catch { }
              exit 1
            }
            """;
    }

    public static string BuildUninstallKernelServiceScript(
        string serviceName,
        string destBinary,
        string logPath)
    {
        var svcEsc = EscapeSingleQuoted(serviceName);
        var dstEsc = EscapeSingleQuoted(destBinary);
        var logEsc = EscapeSingleQuoted(logPath);

        return $$"""
            $ErrorActionPreference = 'Stop'
            $svc = '{{svcEsc}}'
            $dst = '{{dstEsc}}'
            $logPath = '{{logEsc}}'

            try {
              $existing = Get-Service -Name $svc -ErrorAction SilentlyContinue
              if ($existing) {
                sc.exe stop $svc | Out-Null
                for ($i = 0; $i -lt 40; $i++) {
                  $cur = Get-Service -Name $svc -ErrorAction SilentlyContinue
                  if (-not $cur -or $cur.Status -eq 'Stopped') { break }
                  Start-Sleep -Milliseconds 200
                }
                sc.exe delete $svc | Out-Null
                for ($i = 0; $i -lt 40; $i++) {
                  sc.exe query $svc | Out-Null
                  if ($LASTEXITCODE -eq 1060) { break }
                  Start-Sleep -Milliseconds 200
                }
              }

              for ($i = 0; $i -lt 10; $i++) {
                if (-not (Test-Path $dst)) { break }
                try {
                  Remove-Item -Force -Path $dst
                  break
                } catch {
                  Start-Sleep -Milliseconds 300
                }
              }
            } catch {
              try {
                $_ | Out-String | Out-File -Encoding utf8 -FilePath $logPath
              } catch { }
              exit 1
            }
            """;
    }

    public const string InstallerUninstallKeyPath = @"HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{7D8E5A2C-9C64-4B73-9F6A-3E1B24C6F1A8}_is1";

    public static string BuildAppSwapScript(
        int processId,
        string stagedDir,
        string targetDir,
        string exePath,
        string? newVersion = null)
    {
        var stagedEsc = EscapeSingleQuoted(stagedDir);
        var targetEsc = EscapeSingleQuoted(targetDir);
        var exeEsc = EscapeSingleQuoted(exePath);

        var displayVersionBlock = "";
        var normalizedVersion = newVersion?.Trim().TrimStart('v', 'V');
        if (!string.IsNullOrWhiteSpace(normalizedVersion))
        {
            var uninstallKeyEsc = EscapeSingleQuoted(InstallerUninstallKeyPath);
            var versionEsc = EscapeSingleQuoted(normalizedVersion);
            displayVersionBlock = $$"""

                try {
                  $uninstKey = '{{uninstallKeyEsc}}'
                  if (Test-Path $uninstKey) {
                    $props = Get-ItemProperty -Path $uninstKey -ErrorAction SilentlyContinue
                    $loc = if ($props -and $props.InstallLocation) { [string]$props.InstallLocation } else { '' }
                    if ($loc.TrimEnd('\') -ieq $target.TrimEnd('\')) {
                      Set-ItemProperty -Path $uninstKey -Name 'DisplayVersion' -Value '{{versionEsc}}' -ErrorAction SilentlyContinue
                    }
                  }
                } catch { }
              """;
        }

        return $$"""
            $ErrorActionPreference = 'Stop'
            $procId = {{processId}}
            $staged = '{{stagedEsc}}'
            $target = '{{targetEsc}}'
            $exe = '{{exeEsc}}'

            for ($i = 0; $i -lt 150; $i++) {
              if (-not (Get-Process -Id $procId -ErrorAction SilentlyContinue)) { break }
              Start-Sleep -Milliseconds 100
            }

            $copied = $false
            for ($i = 0; $i -lt 15; $i++) {
              try {
                Copy-Item -Recurse -Force -Path "$staged\*" -Destination "$target\"
                $copied = $true
                break
              } catch {
                Start-Sleep -Milliseconds 400
              }
            }

            if ($copied) {
              Remove-Item -Recurse -Force -ErrorAction SilentlyContinue -Path $staged{{displayVersionBlock}}
            }
            Start-Process -FilePath $exe
            Remove-Item -Force -ErrorAction SilentlyContinue -Path $MyInvocation.MyCommand.Path
            """;
    }
}
