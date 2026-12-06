# Guest-side runner for the Windows-only WPF smoke suite.
# Uploaded and invoked by run-ui-smoke.sh as C:\pgc-invoke.ps1.
$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

$Channel = "10.0"
$Archive = "C:\pgc-repo.tgz"
$RepoRoot = "C:\pgc\repo"
$ResultsDirectory = "C:\pgc\results"

function Get-DotNet {
    $onPath = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue
    if ($onPath) {
        $sdks = & $onPath.Source --list-sdks 2>$null
        if ($sdks -match "^$([regex]::Escape($Channel))\.") {
            return $onPath.Source
        }
    }

    $installed = "C:\dotnet\dotnet.exe"
    if (Test-Path $installed) {
        $sdks = & $installed --list-sdks 2>$null
        if ($sdks -match "^$([regex]::Escape($Channel))\.") {
            return $installed
        }
    }

    Write-Host "Installing the .NET $Channel SDK..."
    $installer = Join-Path $env:TEMP "dotnet-install.ps1"
    Invoke-WebRequest -UseBasicParsing https://dot.net/v1/dotnet-install.ps1 -OutFile $installer
    # Out-Host keeps installer output out of this function's success stream, which
    # must contain only the dotnet.exe path.
    & powershell -NoProfile -ExecutionPolicy Bypass -File $installer -Channel $Channel -InstallDir C:\dotnet | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet-install.ps1 failed with exit code $LASTEXITCODE." }
    if (-not (Test-Path $installed)) { throw "dotnet-install.ps1 did not create $installed." }
    $sdks = & $installed --list-sdks 2>$null
    if (-not ($sdks -match "^$([regex]::Escape($Channel))\.")) {
        throw "The installed SDK at $installed does not provide .NET $Channel."
    }
    return $installed
}

Write-Host "Extracting the repository..."
if (Test-Path $RepoRoot) { Remove-Item -Recurse -Force $RepoRoot }
New-Item -ItemType Directory -Force $RepoRoot | Out-Null
tar -xzf $Archive -C $RepoRoot
if ($LASTEXITCODE -ne 0) { throw "Failed to extract $Archive." }

$dotnet = Get-DotNet
$env:DOTNET_ROOT = Split-Path $dotnet
$env:PATH = "$(Split-Path $dotnet);$env:PATH"
$env:DOTNET_NOLOGO = "true"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "true"

$project = Join-Path $RepoRoot "tests\PurviewCopilot.UI.SmokeTests\PurviewCopilot.UI.SmokeTests.csproj"
if (-not (Test-Path $project)) { throw "Smoke project not found at $project." }

New-Item -ItemType Directory -Force $ResultsDirectory | Out-Null
Get-ChildItem $ResultsDirectory -Filter *.trx -ErrorAction SilentlyContinue | Remove-Item -Force

Write-Host "dotnet: $(& $dotnet --version)"
Write-Host "Running the Windows-only WPF smoke suite"
& $dotnet test $project -c Release `
    --logger "trx;LogFileName=ui-smoke.trx" `
    --results-directory $ResultsDirectory
$code = $LASTEXITCODE

Write-Host "Smoke exit code: $code"
Write-Host "Results: $ResultsDirectory"
Get-ChildItem $ResultsDirectory -Recurse -File | ForEach-Object { Write-Host "  $($_.FullName)" }
exit $code
