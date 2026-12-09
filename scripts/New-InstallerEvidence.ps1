#Requires -Version 5.1
<#
.SYNOPSIS
    Runs the manual installer pass and records the evidence in one folder.

.DESCRIPTION
    Performs the steps in release-and-installer-validation.md section B and writes every hash, exit
    code and log path to <EvidenceDir>\installer-evidence.md. The Inno Setup logs are written there
    too.

    Two points need a person: saving a tenant and a settings change, and looking at the upgraded app.
    The script pauses for both and records the answers it is given.

    It deletes nothing. It stops at the first failed step and still writes the record.

    Use -WhatIf to print every step, command and log path without running anything.

.EXAMPLE
    .\New-InstallerEvidence.ps1 -SetupPath .\setup.exe -UpgradeSetupPath .\setup-next.exe

.EXAMPLE
    .\New-InstallerEvidence.ps1 -SetupPath .\setup.exe -UpgradeSetupPath .\setup-next.exe -WhatIf
#>
[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'None')]
param(
    [Parameter(Mandatory)][string]$SetupPath,
    [string]$UpgradeSetupPath,
    [string]$EvidenceDir,
    [string]$DataDir,
    [string]$InstallDir
)

$local = $env:LOCALAPPDATA
if (-not $local) { $local = Join-Path $HOME 'AppData\Local' }
if (-not $EvidenceDir) { $EvidenceDir = 'C:\evidence\' + (Get-Date -Format 'yyyy-MM-dd') + '-INS-07' }
if (-not $DataDir) { $DataDir = Join-Path $local 'PurviewGovernanceCopilot' }
if (-not $InstallDir) { $InstallDir = Join-Path $local 'Programs\Purview Deployment & Governance Assistant' }

$ErrorActionPreference = 'Stop'
$lines = New-Object System.Collections.Generic.List[string]
$failed = $false

function Add-Line([string]$text) {
    $lines.Add($text)
    Write-Host $text
}

function Get-Facts([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return 'missing' }
    $item = Get-Item -LiteralPath $path
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    return ('{0} bytes, SHA-256 {1}' -f $item.Length, $hash)
}

function Get-DataFacts([string]$label) {
    Add-Line ('- {0}:' -f $label)
    if (-not (Test-Path -LiteralPath $DataDir)) { Add-Line '  - data directory missing'; return }
    foreach ($file in Get-ChildItem -LiteralPath $DataDir -File -Recurse) {
        Add-Line ('  - {0}: {1}' -f $file.FullName, (Get-Facts $file.FullName))
    }
}

function Invoke-Setup([string]$path, [string]$name) {
    $log = Join-Path $EvidenceDir ($name + '.log')
    $arguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', ('/LOG="{0}"' -f $log))
    if (-not (Test-Path -LiteralPath $path)) {
        Add-Line ('- {0}: setup not found at {1}' -f $name, $path)
        $script:failed = $true
        throw ('{0} setup not found: {1}' -f $name, $path)
    }
    $process = Start-Process -FilePath $path -Wait -PassThru -ArgumentList $arguments
    Add-Line ('- {0} exit code: {1}; log: {2}' -f $name, $process.ExitCode, $log)
    if ($process.ExitCode -ne 0) {
        $script:failed = $true
        throw ('{0} failed with exit code {1}. See {2}.' -f $name, $process.ExitCode, $log)
    }
}

$installer = Join-Path $InstallDir 'unins000.exe'
$exe = Join-Path $InstallDir 'PurviewGovernanceCopilot.exe'

if ($WhatIfPreference) {
    Write-Host 'WhatIf: no step runs and nothing on this machine changes.' -ForegroundColor Cyan
    Write-Host ('Evidence folder: {0}' -f $EvidenceDir)
    Write-Host ('Data directory : {0}' -f $DataDir)
    Write-Host ('Install folder : {0}' -f $InstallDir)
    Write-Host ''
    Write-Host ('1. Hash the setup     : {0}' -f $SetupPath)
    Write-Host ('2. Install            : Start-Process "{0}" -Wait -ArgumentList /VERYSILENT,/SUPPRESSMSGBOXES,/NORESTART,/LOG="{1}"' -f $SetupPath, (Join-Path $EvidenceDir 'install.log'))
    Write-Host ('3. Check the exe      : {0}' -f $exe)
    Write-Host '4. Pause for a saved tenant and a settings change, then hash the data files under the data directory.'
    if ($UpgradeSetupPath) {
        Write-Host ('5. Upgrade            : Start-Process "{0}" -Wait -ArgumentList /VERYSILENT,/SUPPRESSMSGBOXES,/NORESTART,/LOG="{1}"' -f $UpgradeSetupPath, (Join-Path $EvidenceDir 'upgrade.log'))
        Write-Host '6. Hash the data files again and compare them with step 4.'
        Write-Host '7. Ask the operator about Settings, the pages and Apps & features.'
    }
    Write-Host ('8. Uninstall          : Start-Process "{0}" -Wait -ArgumentList /VERYSILENT,/SUPPRESSMSGBOXES,/NORESTART' -f $installer)
    Write-Host ('9. Reinstall          : same command as step 2, log {0}' -f (Join-Path $EvidenceDir 'reinstall.log'))
    Write-Host ('10. Write the record  : {0}' -f (Join-Path $EvidenceDir 'installer-evidence.md'))
    return
}

New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null
Add-Line ('# Installer evidence - {0:yyyy-MM-dd HH:mm} UTC' -f (Get-Date).ToUniversalTime())
Add-Line ''
Add-Line ('Host: {0}, {1}, PowerShell {2}' -f $env:COMPUTERNAME, [Environment]::OSVersion.VersionString, $PSVersionTable.PSVersion)
Add-Line ('Data directory pre-existed: {0}' -f (Test-Path -LiteralPath $DataDir))
Add-Line ('Setup: {0} - {1}' -f $SetupPath, (Get-Facts $SetupPath))
if ($UpgradeSetupPath) { Add-Line ('Upgrade setup: {0} - {1}' -f $UpgradeSetupPath, (Get-Facts $UpgradeSetupPath)) }
Add-Line ''

try {
    Add-Line '## 1. Install'
    Invoke-Setup $SetupPath 'install'
    Add-Line ('- installed exe present: {0}' -f (Test-Path -LiteralPath $exe))
    Add-Line ('- uninstaller present: {0}' -f (Test-Path -LiteralPath $installer))

    Add-Line ''
    Add-Line '## 2. Seed data'
    Read-Host 'Launch the app, save a settings change and a tenant, close it, then press Enter' | Out-Null
    Get-DataFacts 'before upgrade'

    if ($UpgradeSetupPath) {
        Add-Line ''
        Add-Line '## 3. Upgrade in place'
        Invoke-Setup $UpgradeSetupPath 'upgrade'
        Get-DataFacts 'after upgrade'
        $answer = Read-Host 'Settings still shows the tenant and settings, every page renders, and Apps & features shows the new version? (yes/no)'
        Add-Line ('- visual check: {0}' -f $answer)
        if ($answer -notmatch '^(y|yes)$') { $failed = $true }
    }

    Add-Line ''
    Add-Line '## 4. Uninstall'
    if (-not (Test-Path -LiteralPath $installer)) {
        Add-Line ('- uninstaller missing: {0}' -f $installer)
        $failed = $true
        throw ('uninstaller missing: {0}' -f $installer)
    }
    $process = Start-Process -FilePath $installer -Wait -PassThru -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART')
    Add-Line ('- uninstall exit code: {0}' -f $process.ExitCode)
    if ($process.ExitCode -ne 0) { $failed = $true }
    Add-Line ('- program folder gone: {0}' -f (-not (Test-Path -LiteralPath $InstallDir)))
    Add-Line ('- data directory kept: {0}' -f (Test-Path -LiteralPath $DataDir))

    Add-Line ''
    Add-Line '## 5. Reinstall'
    Invoke-Setup $SetupPath 'reinstall'
    Add-Line ('- installed exe present: {0}' -f (Test-Path -LiteralPath $exe))
}
catch {
    Add-Line ''
    Add-Line ('Stopped: {0}' -f $_.Exception.Message)
}
finally {
    Add-Line ''
    Add-Line ('Result: {0}' -f $(if ($failed) { 'FAILED - do not mark INS-07 Tested' } else { 'all steps passed' }))
    $summary = Join-Path $EvidenceDir 'installer-evidence.md'
    Set-Content -LiteralPath $summary -Value $lines -Encoding UTF8
    Write-Host ''
    Write-Host ('Evidence written to {0}' -f $summary)
}
if ($failed) { exit 1 }
