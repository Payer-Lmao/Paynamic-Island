; Installer Paynamic Island (Inno Setup 6.5+).
; Dibangun oleh .github/workflows/rilis.yml, atau di PC sendiri lewat build-installer.bat.
; Dipasang per pengguna, jadi tidak meminta izin administrator.

#ifndef AppVersion
  #define AppVersion "3.0.0"
#endif
#ifndef FileVersion
  #define FileVersion "3.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist-installer"
#endif

#define AppName "Paynamic Island"
#define AppExe "Paynamic.exe"
#define RepoUrl "https://github.com/Payer-Lmao/Paynamic-Island"

[Setup]
; Jangan pernah mengganti AppId: inilah yang membuat versi baru menimpa versi lama.
AppId={{6E0B7C52-3C1F-4C0E-9B7D-52F6A1D0E3A4}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Payer-Lmao
AppPublisherURL={#RepoUrl}
AppSupportURL={#RepoUrl}/issues
AppUpdatesURL={#RepoUrl}/releases
VersionInfoVersion={#FileVersion}
DefaultDirName={autopf}\Paynamic
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..\dist
OutputBaseFilename=Paynamic-Setup
SetupIconFile=..\paynamic.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
CloseApplications=no
; Pilihan autostart tidak diingat, supaya update tidak menyalakan lagi yang sudah dimatikan lewat Pengaturan.
UsePreviousTasks=no

[Languages]
Name: "id"; MessagesFile: "Indonesian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
id.AutoStart=Jalankan saat Windows menyala
en.AutoStart=Start when Windows starts
id.DeleteData=Hapus juga pengaturan, tugas, dan catatan Paynamic?%n%nPilih Tidak kalau kamu berencana memasangnya lagi.
en.DeleteData=Also delete Paynamic's settings, tasks and notes?%n%nChoose No if you plan to install it again.

[Tasks]
Name: "autostart"; Description: "{cm:AutoStart}"; Flags: unchecked
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[InstallDelete]
; Sisa berkas versi lama yang mungkin sudah tidak dipakai versi baru.
Type: files; Name: "{app}\*.dll"
Type: filesandordirs; Name: "{app}\Fonts"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Nama nilainya sama dengan yang dipakai saklar di Pengaturan > Umum.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Paynamic"; ValueData: """{app}\{#AppExe}"""; Tasks: autostart

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

{ Tutup Paynamic yang sedang jalan, dari folder mana pun: hanya satu yang boleh hidup. Diminta baik-baik dulu. }
procedure StopPaynamic;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/im {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, Code);
  if Code = 0 then
    Sleep(1500);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, Code);
  if Code = 0 then
    Sleep(500);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopPaynamic;
  Result := '';
end;

{ Kalau autostart sudah aktif dari folder lain, arahkan ke versi yang baru dipasang. }
procedure CurStepChanged(CurStep: TSetupStep);
var
  Old: String;
begin
  if (CurStep = ssPostInstall) and RegQueryStringValue(HKCU, RunKey, 'Paynamic', Old) then
    RegWriteStringValue(HKCU, RunKey, 'Paynamic', '"' + ExpandConstant('{app}\{#AppExe}') + '"');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Data: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    StopPaynamic;
    RegDeleteValue(HKCU, RunKey, 'Paynamic');
  end;
  if CurUninstallStep = usPostUninstall then
  begin
    Data := ExpandConstant('{userappdata}\Paynamic');
    if DirExists(Data) and (SuppressibleMsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES) then
      DelTree(Data, True, True, True);
  end;
end;
