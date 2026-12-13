; CleanLara Inno Setup Installer Script
; Requires Inno Setup 6.x (ISCC.exe)

#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif

#define MyAppName "CleanLara"
#define MyAppPublisher "MedicoAssassino"
#define MyAppURL "https://github.com/MedicoAssassino/CleanLara"
#define MyAppExeName "CleanLara.exe"

[Setup]
AppId={{8F4C2D91-6B3A-4E12-9C7A-5D2E1B8A4F03}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={sd}\{#MyAppName}
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
LicenseFile=..\LICENSE
OutputDir=..\dist
OutputBaseFilename=CleanLara-Setup
SetupIconFile=..\src\CleanLara\Assets\cleanlara.ico
Compression=lzma2/fast
SolidCompression=no
WizardStyle=modern
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; Published .NET 8 WPF application files
Source: "..\CleanLara.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\CleanLara.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\CleanLara.runtimeconfig.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\CleanLara.deps.json"; DestDir: "{app}"; Flags: ignoreversion

; Runtime stack and configuration directories
Source: "..\bin\*"; DestDir: "{app}\bin"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist
Source: "..\etc\*"; DestDir: "{app}\etc"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist
Source: "..\usr\*"; DestDir: "{app}\usr"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist
Source: "..\www\*"; DestDir: "{app}\www"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist

[Dirs]
Name: "{app}\bin"
Name: "{app}\etc"
Name: "{app}\usr"
Name: "{app}\www"
Name: "{app}\tmp"

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
function IsDotNet8DesktopInstalled(): Boolean;
var
  FindRec: TFindRec;
  SharedDir: String;
  RegKey: String;
  Names: TArrayOfString;
  I: Integer;
begin
  Result := False;

  SharedDir := ExpandConstant('{pf64}\dotnet\shared\Microsoft.WindowsDesktop.App');
  if DirExists(SharedDir) and FindFirst(SharedDir + '\8.*', FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
        begin
          Result := True;
          Exit;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;

  RegKey := 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App';
  if RegGetValueNames(HKLM, RegKey, Names) then
  begin
    for I := 0 to GetArrayLength(Names) - 1 do
    begin
      if Copy(Names[I], 1, 2) = '8.' then
      begin
        Result := True;
        Exit;
      end;
    end;
  end;
end;

function InitializeSetup(): Boolean;
var
  ErrorCode: Integer;
begin
  Result := True;
  if not IsDotNet8DesktopInstalled() then
  begin
    if MsgBox(
      'CleanLara requires the Microsoft .NET 8 Desktop Runtime (x64), which was not detected on this system.' + #13#10 + #13#10 +
      'Would you like to download the official .NET 8 Desktop Runtime installer now?',
      mbConfirmation, MB_YESNO) = IDYES then
    begin
      ShellExec('open', 'https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe', '', '', SW_SHOW, ewNoWait, ErrorCode);
    end;
  end;
end;
