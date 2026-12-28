param(
  [string]$Version = "0.2.0",
  [string]$Configuration = "Release",
  [ValidateSet("amd64", "arm64", "all")]
  [string]$Arch = "all",
  [string]$CoreDir = "..\chaka-core"
)

$ErrorActionPreference = "Stop"
$RepoDir = Resolve-Path (Join-Path $PSScriptRoot "..")
$AppProj = Join-Path $RepoDir "src\Chaka.App\Chaka.App.csproj"
$DaemonOut = Join-Path $RepoDir "src\Chaka.App\chaka-daemon.exe"
$DistDir = Join-Path $RepoDir "dist"

function Get-PeMachine([string]$Path) {
  $bytes = [System.IO.File]::ReadAllBytes($Path)
  $peOffset = [BitConverter]::ToUInt32($bytes, 0x3C)
  return [BitConverter]::ToUInt16($bytes, [int]$peOffset + 4)
}

Write-Host "==> Running Chaka.CoreClient unit tests..."
dotnet test (Join-Path $RepoDir "tests\Chaka.CoreClient.Tests\Chaka.CoreClient.Tests.csproj") -c $Configuration

$targets = @(
  @{ Arch = "amd64"; Platform = "x64";   Rid = "win-x64";   PeMachine = 0x8664 },
  @{ Arch = "arm64"; Platform = "ARM64"; Rid = "win-arm64"; PeMachine = 0xAA64 }
)
if ($Arch -ne "all") {
  $targets = $targets | Where-Object { $_.Arch -eq $Arch }
}

New-Item -ItemType Directory -Force -Path $DistDir | Out-Null
$sumLines = New-Object System.Collections.Generic.List[string]

foreach ($t in $targets) {
  $a = $t.Arch
  $platform = $t.Platform
  $rid = $t.Rid
  $expectedPe = [uint16]$t.PeMachine
  $publishDir = Join-Path $RepoDir "build\Chaka-windows-$a"

  Write-Host "==> Building chaka-daemon.exe ($a, mihomo + with_gvisor)..."
  Push-Location (Resolve-Path $CoreDir)
  try {
    $env:GOOS = "windows"
    $env:GOARCH = $a
    $env:CGO_ENABLED = "0"
    go build -tags with_gvisor -trimpath -ldflags "-s -w -H=windowsgui" -o $DaemonOut ./cmd/chaka-daemon
    if ($LASTEXITCODE -ne 0) { throw "go build failed for windows/$a" }
  } finally {
    Pop-Location
  }

  Write-Host "==> Publishing Chaka.App ($Configuration, $rid, Platform=$platform)..."
  if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }
  dotnet restore $AppProj -r $rid -p:Platform=$platform
  if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed for $rid" }
  msbuild $AppProj /t:Publish /p:Configuration=$Configuration /p:Platform=$platform /p:RuntimeIdentifier=$rid /p:SelfContained=true /p:Version=$Version /p:PublishDir="$publishDir\" /m
  if ($LASTEXITCODE -ne 0) { throw "msbuild publish failed for $rid" }

  foreach ($bin in @("Chaka.exe", "chaka-daemon.exe")) {
    $binPath = Join-Path $publishDir $bin
    $actualPe = Get-PeMachine $binPath
    if ($actualPe -ne $expectedPe) {
      throw "PE machine mismatch for $bin ($a): expected 0x$($expectedPe.ToString('X4')), got 0x$($actualPe.ToString('X4'))"
    }
    Write-Host "    Verified $bin PE machine = 0x$($actualPe.ToString('X4'))"
  }
  $priPath = Join-Path $publishDir "resources.pri"
  if (-not (Test-Path $priPath)) {
    throw "Missing required WinUI resource index: $priPath"
  }
  Write-Host "    Verified resources.pri ($((Get-Item $priPath).Length) bytes)"

  $zipName = "Chaka-$Version-windows-$a.zip"
  $zipPath = Join-Path $DistDir $zipName
  if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
  Compress-Archive -Path "$publishDir\*" -DestinationPath $zipPath -CompressionLevel Optimal

  $hash = (Get-FileHash -Algorithm SHA256 -Path $zipPath).Hash.ToLowerInvariant()
  $sumLines.Add("$hash  $zipName")
  Write-Host "==> Built $zipPath (SHA256: $hash)"
}

$sumsPath = Join-Path $DistDir "SHA256SUMS.txt"
[System.IO.File]::WriteAllText($sumsPath, ($sumLines -join "`n") + "`n", [System.Text.UTF8Encoding]::new($false))
Write-Host "==> Wrote $sumsPath"
