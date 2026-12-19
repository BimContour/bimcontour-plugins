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
; Установщик не показывает лицензионное соглашение: проект распространяется по MIT.
;
; Сборка:
;   ISCC.exe BimContour.Revit.Setup.iss
; с переопределением версии:
;   ISCC.exe /DMyAppVersion=1.2.3 BimContour.Revit.Setup.iss

#ifndef MyAppVersion
  #define MyAppVersion "0.0.0"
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
ShowLanguageDialog=auto

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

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
Type: dirifempty; Name: "{app}\2022"
Type: dirifempty; Name: "{app}\2023"
Type: dirifempty; Name: "{app}\2024"
Type: dirifempty; Name: "{app}\2025"
Type: dirifempty; Name: "{app}\2026"
Type: dirifempty; Name: "{app}\2027"
