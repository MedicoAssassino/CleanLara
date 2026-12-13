<#
.SYNOPSIS
    FOR MAINTAINER USE ONLY — Monthly local core runtime update & verification workflow.

.DESCRIPTION
    This script is strictly for the CleanLara project maintainer. Do NOT distribute or
    include it in end-user releases.

    Monthly workflow:
      1. Prepare updated runtime binaries (PHP, Nginx, Apache, MySQL/MariaDB, etc.) in a
         local staging directory (e.g. D:\CleanLara-Core-Staging).
      2. Run this script to sync updated binaries into D:\CleanLara\bin (and optionally etc\),
         update usr\core-version.txt, and build the solution for local smoke testing.
      3. Optionally pass -PackageCoreArchive to generate dist\cleanlara-core-<CoreVersion>.zip
         and its SHA256 checksum for publishing a core update asset on GitHub Releases.

.EXAMPLE
    .\maintainer\sync-core.ps1 -CoreSourceDir "D:\CleanLara-Core-Staging" -CoreVersion "2026.12" -PackageCoreArchive
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [string]$CoreSourceDir,

    [Parameter(Mandatory = $false)]
    [string]$CoreVersion,

    [switch]$PackageCoreArchive,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"

$RootDir = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$BinDir = Join-Path $RootDir "bin"
$EtcDir = Join-Path $RootDir "etc"
$UsrDir = Join-Path $RootDir "usr"
$DistDir = Join-Path $RootDir "dist"

Write-Host "============================================================" -ForegroundColor Yellow
Write-Host " CleanLara Core Sync (FOR MAINTAINER USE ONLY)" -ForegroundColor Yellow
Write-Host " Root: $RootDir" -ForegroundColor Yellow
Write-Host "============================================================" -ForegroundColor Yellow

# 1. Sync runtime binaries from staging directory if provided
if ($CoreSourceDir) {
    if (-not (Test-Path $CoreSourceDir)) {
        throw "CoreSourceDir not found: $CoreSourceDir"
    }

    $StageBin = Join-Path $CoreSourceDir "bin"
    if (Test-Path $StageBin) {
        Write-Host "==> Syncing bin\ from $StageBin..." -ForegroundColor Cyan
        if (-not $DryRun) {
            robocopy $StageBin $BinDir /MIR /NFL /NDL /NJH /NJS /XF ".gitkeep" | Out-Null
            if ($LASTEXITCODE -ge 8) {
                throw "robocopy failed syncing bin\ (exit code $LASTEXITCODE)"
            }
        }
    } else {
        Write-Warning "No bin\ folder found in $CoreSourceDir; skipping bin\ sync."
    }

    $StageEtc = Join-Path $CoreSourceDir "etc"
    if (Test-Path $StageEtc) {
        Write-Host "==> Syncing default configs from $StageEtc (preserving local overrides)..." -ForegroundColor Cyan
        if (-not $DryRun) {
            robocopy $StageEtc $EtcDir /E /XC /XN /XO /NFL /NDL /NJH /NJS | Out-Null
            if ($LASTEXITCODE -ge 8) {
                throw "robocopy failed syncing etc\ (exit code $LASTEXITCODE)"
            }
        }
    }
}

# 2. Update usr\core-version.txt if -CoreVersion is specified
if ($CoreVersion) {
    $VersionFile = Join-Path $UsrDir "core-version.txt"
    Write-Host "==> Updating $VersionFile -> $CoreVersion" -ForegroundColor Cyan
    if (-not $DryRun) {
        if (-not (Test-Path $UsrDir)) {
            New-Item -ItemType Directory -Path $UsrDir -Force | Out-Null
        }
        Set-Content -Path $VersionFile -Value $CoreVersion -NoNewline -Encoding UTF8
    }
}

# 3. Verify solution builds cleanly against updated layout
$SlnPath = Join-Path $RootDir "src\CleanLara.sln"
if (Test-Path $SlnPath) {
    Write-Host "==> Running dotnet build on $SlnPath..." -ForegroundColor Cyan
    if (-not $DryRun) {
        dotnet build $SlnPath -c Release
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet build failed with exit code $LASTEXITCODE"
        }
    }
} else {
    Write-Warning "Solution not found at $SlnPath; skipping dotnet build."
}

# 4. Optionally package core update archive + SHA256 for GitHub Release upload
if ($PackageCoreArchive) {
    $TagVer = if ($CoreVersion) { $CoreVersion } else { Get-Date -Format "yyyy.MM" }
    if (-not (Test-Path $DistDir)) {
        New-Item -ItemType Directory -Path $DistDir -Force | Out-Null
    }
    $CoreZip = Join-Path $DistDir "cleanlara-core-$TagVer.zip"
    Write-Host "==> Packaging core update archive: $CoreZip" -ForegroundColor Cyan
    if (-not $DryRun) {
        if (Test-Path $CoreZip) {
            Remove-Item -Path $CoreZip -Force
        }
        Compress-Archive -Path (Join-Path $BinDir "*") -DestinationPath $CoreZip -CompressionLevel Optimal -Force
        $Hash = (Get-FileHash -Path $CoreZip -Algorithm SHA256).Hash.ToLowerInvariant()
        Set-Content -Path "$CoreZip.sha256" -Value "$Hash  cleanlara-core-$TagVer.zip" -Encoding UTF8
        Write-Host "    SHA256: $Hash" -ForegroundColor Green
    }
}

Write-Host "==> Maintainer core sync finished." -ForegroundColor Green
