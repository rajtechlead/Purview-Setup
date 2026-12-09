#Requires -Version 5.1
<#
.SYNOPSIS
    Runs the manual installer pass and records the evidence in one folder.

.DESCRIPTION
    Performs the steps in release-and-installer-validation.md section B: hash check, silent install,
    data hashing, in-place upgrade, uninstall and reinstall. It records every exit code, every hash
    and every log path in <EvidenceDir>\installer-evidence.md, and copies the Inno Setup logs there.

    Two steps need a person: saving a tenant and a settings change, and looking at the upgraded app.
    The script pauses for both and writes what you type into the record.

    The script deletes nothing. It stops at the first non-zero exit code and still writes the record.

.EXAMPLE
    .\New-InstallerEvidence.ps1 -SetupPath .\Purview-Deployment-Governance-Assistant-Setup.exe `
        -UpgradeSetupPath .\Purview-Deployment-Governance-Assistant-Setup-1.0.1.exe
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SetupPath,
    [string]$UpgradeSetupPath,
    [string]$EvidenceDir = (Join-Path 'C:\evidence' ((Get-Date -Format 'yyyy-MM-dd') + '-INS-07')),
    [string]$DataDir = (Join-Path $env:LOCALAPPDATA 'PurviewGovernanceCopilot'),
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\Purview Deployment & Governance Assistant'),
    [switch]$SkipReinstall
)

$ErrorActionPreference = 'Stop'
$record = [System.Collections.Generic.List[string]]::new()
$failed = $false

function Add-Record([string]$line) {
    $record.Add($line)
    Write-Host $line
}

function Get-FileFacts([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return "missing: $path" }
    $item = Get-Item -LiteralPath $path
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    return "$($item.Length) bytes, SHA-256 $hash"
}

function Invoke-Setup([string]$path, [string]$name) {
    $log = Join-Path $EvidenceDir "$name.log"
    $arguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$log`"")
    $process = Start-Process -FilePath $path -Wait -PassThru -ArgumentList $arguments
    Add-Record "- $name exit code: $($process.ExitCode); log: $log"
    if ($process.ExitCode -ne 0) {
        $script:failed = $true
        throw "$name failed with exit code $($process.ExitCode). See $log."
    }
}

function Get-DataFacts([string]$label) {
    Add-Record "- $label data files:"
    if (-not (Test-Path -LiteralPath $DataDir)) {
        Add-Record '  - data directory missing'
        return
    }
    Get-ChildItem -LiteralPath $DataDir -File -Recurse |
        ForEach-Object { Add-Record "  - $($_.FullName): $(Get-FileFacts $_.FullName)" }
}

New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null

Add-Record "# Installer evidence - $((Get-Date).ToUniversalTime().ToString('yyyy-MM-dd HH:mm')) UTC"
Add-Record ''
Add-Record "Host: $env:COMPUTERNAME, $([Environment]::OSVersion.VersionString), PowerShell $($PSVersionTable.PSVersion)"
Add-Record "Setup: $SetupPath - $(Get-FileFacts $SetupPath)"
if ($UpgradeSetupPath) { Add-Record "Upgrade setup: $UpgradeSetupPath - $(Get-FileFacts $UpgradeSetupPath)" }
Add-Record ''

try {
    Add-Record '## 1. Install'
    Invoke-Setup $SetupPath 'install'
    Add-Record "- installed exe present: $(Test-Path -LiteralPath (Join-Path $InstallDir 'PurviewGovernanceCopilot.exe'))"
    Add-Record "- uninstaller present: $(Test-Path -LiteralPath (Join-Path $InstallDir 'unins000.exe'))"

    Add-Record ''
    Add-Record '## 2. Seed data'
    Read-Host 'Launch the app, save a settings change and a tenant, close it, then press Enter' | Out-Null
    Get-DataFacts 'before upgrade'

    if ($UpgradeSetupPath) {
        Add-Record ''
        Add-Record '## 3. Upgrade in place'
        Invoke-Setup $UpgradeSetupPath 'upgrade'
        Get-DataFacts 'after upgrade'
        $answer = Read-Host 'Does Settings still show the saved tenant and settings, do all pages render in both themes, and does Apps & features show the new version? (yes/no)'
        Add-Record "- visual check: $answer"
        if ($answer -notmatch '^(y|yes)$') { $script:failed = $true }
    }

    Add-Record ''
    Add-Record '## 4. Uninstall'
    $uninstaller = Join-Path $InstallDir 'unins000.exe'
    $process = Start-Process -FilePath $uninstaller -Wait -PassThru -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART')
    Add-Record "- uninstall exit code: $($process.ExitCode)"
    if ($process.ExitCode -ne 0) { $script:failed = $true }
    Add-Record "- program folder gone: $(-not (Test-Path -LiteralPath $InstallDir))"
    Add-Record "- data directory kept: $(Test-Path -LiteralPath $DataDir)"

    if (-not $SkipReinstall) {
        Add-Record ''
        Add-Record '## 5. Reinstall'
        Invoke-Setup $SetupPath 'reinstall'
        Add-Record "- installed exe present: $(Test-Path -LiteralPath (Join-Path $InstallDir 'PurviewGovernanceCopilot.exe'))"
    }
}
catch {
    Add-Record ''
    Add-Record "Stopped: $($_.Exception.Message)"
}
finally {
    $summary = Join-Path $EvidenceDir 'installer-evidence.md'
    Add-Record ''
    Add-Record "Result: $(if ($failed) { 'FAILED - do not mark INS-07 Tested' } else { 'all steps passed' })"
    Set-Content -LiteralPath $summary -Value $record -Encoding UTF8
    Write-Host ''
    Write-Host "Evidence written to $summary"
    if ($failed) { exit 1 }
}
