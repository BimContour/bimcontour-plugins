; BimContour.Revit — единый установщик (Inno Setup) для всех поддерживаемых версий Revit
; (2022–2027). Кладёт add-in host + плагины-модули в per-user папку
; %APPDATA%\Autodesk\Revit\Addins\<год>\ для каждого года.
;
; Источник payload — подпапка dist\ (рядом с этим скриптом), собранная из publish-вывода
; Nice3point.Revit.Sdk (см. workflow .github/workflows/release-contour.yml). Структура:
;
;   dist\
;     Revit2022\BimContour.Revit.Host.addin + BimContour.Revit.Host\*.dll, docs-for-user\*.md
;     Revit2023\...
;     ...
;     Revit2027\...
;
; EULA: установщик показывает лицензионное соглашение на языке мастера, без принятия
; дальше не пускает. После установки пишет маркер {app}\BimContour\eula-accepted.json,
; дублирует версию в HKCU\Software\BimContour и отправляет обезличенный факт на
; POST /api/installer/accept. Тексты — installer\assets\EULA-ru.txt и EULA-en.txt,
; выгружаются со страницы https://sandboxforge.tech/eula (make eula-text в сайте).
;
; Сборка:
;   ISCC.exe BimContour.Revit.Setup.iss
; с переопределением версии:
;   ISCC.exe /DMyAppVersion=1.2.3 BimContour.Revit.Setup.iss
; и при необходимости версии EULA или адреса отчёта:
;   ISCC.exe /DEulaVersion=2026-12-01-1 /DEulaReportUrl=https://sandboxforge.tech/api/installer/accept ...

#ifndef MyAppVersion
  #define MyAppVersion "0.0.0"
#endif

; Версия EULA должна совпадать с legal.eulaVersion на сайте — иначе плагин
; покажет соглашение повторно, а сервер ответит 409 на отчёт установщика.
#ifndef EulaVersion
  #define EulaVersion "2026-11-28-1"
#endif

#ifndef EulaReportUrl
  #define EulaReportUrl "https://sandboxforge.tech/api/installer/accept"
#endif

[Setup]
AppId={{BA46761A-A46B-4B49-A1DC-40112034F22E}
AppName=BimContour.Revit
AppVersion={#MyAppVersion}
AppVerName=BimContour.Revit {#MyAppVersion}
AppPublisher=BimContour
AppPublisherURL=https://github.com/BimContour/bimcontour-plugins
DefaultDirName={userappdata}\Autodesk\Revit\Addins
DisableDirPage=yes
DisableProgramGroupPage=yes
OutputDir=release
OutputBaseFilename=BimContour.Revit.Setup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
SetupLogging=yes
; LicenseFile задаётся для каждого языка в [Languages]: русский и English.
ShowLanguageDialog=auto

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"; LicenseFile: "assets\EULA-ru.txt"
Name: "english"; MessagesFile: "compiler:Default.isl"; LicenseFile: "assets\EULA-en.txt"

[CustomMessages]
russian.MustAcceptEula=Чтобы продолжить установку, примите условия лицензионного соглашения.
english.MustAcceptEula=You must accept the Licence Agreement to continue the installation.

; Ставим payload всех шести лет безусловно: папки для не установленных у пользователя
; версий Revit просто пустуют, а при установке Revit в будущем add-in уже на месте.
[Files]
Source: "dist\Revit2022\BimContour.Revit.Host.addin"; DestDir: "{app}\2022"; Flags: ignoreversion
Source: "dist\Revit2022\BimContour.Revit.Host\*"; DestDir: "{app}\2022\BimContour.Revit.Host"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\Revit2023\BimContour.Revit.Host.addin"; DestDir: "{app}\2023"; Flags: ignoreversion
Source: "dist\Revit2023\BimContour.Revit.Host\*"; DestDir: "{app}\2023\BimContour.Revit.Host"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\Revit2024\BimContour.Revit.Host.addin"; DestDir: "{app}\2024"; Flags: ignoreversion
Source: "dist\Revit2024\BimContour.Revit.Host\*"; DestDir: "{app}\2024\BimContour.Revit.Host"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\Revit2025\BimContour.Revit.Host.addin"; DestDir: "{app}\2025"; Flags: ignoreversion
Source: "dist\Revit2025\BimContour.Revit.Host\*"; DestDir: "{app}\2025\BimContour.Revit.Host"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\Revit2026\BimContour.Revit.Host.addin"; DestDir: "{app}\2026"; Flags: ignoreversion
Source: "dist\Revit2026\BimContour.Revit.Host\*"; DestDir: "{app}\2026\BimContour.Revit.Host"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "dist\Revit2027\BimContour.Revit.Host.addin"; DestDir: "{app}\2027"; Flags: ignoreversion
Source: "dist\Revit2027\BimContour.Revit.Host\*"; DestDir: "{app}\2027\BimContour.Revit.Host"; Flags: ignoreversion recursesubdirs createallsubdirs
; MCP-сервер (stdio → локальный мост): один экземпляр на установку, версии Revit независимы,
; путь к нему показывает окно плагина на вкладке «Сервер».
Source: "dist\McpServer\*"; DestDir: "{app}\BimContour.Revit.Mcp.Server"; Flags: ignoreversion recursesubdirs createallsubdirs

[Registry]
; Версия принятой EULA. Плагин при первом запуске сравнивает её с GET /api/eula
; и не показывает соглашение повторно. Обновляется при каждой установке.
Root: HKCU; Subkey: "Software\BimContour"; ValueType: string; ValueName: "EulaVersion"; ValueData: "{#EulaVersion}"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\BimContour"; ValueType: string; ValueName: "InstallerVersion"; ValueData: "{#MyAppVersion}"; Flags: uninsdeletevalue

; Подчищаем папки payload и пустые годовые каталоги при удалении.
[UninstallDelete]
Type: filesandordirs; Name: "{app}\2022\BimContour.Revit.Host"
Type: filesandordirs; Name: "{app}\2023\BimContour.Revit.Host"
Type: filesandordirs; Name: "{app}\2024\BimContour.Revit.Host"
Type: filesandordirs; Name: "{app}\2025\BimContour.Revit.Host"
Type: filesandordirs; Name: "{app}\2026\BimContour.Revit.Host"
Type: filesandordirs; Name: "{app}\2027\BimContour.Revit.Host"
Type: filesandordirs; Name: "{app}\BimContour.Revit.Mcp.Server"
Type: files; Name: "{app}\BimContour\eula-accepted.json"
Type: dirifempty; Name: "{app}\BimContour"
Type: dirifempty; Name: "{app}\2022"
Type: dirifempty; Name: "{app}\2023"
Type: dirifempty; Name: "{app}\2024"
Type: dirifempty; Name: "{app}\2025"
Type: dirifempty; Name: "{app}\2026"
Type: dirifempty; Name: "{app}\2027"

[Code]
var
  AcceptanceReported: Boolean;

{ Без выбранного «принимаю» мастер дальше не идёт. Штатная страница лицензии
  позволяет выбрать отказ — этот обработчик не даёт обойти её кнопкой Next. }
function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID = wpLicense then
  begin
    if not WizardForm.LicenseAcceptedRadio.Checked then
    begin
      MsgBox(ExpandConstant('{cm:MustAcceptEula}'), mbError, MB_OK);
      Result := False;
    end;
  end;
end;

{ Отправляет обезличенный факт принятия EULA на сервер. Ошибка сети не должна
  ломать установку: офлайн-инсталляция остаётся рабочей, маркер пишется локально. }
procedure ReportAcceptance;
var
  Request: Variant;
  Body: String;
begin
  if AcceptanceReported then Exit;
  AcceptanceReported := True;

  try
    Body := '{"eulaAccepted":true,"eulaVersion":"{#EulaVersion}",' +
            '"installerVersion":"{#MyAppVersion}"}';

    Request := CreateOleObject('WinHttp.WinHttpRequest.5.1');
    Request.Open('POST', '{#EulaReportUrl}', False);
    Request.SetRequestHeader('Content-Type', 'application/json');
    Request.SetTimeouts(3000, 3000, 3000, 3000);
    Request.Send(Body);
  except
    { Сервер недоступен — установку не прерываем. }
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  MarkerPath, Marker: String;
begin
  if CurStep = ssPostInstall then
  begin
    { Локальный маркер: плагин видит, что EULA принята при установке. }
    try
      MarkerPath := ExpandConstant('{app}\BimContour\eula-accepted.json');
      Marker := '{"eulaVersion":"{#EulaVersion}",' +
                '"installerVersion":"{#MyAppVersion}",' +
                '"acceptedAt":"' + GetDateTimeString('yyyy-mm-dd hh:nn:ss', '-', ':') + '"}';
      ForceDirectories(ExtractFileDir(MarkerPath));
      SaveStringToFile(MarkerPath, Marker, False);
    except
      { Если записать не удалось, установка продолжается: активация всё равно
        потребует принятия EULA на стороне сервера. }
    end;

    ReportAcceptance;
  end;
end;
