#define MyAppName "SN MultiPiP Tabs"
#define MyAppVersion "0.2.0"
[Setup]
AppId={{BA139BCE-2E88-4A76-8EDC-232F3B1A2F75}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=SN_Productions
AppPublisherURL=https://github.com/stergiosnikol/SN-MultiPiP
DefaultDirName={localappdata}\SN_Productions\SN MultiPiP Tabs
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19045
DisableProgramGroupPage=yes
OutputDir=installer
OutputBaseFilename=SN_MultiPiP_Tabs_v0.2.0_Windows_x64_Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=no
RestartApplications=no
UninstallDisplayIcon={app}\SNMultiPiPHost.exe
[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "extension\*"; DestDir: "{app}\extension"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "native-host.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "Windows-instructions.txt"; DestDir: "{app}"; Flags: ignoreversion
[Registry]
Root: HKCU; Subkey: "Software\Google\Chrome\NativeMessagingHosts\com.snproductions.multipip_tabs"; ValueType: string; ValueName: ""; ValueData: "{app}\native-host.json"; Flags: uninsdeletekey
[Icons]
Name: "{userprograms}\SN MultiPiP Tabs\Installation instructions"; Filename: "{app}\Windows-instructions.txt"
[Run]
Filename: "{app}\Windows-instructions.txt"; Description: "Open Chrome setup instructions"; Flags: postinstall shellexec skipifsilent
