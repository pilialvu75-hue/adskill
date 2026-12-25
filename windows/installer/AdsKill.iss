#define MyVersion "0.2.3"
#define MyBeta "0.2.3-beta12"
[Setup]
AppId={{09A3B174-2F56-469A-910E-CABC0D03858F}
AppName=ADS Kill
AppPublisher=AIVEXUS
AppVersion={#MyBeta}
VersionInfoVersion={#MyVersion}
VersionInfoDescription=ADS Kill for Windows
DefaultDirName={localappdata}\Programs\AIVEXUS\ADS Kill
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
UninstallDisplayIcon={app}\AdsKill.Windows.exe,0
SetupIconFile=..\AdsKill.Windows\AdsKill.ico
OutputDir=..\..\installer-dist
OutputBaseFilename=AdsKill-Windows-v{#MyBeta}-win-x64-Setup
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Files]
Source: "..\..\dist\AdsKill.Windows.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\ADS Kill"; Filename: "{app}\AdsKill.Windows.exe"; WorkingDir: "{app}"; IconFilename: "{app}\AdsKill.Windows.exe"
Name: "{userdesktop}\ADS Kill"; Filename: "{app}\AdsKill.Windows.exe"; WorkingDir: "{app}"; IconFilename: "{app}\AdsKill.Windows.exe"

[CustomMessages]
english.LaunchAdsKill=Open ADS Kill
italian.LaunchAdsKill=Apri ADS Kill
french.LaunchAdsKill=Ouvrir ADS Kill

[Run]
Filename: "{app}\AdsKill.Windows.exe"; WorkingDir: "{app}"; Description: "{cm:LaunchAdsKill}"; Flags: postinstall nowait skipifsilent runasoriginaluser; Check: CanLaunchInstalledAdsKill

[Code]
function CanLaunchInstalledAdsKill: Boolean;
begin
  { runasoriginaluser cannot lower privileges if Setup started already elevated. }
  Result := not IsAdmin;
end;
