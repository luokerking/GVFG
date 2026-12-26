[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$SkipTests,
    [switch]$Publish,
    [switch]$Package,
    [switch]$NoRestore,
    [string]$RestoreSource = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

# Use the repository-local portable SDK when one has been bootstrapped into
# .tools (it is gitignored). Otherwise use the SDK available on PATH.
$localDotnet = Join-Path $root '.tools\dotnet\dotnet.exe'
$dotnet = if (Test-Path $localDotnet) { $localDotnet } else { 'dotnet' }

$env:MSBUILDDISABLENODEREUSE = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

function Invoke-Dotnet {
    param([string[]]$Arguments)
    & $dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
    }
}

if (-not $NoRestore) {
    $restoreArgs = @('restore', 'GVFG.sln', '--nologo', '-v', 'minimal', '-m:1')
    if ($RestoreSource) {
        $restoreArgs += @('--source', (Resolve-Path $RestoreSource).Path)
    }
    Invoke-Dotnet -Arguments $restoreArgs
}

Invoke-Dotnet -Arguments @('build', 'GVFG.sln', '--no-restore', '--nologo', '-v', 'minimal', '-m:1', '-c', $Configuration)

if (-not $SkipTests) {
    $testDll = Join-Path $root "tests\Gvfg.Core.Tests\bin\$Configuration\net10.0-windows\Gvfg.Core.Tests.dll"
    & $dotnet $testDll
    if ($LASTEXITCODE -ne 0) {
        throw "Tests failed with exit code $LASTEXITCODE."
    }
}

if ($Publish -or $Package) {
    $publishDirectory = Join-Path $root 'dist\GVFG'
    $runningFromPublish = Get-Process -Name GVFG -ErrorAction SilentlyContinue | Where-Object {
        $_.Path -and $_.Path.StartsWith((Join-Path $publishDirectory 'GVFG.exe'), [StringComparison]::OrdinalIgnoreCase)
    }
    if ($runningFromPublish) {
        throw "GVFG is running from $publishDirectory. Exit it from the tray (or close it) before publishing again."
    }
    if (Test-Path $publishDirectory) { Remove-Item -Recurse -Force $publishDirectory }
    $publishArgs = @(
        'publish', 'src\Gvfg.App\Gvfg.App.csproj',
        '--nologo', '-v', 'minimal', '-m:1',
        '-c', $Configuration,
        '-r', 'win-x64',
        '--self-contained', 'true',
        '-p:PublishSingleFile=true',
        # Keep native libraries beside the exe. A fully self-extracting single file
        # has to unpack to %TEMP% before any app code runs, which fails silently on
        # locked-down or sandboxed Windows accounts where TEMP is not writable.
        '-p:IncludeNativeLibrariesForSelfExtract=false',
        '-p:EnableCompressionInSingleFile=false',
        '-p:DebugType=None',
        '-p:DebugSymbols=false',
        '-o', $publishDirectory
    )
    if ($NoRestore) {
        $publishArgs += '--no-restore'
    }
    elseif ($RestoreSource) {
        $publishArgs += @('--source', (Resolve-Path $RestoreSource).Path)
    }
    Invoke-Dotnet -Arguments $publishArgs
}

if ($Package) {
    [xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
    $version = $props.Project.PropertyGroup.Version
    if (-not $version) { $version = '0.0.0' }
    $releaseDirectory = Join-Path $root "dist\release\GVFG-v$version-win-x64"
    if (Test-Path $releaseDirectory) { Remove-Item -Recurse -Force $releaseDirectory }
    New-Item -ItemType Directory -Force -Path $releaseDirectory | Out-Null

    Get-ChildItem (Join-Path $root 'dist\GVFG') -File | Copy-Item -Destination $releaseDirectory
    Copy-Item (Join-Path $root 'LICENSE') $releaseDirectory
    Copy-Item (Join-Path $root 'THIRD-PARTY-NOTICES.md') $releaseDirectory
    Copy-Item (Join-Path $root 'packaging\QUICKSTART.txt') $releaseDirectory

    $zipPath = Join-Path $root "dist\GVFG-v$version-win-x64.zip"
    if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
    Compress-Archive -Path (Join-Path $releaseDirectory '*') -DestinationPath $zipPath
    $hash = (Get-FileHash -Algorithm SHA256 $zipPath).Hash.ToLowerInvariant()
    Set-Content -Path (Join-Path $root "dist\GVFG-v$version-win-x64.zip.sha256") -Value "$hash  GVFG-v$version-win-x64.zip" -Encoding ASCII
    Write-Host "Created $zipPath ($([math]::Round((Get-Item $zipPath).Length / 1MB, 1)) MB)"
    Write-Host "SHA-256: $hash"
}
