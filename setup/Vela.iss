[Setup]
AppId=ArtS3rg.Vela.Browser
AppName=Vela
AppVersion={#ProductVersion}
AppPublisher=artS3rg
AppPublisherURL=https://github.com/artS3rg/Vela
AppSupportURL=https://github.com/artS3rg/Vela/issues
AppUpdatesURL=https://github.com/artS3rg/Vela/releases/latest
DefaultDirName={localappdata}\Programs\Vela
DefaultGroupName=Vela
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\dist
OutputBaseFilename=VelaSetup
SetupIconFile=..\src\Vela.ico
UninstallDisplayIcon={app}\Vela.exe
UninstallDisplayName=Vela
VersionInfoCompany=artS3rg
VersionInfoDescription=Установка Vela
VersionInfoProductName=Vela
VersionInfoVersion={#ProductVersion}.2
WizardStyle=modern dynamic
WizardSmallImageFile=..\bin\setup\icons\Assets\Square150x150Logo.png
WizardImageFile=..\bin\setup\banner.bmp
Compression=lzma2/max
SolidCompression=yes
CloseApplications=no
RestartApplications=no
UsePreviousTasks=no
#ifdef SignedBuild
SignTool=vela
SignedUninstaller=yes
#endif

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Messages]
SelectTasksLabel2=Если нет WebView2 или .NET Framework 4.8, потребуется интернет. Для группировки установщик запросит временное доверие к подписи Vela на этом компьютере.
FinishedLabel=Vela установлена. Обновления доступны в браузере через «Настройки → Обновления».
ConfirmUninstall=Удалить Vela и её ярлыки? Закладки, история и другие данные профиля останутся на компьютере.

[Tasks]
Name: "startmenu"; Description: "Добавить Vela в меню «Пуск»"; GroupDescription: "Ярлыки"
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; GroupDescription: "Ярлыки"
Name: "grouping"; Description: "Включить группировку или перенести её из прежней папки Vela"; GroupDescription: "Диспетчер задач  ·  может потребоваться подтверждение администратора"; MinVersion: 10.0.19041

[Files]
Source: "..\deps\MicrosoftEdgeWebview2Setup.exe"; Flags: dontcopy
Source: "{#Browser}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\setup\icons\Assets\*.png"; DestDir: "{app}\Assets"; Flags: ignoreversion
Source: "..\bin\setup\icons\resources.pri"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\setup\Vela.Identity.exe"; DestDir: "{app}"; Flags: ignoreversion; MinVersion: 10.0.19041
Source: "..\dist\Vela.Identity.msix"; DestDir: "{app}"; Flags: ignoreversion; MinVersion: 10.0.19041
Source: "..\third-party\WebView2-*.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Vela"; Filename: "{app}\Vela.exe"; WorkingDir: "{app}"; Tasks: startmenu; Check: ShortcutFree('{userprograms}\Vela.lnk')
Name: "{userdesktop}\Vela"; Filename: "{app}\Vela.exe"; WorkingDir: "{app}"; Tasks: desktopicon; Check: ShortcutFree('{userdesktop}\Vela.lnk')

[Run]
Filename: "{app}\Vela.exe"; Description: "Запустить Vela"; Flags: postinstall nowait skipifsilent

[Code]
var
  RegistrationNote: String;
  RegistrationMoved: Boolean;

function ShortcutFree(LinkName: String): Boolean;
begin
  Result := not FileExists(ExpandConstant(LinkName));
end;

function HasFramework: Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM32, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release)
    and (Release >= 528040);
end;

function HasRuntime(Root: Integer): Boolean;
var
  Version: String;
  Parsed: Int64;
begin
  Result := RegQueryStringValue(Root, 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version)
    and StrToVersion(Version, Parsed) and (Parsed > 0);
end;

function OpenForWrite(Name: String; Access, Share, Security, Disposition, Flags, Template: LongWord): THandle;
  external 'CreateFileW@kernel32.dll stdcall';
function CloseFileHandle(Handle: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';

function FileBlocked(Name: String; Access: LongWord): Boolean;
var
  Handle: THandle;
begin
  Result := False;
  if not FileExists(Name) then exit;
  { Open an existing file without truncating it. Windows refuses write access to a mapped EXE. }
  Handle := OpenForWrite(Name, Access, 0, 0, 3, 0, 0);
  Result := Handle = THandle(-1);
  if not Result then CloseFileHandle(Handle);
end;

function BrowserLocked: Boolean;
begin
  Result := FileBlocked(ExpandConstant('{app}\Vela.exe'), $40000000);
end;

function InitializeUninstall: Boolean;
begin
  Result := not BrowserLocked;
  if not Result then SuppressibleMsgBox('Закройте Vela и повторите удаление. Если браузер уже закрыт, проверьте доступ к папке установки.', mbError, MB_OK, IDOK);
end;

function BrowserCheck: String;
var
  FileName: String;
  Installed, Bundled: Int64;
begin
  Result := '';
  FileName := ExpandConstant('{app}\Vela.exe');
  if not FileExists(FileName) then exit;
  if BrowserLocked then begin
    Result := 'Закройте Vela и повторите установку. Если браузер уже закрыт, проверьте доступ к папке установки.';
    exit;
  end;
  if not FileExists(ExpandConstant('{app}\unins000.dat')) then begin
    Result := 'В папке уже есть отдельная копия Vela. Переместите её перед установкой. Файлы оставлены на месте.';
    exit;
  end;
  if GetPackedVersion(FileName, Installed) and StrToVersion('{#ProductVersion}.0', Bundled)
      and (ComparePackedVersion(Installed, Bundled) > 0) then
    Result := 'У вас уже более новая версия Vela. Установка старой версии отменена.';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
  Page: TOutputProgressWizardPage;
begin
  Result := BrowserCheck;
  if Result <> '' then exit;
  if not WizardSilent and WizardIsTaskSelected('grouping') and
     FileBlocked(ExpandConstant('{localappdata}\VelaBrowser\active.lock'), $80000000) then begin
    Result := 'Перед переносом группировки закройте все окна Vela, включая старую копию, и повторите установку. Так браузер успеет сохранить вкладки.';
    exit;
  end;
  if HasFramework and (HasRuntime(HKLM32) or HasRuntime(HKCU)) then exit;
  Page := CreateOutputProgressPage('Компоненты Microsoft', 'Загрузка и установка недостающих компонентов');
  Page.Show;
  try
    try
      if not HasFramework then begin
        Page.SetText('Установка .NET Framework 4.8…', 'Подтвердите установку компонента Microsoft.');
        DownloadTemporaryFile('https://go.microsoft.com/fwlink/?LinkId=2085155', 'ndp48-web.exe',
          '0bba3094588c4bfec301939985222a20b340bf03431563dec8b2b4478b06fffa', nil);
        if not ShellExec('', ExpandConstant('{tmp}\ndp48-web.exe'), '/passive /norestart', '',
            SW_SHOWNORMAL, ewWaitUntilTerminated, Code) then begin
          Result := 'Не удалось запустить установщик .NET Framework 4.8.';
          exit;
        end;
        if (Code = 3010) or (Code = 1641) then begin
          NeedsRestart := True;
          Result := 'Завершите установку .NET Framework, перезагрузите Windows и повторите установку Vela.';
          exit;
        end;
        if not HasFramework then begin
          Result := 'Установите .NET Framework 4.8 и повторите попытку.';
          exit;
        end;
      end;
      if not (HasRuntime(HKLM32) or HasRuntime(HKCU)) then begin
        Page.SetText('Установка Microsoft Edge WebView2…', 'Не закрывайте установщик до завершения загрузки.');
        ExtractTemporaryFile('MicrosoftEdgeWebview2Setup.exe');
        if not Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebview2Setup.exe'), '/silent /install', '',
            SW_HIDE, ewWaitUntilTerminated, Code) or not (HasRuntime(HKLM32) or HasRuntime(HKCU)) then
          Result := 'WebView2 не установлен. Проверьте подключение к интернету и повторите попытку.';
      end;
    except
      Result := 'Не удалось установить компоненты Microsoft. ' + GetExceptionMessage;
    end;
  finally
    Page.Hide;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if (CurStep <> ssPostInstall) or WizardSilent or not WizardIsTaskSelected('grouping') then exit;
  WizardForm.StatusLabel.Caption := 'Регистрация Vela для диспетчера задач…';
  if not Exec(ExpandConstant('{app}\Vela.Identity.exe'), '--register', '', SW_SHOWNORMAL, ewWaitUntilTerminated, Code) then Code := 5;
  Log('Vela package registration result ' + IntToStr(Code));
  case Code of
    0: exit;
    2: RegistrationNote := 'Уже зарегистрирована другая версия пакета Vela. Привязка сохранена.';
    3: RegistrationNote := 'Регистрация отменена. Vela будет работать без группировки процессов.';
    6: RegistrationNote := 'Проверьте временный сертификат Vela в хранилище «Доверенные лица» компьютера.';
    7: RegistrationNote := 'Закройте окна Vela и запустите установщик ещё раз, чтобы перенести группировку.';
    8: RegistrationNote := 'Перенести группировку не удалось. Windows сохранила привязку к прежней папке. Профиль не изменён.';
    9: RegistrationNote := 'Windows не подтвердила регистрацию новой или прежней папки. Закройте Vela и повторите установку с группировкой. Профиль не изменён.';
    10: RegistrationMoved := True;
    else RegistrationNote := 'Windows не подтвердила группировку. Браузер установлен и может работать без неё.';
  end;
end;

procedure CurPageChanged(Page: Integer);
begin
  if (Page = wpFinished) and RegistrationMoved then
    WizardForm.FinishedLabel.Caption := 'Vela установлена. Группировка процессов перенесена в новую папку. Обычный профиль браузера сохранён.';
  if (Page = wpFinished) and (RegistrationNote <> '') then
    MsgBox(RegistrationNote, mbInformation, MB_OK);
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Code: Integer;
begin
  if (Step <> usUninstall) or not FileExists(ExpandConstant('{app}\Vela.registration')) then exit;
  if not Exec(ExpandConstant('{app}\Vela.Identity.exe'), '--remove', '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then begin
    SuppressibleMsgBox('Не удалось снять регистрацию Vela. Закройте браузер и повторите удаление.', mbError, MB_OK, IDOK);
    Abort;
  end;
end;
