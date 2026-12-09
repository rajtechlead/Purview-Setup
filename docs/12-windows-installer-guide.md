# Windows build and EXE installer guide

**Product:** Purview Deployment & Governance Assistant
**Owner/publisher:** Belle-Raja Corp
**Status of this guide:** commands and paths are checked against the repository. The EXE setup
has **not** been compiled or installed on Windows from this Linux sandbox; CI is configured to
compile it on `windows-latest`. Treat Windows installation results as unverified until a run is
recorded in the trackers.

## 1. Supported build hosts

- Windows 10 1809 (build 17763) or newer, Windows 11, or Windows Server 2019 or newer, x64.
- The application targets .NET 10 and WPF. Development requires the .NET 10 SDK.
- Inno Setup 6.3 or newer is required only to compile the setup package.

## 2. Prerequisites

```powershell
winget install Microsoft.DotNet.SDK.10
winget install JRSoftware.InnoSetup
```

Verify:

```powershell
dotnet --version          # 10.x
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" /?   # Inno Setup 6.3+
```

## 3. Clone, restore, build and test

```powershell
git clone https://github.com/rajtechlead/Purview-Setup.git
cd Purview-Setup
dotnet restore PurviewGovernanceCopilot.sln
dotnet build PurviewGovernanceCopilot.sln -c Release
dotnet test tests/PurviewCopilot.Tests/PurviewCopilot.Tests.csproj -c Release
dotnet test tests/PurviewCopilot.Service.Tests/PurviewCopilot.Service.Tests.csproj -c Release
```

## 4. Build the installable EXE setup

```powershell
.\installer\build.ps1 -Version 1.0.0
```

The script publishes a self-contained `win-x64` build to `artifacts\publish\`, then compiles:

- `installer\PurviewDeploymentGovernanceAssistant.iss` with Inno Setup;
- output `dist\Purview-Deployment-Governance-Assistant-Setup.exe`;
- checksum `dist\Purview-Deployment-Governance-Assistant-Setup.exe.sha256`.

No legacy or portable package is produced. The setup is per-user (`PrivilegesRequired=lowest`) and
installs to `%LOCALAPPDATA%\Programs\Purview Deployment & Governance Assistant`, so no elevation
is required. Start Menu shortcuts are created; the desktop shortcut is optional and unchecked by
default. Windows Apps & features gets a normal uninstall entry.

## 5. Verify the package

```powershell
$setup = "dist\Purview-Deployment-Governance-Assistant-Setup.exe"
(Get-Item $setup).VersionInfo | Format-List ProductName,ProductVersion,CompanyName,FileDescription
(Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
Get-Content "$setup.sha256"
```

Without a signing certificate the file is unsigned: Windows may show **Unknown Publisher** or a
SmartScreen warning, and organisational policy may block it. Do not describe an unsigned setup as
publisher-verified.

## 6. Install, upgrade and uninstall

The install, upgrade and uninstall commands have one copy, in
[release and installer validation, section B](project/runbooks/release-and-installer-validation.md).
The manual pass, its evidence and the fill-in form are in
[step 2 of the owner runbook](project/runbooks/owner-runbook-dec2026.md).

For endpoint management the setup runs silently with `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART`; the
full commands, logs and expected results are in that runbook.

Upgrade by running the newer setup over the installed version. `UsePreviousAppDir=yes` keeps the
install location and `UsePreviousTasks=yes` keeps shortcut choices. User data lives outside the
install directory at `%LOCALAPPDATA%\PurviewGovernanceCopilot` (SQLite database, settings, logs,
backups) and is not touched by upgrade.

Uninstall from **Settings → Apps → Installed apps**, or silently:

```powershell
& "$env:LOCALAPPDATA\Programs\Purview Deployment & Governance Assistant\unins000.exe" /VERYSILENT
```

Uninstall removes the application directory only. It never silently deletes
`%LOCALAPPDATA%\PurviewGovernanceCopilot`; remove that directory separately only when the
organisation has approved destroying its data.

## 7. Release assets

A manual release should contain:

- `Purview-Deployment-Governance-Assistant-Setup.exe`;
- its `.sha256` file;
- release notes and version;
- `bom.json` (CycloneDX SBOM);
- `release-manifest.json` with commit and file hashes.

Generate SBOM and provenance after the setup exists:

```powershell
dotnet tool install --global CycloneDX --version 6.3.2
dotnet CycloneDX PurviewGovernanceCopilot.sln -o artifacts\sbom -F json
.\scripts\New-ReleaseProvenance.ps1 -Version 1.0.0 `
  -Files "dist\Purview-Deployment-Governance-Assistant-Setup.exe" `
  -Sbom "artifacts\sbom\bom.json"
```

Organisations may distribute an approved setup through Intune or Configuration Manager. Install
command is the setup EXE with `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART`; detection can use the
registered product version or `%LOCALAPPDATA%\Programs\Purview Deployment & Governance
Assistant\PurviewGovernanceCopilot.exe`.

## 8. Code signing

Code signing is not part of this product (owner decision D-08). `installer/build.ps1` has no
signing switch; the setup and executable ship unsigned with a SHA-256 file, and the release
claim rests on the SBOM and provenance. Windows may show **Unknown Publisher** on install.

**Entra app-only authentication is separate.** Its certificate, permissions, admin consent,
rotation and client-secret fallback are unchanged by Windows code signing.

## 9. Troubleshooting

| Symptom | Check |
| --- | --- |
| `ISCC.exe was not found` | Install Inno Setup 6.3+, or set `INNO_SETUP_HOME` |
| `dotnet publish failed` | .NET 10 SDK installed; run from repository root |
| SmartScreen/Unknown Publisher | Expected for unsigned builds; sign with an approved certificate |
| Setup cannot write | Per-user install needs no elevation; check `%LOCALAPPDATA%` permissions |
| Upgrade lost shortcuts | Shortcut task choices are preserved with `UsePreviousTasks=yes`; reinstall and select them |
| Uninstall preserved settings | By design: user data is outside `{app}` and must be removed deliberately |
