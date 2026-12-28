param(
  [string]$Version = "0.2.0",
  [string]$Configuration = "Release",
  [string]$CoreDir = "..\chaka-core"
)

$ErrorActionPreference = "Stop"
$RepoDir = Resolve-Path (Join-Path $PSScriptRoot "..")
$AppProj = Join-Path $RepoDir "src\Chaka.App\Chaka.App.csproj"
$DaemonOut = Join-Path $RepoDir "src\Chaka.App\chaka-daemon.exe"
$PublishDir = Join-Path $RepoDir "build\Chaka-windows-amd64"
$DistDir = Join-Path $RepoDir "dist"

Write-Host "==> Building chaka-daemon.exe (mihomo + with_gvisor)..."
Push-Location (Resolve-Path $CoreDir)
try {
  $env:GOOS = "windows"
  $env:GOARCH = "amd64"
  $env:CGO_ENABLED = "0"
  go build -tags with_gvisor -trimpath -ldflags "-s -w -H=windowsgui" -o $DaemonOut ./cmd/chaka-daemon
} finally {
  Pop-Location
}

Write-Host "==> Running Chaka.CoreClient unit tests..."
dotnet test (Join-Path $RepoDir "tests\Chaka.CoreClient.Tests\Chaka.CoreClient.Tests.csproj") -c $Configuration

Write-Host "==> Publishing Chaka.App ($Configuration, win-x64)..."
if (Test-Path $PublishDir) { Remove-Item -Recurse -Force $PublishDir }
dotnet publish $AppProj -c $Configuration -r win-x64 --self-contained true -p:Version=$Version -o $PublishDir

New-Item -ItemType Directory -Force -Path $DistDir | Out-Null
$ZipPath = Join-Path $DistDir "Chaka-$Version-windows-amd64.zip"
if (Test-Path $ZipPath) { Remove-Item -Force $ZipPath }
Compress-Archive -Path "$PublishDir\*" -DestinationPath $ZipPath -CompressionLevel Optimal

$Hash = (Get-FileHash -Algorithm SHA256 -Path $ZipPath).Hash.ToLowerInvariant()
Set-Content -Path (Join-Path $DistDir "SHA256SUMS.txt") -Value "$Hash  Chaka-$Version-windows-amd64.zip" -Encoding Ascii

Write-Host "==> Built $ZipPath (SHA256: $Hash)"
