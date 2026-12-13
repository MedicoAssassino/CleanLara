# CleanLara

A clean, portable, fast local web development environment manager for Windows, built with **.NET 8 WPF**.

[فارسی (Persian)](README.fa.md)

## Features

- **Portable & Isolated**: Runs from any directory (e.g. `C:\CleanLara` or `D:\CleanLara`) without polluting the Windows registry or system `PATH`.
- **Service Management**: Start, stop, and monitor local web servers (Nginx / Apache), PHP, and database engines (MySQL / MariaDB) from a unified dashboard or system tray.
- **Automatic Virtual Hosts & Local SSL**: Automatically provisions `*.test` virtual host configurations and `hosts` entries for projects inside `www\`, with local HTTPS using `etc\ssl\cleanlara.crt` and `etc\ssl\cleanlara.key`.
- **Configurable Core Updates**: Checks your configured GitHub repository (`GitHubRepo` in `usr\cleanlara.ini`) for core runtime updates with resumable downloads and CRC32 verification.
- **Zero Bloat**: Lightweight native Windows desktop UI with system tray integration.

## Directory Layout

```text
CleanLara\
├── CleanLara.exe              # Main .NET 8 WPF application
├── bin\                       # Local runtime binaries (PHP, Nginx, Apache, MySQL, etc.)
├── etc\                       # Service configurations & SSL certificates (etc\ssl\cleanlara.crt)
├── usr\                       # User settings (usr\cleanlara.ini) and core version metadata
├── www\                       # Document root for local web projects
├── src\                       # C# / .NET 8 WPF source code (CleanLara.sln)
├── installer\                 # Inno Setup script (CleanLara.iss)
└── scripts\                   # Release build automation (build-release.ps1)
```

## Installation

### Option 1: Windows Installer
1. Download `CleanLara-Setup.exe` and `SHA256SUMS.txt` from the [Releases](https://github.com/MedicoAssassino/CleanLara/releases) page.
2. Verify the SHA-256 checksum (recommended):
   ```powershell
   Get-FileHash .\CleanLara-Setup.exe -Algorithm SHA256
   ```
   Compare the output against `SHA256SUMS.txt`.
3. Run `CleanLara-Setup.exe` (default target: `C:\CleanLara` or your chosen drive root).
   - The installer automatically checks for the **Microsoft .NET 8 Desktop Runtime (x64)** and prompts to open the official Microsoft download if it is missing.
4. Launch **CleanLara** from the Desktop or Start Menu shortcut.

### Option 2: Portable ZIP
1. Download `CleanLara-Portable.zip` and `SHA256SUMS.txt` from the [Releases](https://github.com/MedicoAssassino/CleanLara/releases) page.
2. Verify the SHA-256 checksum (`Get-FileHash .\CleanLara-Portable.zip -Algorithm SHA256`) against `SHA256SUMS.txt`.
3. Extract it to a clean path without spaces (e.g., `D:\CleanLara`).
4. Run `CleanLara.exe` (requires the .NET 8 Desktop Runtime).

## Virtual Hosts & HTTPS

1. Place your project folder inside `www\`, for example `www\my-site` (with `index.php` or `index.html`, or a `public\` subfolder).
2. Enable **Auto Virtual Hosts** in CleanLara or trigger a virtual host sync.
3. CleanLara generates the server virtual host configuration pointing to your project and maps `my-site.test` in the Windows `hosts` file.
4. For local HTTPS, trust `etc\ssl\cleanlara.crt` in your Windows Trusted Root Certification Authorities store; CleanLara pairs it with `etc\ssl\cleanlara.key`.

## Configuration (`usr\cleanlara.ini`)

CleanLara stores its settings in `usr\cleanlara.ini` relative to `CleanLara.exe`, including ports, active web server, PHP version, and `GitHubRepo=MedicoAssassino/CleanLara` for core updates.

## Building & Releasing

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (Windows)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`ISCC.exe`, optional — required only to compile `CleanLara-Setup.exe`)

### Local Build
Clone the repository and run the release script from the repository root:

```powershell
git clone https://github.com/MedicoAssassino/CleanLara.git
cd CleanLara
.\scripts\build-release.ps1 -Version "1.0.0"
```

This script:
1. Publishes `src\CleanLara\CleanLara.csproj` (`Release`, `win-x64`, `.NET 8 WPF`) into the repository root.
2. Packages `dist\CleanLara-Portable.zip`.
3. Compiles `installer\CleanLara.iss` into `dist\CleanLara-Setup.exe` if `ISCC.exe` is installed.
4. Generates `dist\SHA256SUMS.txt` for all produced release artifacts.

### Automated GitHub Release
Pushing a version tag (e.g., `v1.0.0`) triggers [`.github/workflows/release.yml`](https://github.com/MedicoAssassino/CleanLara/blob/main/.github/workflows/release.yml), which builds the .NET 8 WPF app, generates `CleanLara-Portable.zip`, `CleanLara-Setup.exe`, and `SHA256SUMS.txt` (with optional Authenticode signing if `WINDOWS_SIGN_CERT_BASE64` is configured), and attaches them to a new GitHub Release.

## License

This project is licensed under the [MIT License](LICENSE).
