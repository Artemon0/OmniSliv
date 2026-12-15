#define AppExe "{app}\OmniSliv-win32-x64\OmniSliv.exe"
#define AppUserModelId "OmniSliv.Desktop"

[Setup]
AppId=Artemon0.OmniSliv
AppName=OmniSliv
AppVersion={#AppVersion}
AppPublisher=Artemon0
AppPublisherURL=https://github.com/Artemon0/OmniSliv
DefaultDirName={localappdata}\Programs\OmniSliv
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\artifacts\installer
OutputBaseFilename=OmniSliv-Setup-{#AppVersion}-{#SetupMode}
SetupIconFile=..\desktop-source\assets\icon.ico
UninstallDisplayIcon={#AppExe}
RestartApplications=no
Uninstallable=not PortableUpdate

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
russian.LaunchOmniSliv=Запустить OmniSliv
english.LaunchOmniSliv=Launch OmniSliv

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
#include PortableFiles

[Icons]
Name: "{userprograms}\OmniSliv\OmniSliv"; Filename: "{#AppExe}"; WorkingDir: "{app}\OmniSliv-win32-x64"; IconFilename: "{#AppExe}"; AppUserModelID: "{#AppUserModelId}"; Check: not PortableUpdate
Name: "{userdesktop}\OmniSliv"; Filename: "{#AppExe}"; WorkingDir: "{app}\OmniSliv-win32-x64"; IconFilename: "{#AppExe}"; AppUserModelID: "{#AppUserModelId}"; Tasks: desktopicon; Check: not PortableUpdate

[Run]
Filename: "{#AppExe}"; WorkingDir: "{app}\OmniSliv-win32-x64"; Description: "{cm:LaunchOmniSliv}"; Flags: nowait postinstall skipifsilent

[Code]
function PortableUpdate: Boolean;
begin
  Result := ('{#SetupMode}' = 'Offline') and (ExpandConstant('{param:PortableUpdate|0}') = '1');
end;

function InstallFolder(Param: String): String;
begin
  Result := ExpandConstant('{app}');
  if not PortableUpdate then
    Result := AddBackslash(Result) + 'OmniSliv-win32-x64';
end;

function OpenProcess(Access: Cardinal; Inherit: Boolean; PID: Cardinal): THandle;
  external 'OpenProcess@kernel32.dll stdcall';
function WaitForSingleObject(Handle: THandle; Timeout: Cardinal): Cardinal;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  PID: Integer;
  ProcessHandle: THandle;
begin
  Result := '';
  PID := StrToIntDef(ExpandConstant('{param:WaitPID|0}'), 0);
  if PID > 0 then begin
    ProcessHandle := OpenProcess($100000, False, PID);
    if ProcessHandle <> 0 then begin
      if WaitForSingleObject(ProcessHandle, 30000) <> 0 then
        Result := 'OmniSliv is still running';
      CloseHandle(ProcessHandle);
    end;
  end;
end;
