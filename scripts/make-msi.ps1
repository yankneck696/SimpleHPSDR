# Build the MSI for the IC-765 style panel: scripts\make-msi.cmd runs this.
# Needs Windows and the .NET 10 SDK; it fetches WiX (the MSI builder) itself.
# Output: artifacts\SimpleHPSDR-IC765-<version>-win-x64.msi
#
# As make-windows.sh, but with no Bash: the app and its engine, self-contained,
# so the PC it is installed on needs no .NET. The optional DRM decoder and the
# simplersp driver are left out (they need Rust and MinGW): RTL-SDRs work as
# ever, and an SDRplay RSP needs SDRplay's own API installed.
param(
    [string]$EngineVersion = '2.0.68-simplehpsdr.70',
    [string]$WixVersion = '5.0.2'
)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$root = (Get-Location).Path
$rid = 'win-x64'
$engineSource = Join-Path $root 'external/station-engine'

function Invoke-Tool([string]$What, [string]$Exe, [string[]]$Arguments) {
    Write-Host "== $What"
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$What failed (exit code $LASTEXITCODE)." }
}

try {
    $version = ([xml](Get-Content (Join-Path $root 'src/SimpleHPSDR/SimpleHPSDR.csproj') -Raw)).SelectSingleNode('//Version').InnerText
    $out = Join-Path $root 'artifacts/msi'
    $app = Join-Path $out 'app'
    $engine = Join-Path $app 'engine'
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    New-Item $engine -ItemType Directory -Force | Out-Null

    Invoke-Tool 'app' 'dotnet' @('publish', (Join-Path $root 'src/SimpleHPSDR/SimpleHPSDR.csproj'),
        '-c', 'Release', '-r', $rid, '--self-contained', 'true', '-p:UseAppHost=true', '-o', $app)
    Invoke-Tool 'radio engine' 'dotnet' @('publish', (Join-Path $engineSource 'StationEngine/StationEngine.csproj'),
        '-c', 'Release', '-r', $rid, "-p:Version=$EngineVersion", '-p:IncludeSimpleRsp=false', '--self-contained', 'true', '-o', $engine)

    # Other platforms' native libraries, and what is only for development.
    $runtimes = Join-Path $engine 'runtimes'
    if (Test-Path $runtimes) { Get-ChildItem $runtimes -Directory | Where-Object Name -ne $rid | Remove-Item -Recurse -Force }
    Get-ChildItem $app -Recurse -File | Where-Object { $_.Extension -eq '.pdb' -or $_.Name -like 'onnxruntime*.lib' } | Remove-Item -Force

    # The engine's audio and DSP libraries need the Visual C++ runtime.
    # Microsoft allows shipping these beside the program.
    foreach ($dll in 'vcruntime140.dll', 'vcruntime140_1.dll', 'msvcp140.dll') {
        $from = "$env:SystemRoot/System32/$dll"
        if (Test-Path $from) { Copy-Item $from $engine }
        else { Write-Warning "$dll isn't on this PC. If the engine doesn't start, install Microsoft's Visual C++ runtime (x64)." }
    }

    # The licences that must travel with the program.
    $licenses = Join-Path $app 'licenses'
    New-Item (Join-Path $licenses 'engine') -ItemType Directory -Force | Out-Null
    Copy-Item (Join-Path $root 'LICENSE') (Join-Path $licenses 'SimpleHPSDR-LICENSE')
    foreach ($file in 'LICENSE', 'LICENSE.GPL-2.0', 'ATTRIBUTIONS.md', 'THIRD-PARTY-NOTICES.md', 'RADE-LGPL-SECTION-3-NOTICE.md') {
        Copy-Item (Join-Path $engineSource $file) (Join-Path $licenses 'engine')
    }
    Copy-Item (Join-Path $engineSource 'THIRD-PARTY-LICENSES') (Join-Path $licenses 'engine') -Recurse

    foreach ($file in 'SimpleHPSDR.exe', 'engine/StationEngine.exe') {
        if (-not (Test-Path (Join-Path $app $file))) { throw "The build left out $file." }
    }

    # WiX, kept in artifacts so nothing is installed on the PC.
    $tools = Join-Path $root 'artifacts/tools'
    $wix = Join-Path $tools 'wix.exe'
    if (-not (Test-Path $wix)) {
        Invoke-Tool 'fetching WiX' 'dotnet' @('tool', 'install', 'wix', '--version', $WixVersion, '--tool-path', $tools)
    }
    # WiX 5 is built for .NET 6; let it run on the .NET that is here.
    $env:DOTNET_ROLL_FORWARD = 'Major'
    $msi = Join-Path $root "artifacts/SimpleHPSDR-IC765-$version-$rid.msi"
    Invoke-Tool 'MSI' $wix @('build', (Join-Path $PSScriptRoot 'windows-msi.wxs'), '-arch', 'x64',
        '-d', "AppVersion=$version", '-d', "IconFile=$(Join-Path $root 'src/SimpleHPSDR/Assets/icon.ico')",
        '-bindpath', "app=$app", '-pdbtype', 'none', '-o', $msi)

    $size = [math]::Round((Get-Item $msi).Length / 1MB)
    Write-Host ''
    Write-Host "MSI ready ($size MB): $msi" -ForegroundColor Green
}
catch {
    Write-Host ''
    Write-Host "No MSI: $_" -ForegroundColor Red
    exit 1
}
