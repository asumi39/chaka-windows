param(
  [string]$Version = "0.2.1",
  [string]$AppId = $(if ($env:CHAKA_BUNDLE_ID) { $env:CHAKA_BUNDLE_ID } else { "xyz.asumi.chaka" }),
  [string]$Configuration = "Release",
  [ValidateSet("amd64", "arm64", "all")]
  [string]$Arch = "all",
  [string]$CoreDir = "..\chaka-core",
  [switch]$SkipInstaller
)

$ErrorActionPreference = "Stop"
$RepoDir = Resolve-Path (Join-Path $PSScriptRoot "..")
$AppProj = Join-Path $RepoDir "src\Chaka.App\Chaka.App.csproj"
$DaemonOut = Join-Path $RepoDir "src\Chaka.App\chaka-daemon.exe"
$CliOut = Join-Path $RepoDir "src\Chaka.App\chaka-cli.exe"
$InstallerIss = Join-Path $RepoDir "installer\chaka.iss"
$DistDir = Join-Path $RepoDir "dist"

function Get-PeMachine([string]$Path) {
  $bytes = [System.IO.File]::ReadAllBytes($Path)
  $peOffset = [BitConverter]::ToUInt32($bytes, 0x3C)
  return [BitConverter]::ToUInt16($bytes, [int]$peOffset + 4)
}

function Find-Iscc {
  $candidates = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles}\Inno Setup 6\ISCC.exe"
  )
  foreach ($c in $candidates) {
    if ($c -and (Test-Path $c)) { return $c }
  }
  $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
  if ($cmd) { return $cmd.Source }
  return $null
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

$iscc = $null
if (-not $SkipInstaller) {
  $iscc = Find-Iscc
  if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) not found. Install Inno Setup 6 or pass -SkipInstaller."
  }
  Write-Host "==> Using ISCC: $iscc"
}

New-Item -ItemType Directory -Force -Path $DistDir | Out-Null
$installerSums = New-Object System.Collections.Generic.List[string]
$portableSums = New-Object System.Collections.Generic.List[string]

foreach ($t in $targets) {
  $a = $t.Arch
  $platform = $t.Platform
  $rid = $t.Rid
  $expectedPe = [uint16]$t.PeMachine
  $publishDir = Join-Path $RepoDir "build\Chaka-windows-$a"

  Write-Host "==> Building chaka-daemon.exe & chaka-cli.exe ($a, mihomo + with_gvisor)..."
  Push-Location (Resolve-Path $CoreDir)
  try {
    $env:GOOS = "windows"
    $env:GOARCH = $a
    $env:CGO_ENABLED = "0"
    go build -tags with_gvisor -trimpath -ldflags "-s -w -H=windowsgui" -o $DaemonOut ./cmd/chaka-daemon
    if ($LASTEXITCODE -ne 0) { throw "go build chaka-daemon failed for windows/$a" }
    go build -trimpath -ldflags "-s -w" -o $CliOut ./cmd/chaka-cli
    if ($LASTEXITCODE -ne 0) { throw "go build chaka-cli failed for windows/$a" }
  } finally {
    Pop-Location
  }

  Write-Host "==> Publishing Chaka.App ($Configuration, $rid, Platform=$platform)..."
  if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }
  dotnet restore $AppProj -r $rid -p:Platform=$platform
  if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed for $rid" }
  msbuild $AppProj /t:Publish /p:Configuration=$Configuration /p:Platform=$platform /p:RuntimeIdentifier=$rid /p:SelfContained=true /p:Version=$Version /p:AssemblyVersion="$Version.0" /p:FileVersion="$Version.0" /p:InformationalVersion=$Version /p:ChakaAppId=$AppId /p:PublishDir="$publishDir\" /m
  if ($LASTEXITCODE -ne 0) { throw "msbuild publish failed for $rid" }

  foreach ($bin in @("Chaka.exe", "chaka-daemon.exe", "chaka-cli.exe")) {
    $binPath = Join-Path $publishDir $bin
    if (-not (Test-Path $binPath)) { throw "Missing required binary: $binPath" }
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

  $zipName = "Chaka-$Version-windows-$a-portable.zip"
  $zipPath = Join-Path $DistDir $zipName
  if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
  Compress-Archive -Path "$publishDir\*" -DestinationPath $zipPath -CompressionLevel Optimal

  $zipHash = (Get-FileHash -Algorithm SHA256 -Path $zipPath).Hash.ToLowerInvariant()
  $portableSums.Add("$zipHash  $zipName")
  Write-Host "==> Built $zipPath (SHA256: $zipHash)"

  if (-not $SkipInstaller) {
    $setupName = "Chaka-$Version-windows-$a-setup.exe"
    $setupPath = Join-Path $DistDir $setupName
    if (Test-Path $setupPath) { Remove-Item -Force $setupPath }
    Write-Host "==> Building installer $setupName..."
    & $iscc "/DMyAppVersion=$Version" "/DMyAppUserModelId=$AppId" "/DMyArch=$a" "/DMySourceDir=$publishDir" "/DMyOutputDir=$DistDir" $InstallerIss
    if ($LASTEXITCODE -ne 0) { throw "ISCC failed for $a" }
    if (-not (Test-Path $setupPath)) { throw "Expected installer missing: $setupPath" }

    $setupHash = (Get-FileHash -Algorithm SHA256 -Path $setupPath).Hash.ToLowerInvariant()
    $installerSums.Add("$setupHash  $setupName")
    Write-Host "==> Built $setupPath (SHA256: $setupHash)"
  }
}

$sumLines = New-Object System.Collections.Generic.List[string]
$sumLines.AddRange($installerSums)
$sumLines.AddRange($portableSums)
$sumsPath = Join-Path $DistDir "SHA256SUMS.txt"
[System.IO.File]::WriteAllText($sumsPath, ($sumLines -join "`n") + "`n", [System.Text.UTF8Encoding]::new($false))
Write-Host "==> Wrote $sumsPath"
