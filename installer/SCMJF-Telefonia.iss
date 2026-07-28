; SCMJF Telefonia - instalador Inno Setup 6
; Este projeto não assina o executável nem o instalador. A assinatura deve ser
; aplicada posteriormente pelo processo institucional, sem versionar chaves.

#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif

#ifndef PublishDir
  #define PublishDir "..\artifacts\publish\win-x64"
#endif

#ifndef OutputDir
  #define OutputDir "..\artifacts\installer"
#endif

#define MyAppName "SCMJF Telefonia"
#define MyAppExeName "SCMJF.Telefonia.exe"
#define MyAppPublisher "Santa Casa de Misericórdia de Juiz de Fora"
#define MyAppMinWindowsVersion "10.0.17763"

[Setup]
AppId={{1A203DA1-AEAC-4D72-B321-9677F36DE665}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
VersionInfoVersion={#MyAppVersion}
VersionInfoProductName={#MyAppName}
VersionInfoDescription=Integração local com telefones IP Yealink
VersionInfoCompany={#MyAppPublisher}
DefaultDirName={autopf}\SCMJF Telefonia
DefaultGroupName=SCMJF Telefonia
DisableProgramGroupPage=yes
AllowNoIcons=yes
Uninstallable=yes
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
SetupIconFile=..\src\SCMJF.Telefonia.App\Assets\SCMJF.Telefonia.ico
OutputDir={#OutputDir}
OutputBaseFilename=SCMJF-Telefonia-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion={#MyAppMinWindowsVersion}
CloseApplications=yes
RestartApplications=no
SetupLogging=yes
UsePreviousAppDir=yes
UsePreviousGroup=yes
UsePreviousTasks=yes
ChangesEnvironment=no

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "Criar atalho na área de trabalho"; GroupDescription: "Atalhos adicionais:"; Flags: unchecked
Name: "startup"; Description: "Iniciar com o Windows para este usuário"; GroupDescription: "Inicialização:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\README.MD"; DestDir: "{app}\docs"; DestName: "README.MD"; Flags: ignoreversion
Source: "..\docs\*.md"; DestDir: "{app}\docs"; Flags: ignoreversion

[Icons]
Name: "{group}\SCMJF Telefonia"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\SCMJF Telefonia"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "SCMJF Telefonia"; ValueData: """{app}\{#MyAppExeName}"" --minimized"; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Abrir SCMJF Telefonia"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent runasoriginaluser

; Dados do usuário ficam sob %LocalAppData%\SCMJF\Telefonia e não aparecem em
; [Files], [InstallDelete] ou [UninstallDelete]. Assim, instalação, atualização e
; desinstalação preservam banco, logs, backups e segredos protegidos.

[Code]
const
  StartupRunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  StartupValueName = 'SCMJF Telefonia';

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  { A entrada também pode ter sido criada depois pela interface do aplicativo,
    mesmo quando a tarefa "startup" do instalador não foi selecionada. }
  if CurUninstallStep = usUninstall then
    RegDeleteValue(HKEY_CURRENT_USER, StartupRunKey, StartupValueName);
end;
