# DouPard Windows 打包脚本
# 产物输出到 windows-dotnet/release/（已在 .gitignore 中排除）
param(
    [switch]$SelfContained,   # 免装 .NET 的 self-contained 发布（体积 ~150MB）
    [switch]$Zip,             # 额外压缩为 zip
    [switch]$Clean            # 先清理 release 目录
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path          # windows-dotnet/
$proj = Join-Path $root 'src\DouPard\DouPard.csproj'
$out  = Join-Path $root 'release'

if ($Clean) { Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue }
New-Item -ItemType Directory -Force -Path $out | Out-Null

Write-Host "==> Publishing DouPard (SelfContained=$SelfContained)..." -ForegroundColor Cyan

$args = @(
    'publish', $proj,
    '-c', 'Release',
    '-o', (Join-Path $out 'publish')
)
if ($SelfContained) {
    $args += @('-r', 'win-x64', '--self-contained', 'true', '-p:PublishSingleFile=true')
} else {
    $args += @('--self-contained', 'false')
}

& dotnet @args
if ($LASTEXITCODE -ne 0) { throw "publish failed (exit $LASTEXITCODE)" }

$appFile = Join-Path $out 'publish\DouPard.exe'
if (-not (Test-Path $appFile)) { throw "expected output not found: $appFile" }

Write-Host "==> Done: $appFile ($('{0:N1}' -f ((Get-Item $appFile).Length/1MB)) MB)" -ForegroundColor Green

if ($Zip) {
    $suffix = if ($SelfContained) { '-self-contained' } else { '' }
    $zipPath = Join-Path $out ("DouPard-win-x64" + $suffix + ".zip")
    Compress-Archive -Path (Join-Path $out 'publish\*') -DestinationPath $zipPath -Force
    Write-Host "==> Zip: $zipPath" -ForegroundColor Green
}