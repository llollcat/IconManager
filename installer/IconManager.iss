; Icon Manager — установщик Inno Setup 6.
; Установка для текущего пользователя (без прав администратора):
;   %LOCALAPPDATA%\Programs\Icon Manager
; Сборка: installer\build-installer.ps1 (или ISCC.exe installer\IconManager.iss).
; Определяемые из командной строки параметры:
;   /DAppVersion=1.0.0
;   /DPublishDir=C:\...\artifacts\publish\win-x64

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\publish\win-x64"
#endif

#define AppName "Icon Manager"
#define AppExe "IconManager.exe"

[Setup]
; AppId должен оставаться неизменным между версиями, чтобы обновление ставилось поверх старой версии.
AppId={{8E5B2E1A-7F3C-4D2B-9A51-6C1C7B5D9E42}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppName}
VersionInfoVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts\installer
OutputBaseFilename=IconManager-Setup-{#AppVersion}
SetupIconFile=..\src\IconManager.App\Assets\IconManager.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
DisableWelcomePage=no
CloseApplications=yes
RestartApplications=no
SetupLogging=yes

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; Приложение самодостаточное (self-contained): .NET, Windows App SDK и иконки уже внутри папки публикации.
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "Подбор и установка иконок для папок"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Registry]
; Пункт контекстного меню папок в HKCU. Ключ создаёт само приложение при запуске,
; поэтому при установке его не трогаем (dontcreatekey), а при удалении убираем целиком
; вместе с подразделом command (uninsdeletekey). Folder\shell оставлен для очистки старой версии.
Root: HKCU; Subkey: "Software\Classes\Directory\shell\IconManager.ChangeIcon"; Flags: dontcreatekey uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Folder\shell\IconManager.ChangeIcon"; Flags: dontcreatekey uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\lnkfile\shell\IconManager.ChangeIcon"; Flags: dontcreatekey uninsdeletekey

[UninstallDelete]
; На случай, если приложение оставило временные файлы рядом с собой.
Type: filesandordirs; Name: "{app}\logs"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  AppDataDir: string;
  LibraryDir: string;
begin
  if CurUninstallStep = usUninstall then
  begin
    AppDataDir := ExpandConstant('{localappdata}\Icon Manager');
    if DirExists(AppDataDir) then
    begin
      if SuppressibleMsgBox(
        'Удалить также настройки, кэш и журналы Icon Manager?' + #13#10 +
        AppDataDir, mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
      begin
        DelTree(AppDataDir, True, True, True);
      end;
    end;

    LibraryDir := ExpandConstant('{userdocs}\Icon Manager');
    if DirExists(LibraryDir) then
    begin
      if SuppressibleMsgBox(
        'Удалить библиотеку иконок (файлы .ico, .svg и library.json)?' + #13#10 +
        LibraryDir + #13#10 + #13#10 +
        'Папки, для которых уже применены иконки из этой библиотеки, потеряют свои значки.',
        mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
      begin
        DelTree(LibraryDir, True, True, True);
      end;
    end;
  end;
end;
