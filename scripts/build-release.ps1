<#
.SYNOPSIS
    Builds CleanLara (.NET 8 WPF), packages the Portable ZIP, and compiles the Inno Setup installer.
.EXAMPLE
    .\scripts\build-release.ps1 -Version "1.0.0"
#>
[CmdletBinding()]
param(
    [string]$Version = "1.0.0",
    [switch]$SkipPublish,
    [switch]$SkipInstaller
)

$ErrorActionPreference = "Stop"

$RootDir = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$CsprojPath = Join-Path $RootDir "src\CleanLara\CleanLara.csproj"
$DistDir = Join-Path $RootDir "dist"
$TmpPortableDir = Join-Path $RootDir "tmp\portable"
$IssPath = Join-Path $RootDir "installer\CleanLara.iss"

Write-Host "==> CleanLara Release Builder (v$Version)" -ForegroundColor Cyan
Write-Host "    Root: $RootDir"

if (-not $SkipPublish) {
    if (-not (Test-Path $CsprojPath)) {
        throw "Project file not found: $CsprojPath"
    }

    Write-Host "==> Publishing CleanLara (.NET 8 WPF) to $RootDir..." -ForegroundColor Cyan
    dotnet publish $CsprojPath -c Release -r win-x64 --self-contained false -o $RootDir /p:Version=$Version
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed with exit code $LASTEXITCODE"
    }
}

$RequiredAppFiles = @(
    "CleanLara.exe",
    "CleanLara.dll",
    "CleanLara.runtimeconfig.json",
    "CleanLara.deps.json"
)

foreach ($file in $RequiredAppFiles) {
    $fullPath = Join-Path $RootDir $file
    if (-not (Test-Path $fullPath)) {
        throw "Required published file missing: $fullPath"
    }
}

if (-not (Test-Path $DistDir)) {
    New-Item -ItemType Directory -Path $DistDir -Force | Out-Null
}

# Build Portable ZIP
Write-Host "==> Creating dist\CleanLara-Portable.zip..." -ForegroundColor Cyan
if (Test-Path $TmpPortableDir) {
    Remove-Item -Path $TmpPortableDir -Recurse -Force
}
New-Item -ItemType Directory -Path $TmpPortableDir -Force | Out-Null

foreach ($file in $RequiredAppFiles) {
    Copy-Item -Path (Join-Path $RootDir $file) -Destination $TmpPortableDir -Force
}

foreach ($dir in @("bin", "etc", "usr", "www")) {
    $srcDir = Join-Path $RootDir $dir
    if (Test-Path $srcDir) {
        Copy-Item -Path $srcDir -Destination (Join-Path $TmpPortableDir $dir) -Recurse -Force
    } else {
        New-Item -ItemType Directory -Path (Join-Path $TmpPortableDir $dir) -Force | Out-Null
    }
}

$PortableZip = Join-Path $DistDir "CleanLara-Portable.zip"
if (Test-Path $PortableZip) {
    Remove-Item -Path $PortableZip -Force
}
Compress-Archive -Path (Join-Path $TmpPortableDir "*") -DestinationPath $PortableZip -CompressionLevel Optimal -Force
Remove-Item -Path $TmpPortableDir -Recurse -Force
Write-Host "    Created: $PortableZip" -ForegroundColor Green

# Build Inno Setup Installer
if (-not $SkipInstaller) {
    $IsccCandidates = @()
    $CmdIscc = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue
    if ($CmdIscc) {
        $IsccCandidates += $CmdIscc.Source
    }
    if (${env:ProgramFiles(x86)}) {
        $IsccCandidates += (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe")
    }
    if ($env:ProgramFiles) {
        $IsccCandidates += (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe")
    }
    if ($env:LOCALAPPDATA) {
        $IsccCandidates += (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
    }

    $IsccExe = $IsccCandidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1

    if ($IsccExe) {
        Write-Host "==> Compiling installer with ISCC: $IsccExe" -ForegroundColor Cyan
        & $IsccExe "/DMyAppVersion=$Version" $IssPath
        if ($LASTEXITCODE -ne 0) {
            throw "ISCC.exe failed with exit code $LASTEXITCODE"
        }
        $SetupExe = Join-Path $DistDir "CleanLara-Setup.exe"
        Write-Host "    Created: $SetupExe" -ForegroundColor Green
    } else {
        Write-Warning "ISCC.exe (Inno Setup 6) not found. Skipping CleanLara-Setup.exe compilation."
    }
}

Write-Host "==> Generating dist\SHA256SUMS.txt..." -ForegroundColor Cyan
$ChecksumFile = Join-Path $DistDir "SHA256SUMS.txt"
$ChecksumLines = @()
foreach ($artifactName in @("CleanLara-Setup.exe", "CleanLara-Portable.zip")) {
    $artifactPath = Join-Path $DistDir $artifactName
    if (Test-Path $artifactPath) {
        $hash = (Get-FileHash -Path $artifactPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $ChecksumLines += "$hash  $artifactName"
    }
}
if ($ChecksumLines.Count -gt 0) {
    Set-Content -Path $ChecksumFile -Value $ChecksumLines -Encoding UTF8
    Write-Host "    Created: $ChecksumFile" -ForegroundColor Green
}

Write-Host "==> Build release completed." -ForegroundColor Green
