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
Name: "{userprograms}\OmniSliv\OmniSliv"; Filename: "{#AppExe}"; WorkingDir: "{app}\OmniSliv-win32-x64"; IconFilename: "{#AppExe}"; AppUserModelID: "{#AppUserModelId}"
Name: "{userdesktop}\OmniSliv"; Filename: "{#AppExe}"; WorkingDir: "{app}\OmniSliv-win32-x64"; IconFilename: "{#AppExe}"; AppUserModelID: "{#AppUserModelId}"; Tasks: desktopicon

[Run]
Filename: "{#AppExe}"; WorkingDir: "{app}\OmniSliv-win32-x64"; Description: "{cm:LaunchOmniSliv}"; Flags: nowait postinstall skipifsilent
