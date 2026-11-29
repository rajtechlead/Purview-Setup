<#
.SYNOPSIS
    Builds the Windows EXE setup package for Purview Deployment & Governance Assistant.

.DESCRIPTION
    Publishes the WPF application, optionally signs the executable and setup package, then
    compiles installer/PurviewDeploymentGovernanceAssistant.iss with Inno Setup 6.
    The installer is per-user and installs to %LOCALAPPDATA%\Programs. User data lives in
    %LOCALAPPDATA%\PurviewGovernanceCopilot and is preserved on upgrade and uninstall.
    No MSI or portable package is produced by this script.

.PARAMETER Configuration
    Build configuration. Default Release.

.PARAMETER Version
    Four-part product version without a leading v. Default 1.0.0.

.PARAMETER SigningCertificate
    Optional path to a PFX. Signing is never required to build an installer.

.PARAMETER InnoSetupPath
    Optional path to ISCC.exe. Defaults to INNO_SETUP_HOME or Program Files (x86)\Inno Setup 6.

.EXAMPLE
    .\installer\build.ps1 -Version 1.0.0
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Version = '1.0.0',
    [string]$SigningCertificate,
    [string]$InnoSetupPath
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$publishDir = Join-Path $root 'artifacts\publish'
$dist = Join-Path $root 'dist'

if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Version '$Version' must look like 1.0.0 or 1.0.0.0."
}

if (-not $InnoSetupPath) {
    $InnoSetupPath = if ($env:INNO_SETUP_HOME) {
        Join-Path $env:INNO_SETUP_HOME 'ISCC.exe'
    } else {
        Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
    }
}

if (-not (Test-Path $InnoSetupPath)) {
    throw "ISCC.exe was not found at '$InnoSetupPath'. Install Inno Setup 6.3 or newer from https://jrsoftware.org/isdl.php or set INNO_SETUP_HOME."
}

Write-Host 'Publishing application...' -ForegroundColor Cyan
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
dotnet publish (Join-Path $root 'src\PurviewCopilot.UI\PurviewCopilot.UI.csproj') `
    -c $Configuration -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None -p:DebugSymbols=false `
    -o $publishDir

if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

$exe = Join-Path $publishDir 'PurviewGovernanceCopilot.exe'
if (-not (Test-Path $exe)) { throw "Published executable was not found at '$exe'." }

if ($SigningCertificate) {
    $signtool = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if (-not $signtool) { throw 'signtool.exe not found. Install the Windows SDK or omit -SigningCertificate.' }

    Write-Host 'Signing application executable...' -ForegroundColor Cyan
    & $signtool.Source sign /fd SHA256 /f $SigningCertificate `
        /tr http://timestamp.digicert.com /td SHA256 $exe
    if ($LASTEXITCODE -ne 0) { throw 'Executable signing failed.' }
}

Write-Host 'Compiling EXE installer with Inno Setup...' -ForegroundColor Cyan
& $InnoSetupPath "/DMyAppVersion=$Version" `
    (Join-Path $PSScriptRoot 'PurviewDeploymentGovernanceAssistant.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }

$installer = Join-Path $dist 'Purview-Deployment-Governance-Assistant-Setup.exe'
if (-not (Test-Path $installer)) { throw "Installer was not produced at '$installer'." }

if ($SigningCertificate) {
    Write-Host 'Signing setup package...' -ForegroundColor Cyan
    & (Get-Command signtool.exe).Source sign /fd SHA256 /f $SigningCertificate `
        /tr http://timestamp.digicert.com /td SHA256 $installer
    if ($LASTEXITCODE -ne 0) { throw 'Installer signing failed.' }
}

$hash = (Get-FileHash $installer -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$installer.sha256", "$hash  $(Split-Path $installer -Leaf)`n", [Text.Encoding]::ASCII)

Write-Host "Build complete." -ForegroundColor Green
Write-Host "  Installer: $installer"
Write-Host "  SHA-256:   $hash"
Write-Host '  Scope:     per-user; user data in %LOCALAPPDATA%\PurviewGovernanceCopilot is preserved.'
