; Bộ cài Quản lý tài sản (Inno Setup 6.5+). Dựng bằng installer\build.ps1, không chạy tay.
;   /DAppVer=1.2.0   số phiên bản (lấy từ AssetManager.Client.csproj)
;   /DSqlOnline=1    bộ cài (nhỏ, ~95 MB): máy chủ chưa có SQL thì tải SQL Server Express từ Microsoft khi cài
;   /DWithSql=1      bộ cài đầy đủ, kèm sẵn SQL Server Express (cho máy không có Internet)
;   không có cả hai  bộ cập nhật (nhỏ, chỉ cho máy đã cài)
;   /DOutName=...    tên file exe
#ifndef AppVer
  #define AppVer "0.0.0"
#endif
#define AppName "Quản lý tài sản"
#ifndef OutName
  #define OutName "AssetManager-Setup-" + AppVer
#endif

[Setup]
AppId={{8F3A6C2E-4B1D-4E7A-9C5F-2D8B1A6E3C90}
AppName={#AppName}
AppVersion={#AppVer}
AppVerName={#AppName} {#AppVer}
AppPublisher=Công ty TNHH Giải pháp & Ứng dụng công nghệ Nam Linh
AppPublisherURL=https://namlinh.com.vn
AppSupportURL=https://namlinh.com.vn
AppContact=Zalo 0968.646.853 - hotro@namlinh.com.vn
AppCopyright=© 2026 Công ty TNHH Giải pháp & Ứng dụng công nghệ Nam Linh
VersionInfoVersion={#AppVer}.0
VersionInfoCompany=Công ty TNHH Giải pháp & Ứng dụng công nghệ Nam Linh
VersionInfoDescription=Bộ cài {#AppName}
VersionInfoProductName={#AppName}
VersionInfoProductVersion={#AppVer}
DefaultDirName={autopf}\AssetManager
DisableDirPage=auto
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
LicenseFile=DIEU-KHOAN.txt
SetupIconFile=..\assets\app.ico
UninstallDisplayIcon={app}\Client\AssetManager.exe
UninstallDisplayName={#AppName}
WizardStyle=modern
OutputDir=..\out
OutputBaseFilename={#OutName}
Compression=lzma2/normal
SolidCompression=yes
CloseApplications=force
RestartApplications=no
UsePreviousSetupType=yes
SetupLogging=yes

[Languages]
Name: "vi"; MessagesFile: "Vietnamese.isl"

[Types]
Name: "server"; Description: "Máy chủ: cài đầy đủ (SQL Server Express, dịch vụ máy chủ và phần mềm)"
Name: "client"; Description: "Máy trạm: chỉ cài phần mềm, kết nối tới máy chủ trong mạng LAN"

[Components]
Name: "app"; Description: "Phần mềm Quản lý tài sản"; Types: server client; Flags: fixed
Name: "server"; Description: "Máy chủ: SQL Server Express, dịch vụ máy chủ (cổng 5000), tường lửa"; Types: server

[InstallDelete]
; Lối tắt của bộ cài cũ (bản 1.1.0 trở về trước).
Type: files; Name: "{commondesktop}\Quan ly tai san.lnk"

[Files]
Source: "..\pkg\client\*"; DestDir: "{app}\Client"; Components: app; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\pkg\api\*"; Excludes: "appsettings.json"; DestDir: "{app}\Server"; Components: server; Flags: ignoreversion recursesubdirs createallsubdirs
; Cấu hình máy chủ: chỉ chép lần đầu, cập nhật không ghi đè chỉnh sửa của khách.
Source: "..\pkg\api\appsettings.json"; DestDir: "{app}\Server"; Components: server; Flags: onlyifdoesntexist
Source: "DIEU-KHOAN.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "HUONG-DAN.txt"; DestDir: "{app}"; Flags: ignoreversion
#ifdef WithSql
Source: "..\pkg\SQLEXPR_x64_ENU.exe"; DestDir: "{tmp}"; Components: server; Flags: deleteafterinstall nocompression
#endif
; Chép sau cùng: chép xong là chạy thiết lập máy chủ.
Source: "server-setup.ps1"; DestDir: "{app}\Setup"; Components: server; Flags: ignoreversion; AfterInstall: RunServerSetup

[Icons]
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\Client\AssetManager.exe"; WorkingDir: "{app}\Client"
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\Client\AssetManager.exe"; WorkingDir: "{app}\Client"
Name: "{autoprograms}\Điều khoản sử dụng {#AppName}"; Filename: "{app}\DIEU-KHOAN.txt"

[Run]
Filename: "{app}\Client\AssetManager.exe"; Description: "Mở {#AppName}"; Flags: postinstall nowait skipifsilent runasoriginaluser
; Cập nhật từ trong phần mềm chạy ở chế độ im lặng: cài xong tự mở lại phần mềm.
Filename: "{app}\Client\AssetManager.exe"; Flags: nowait runasoriginaluser; Check: WizardSilent

[UninstallRun]
Filename: "{sys}\sc.exe"; Parameters: "stop AssetManagerApi"; Flags: runhidden; RunOnceId: "StopApi"
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM AssetManager.Api.exe"; Flags: runhidden; RunOnceId: "KillApi"
Filename: "{sys}\sc.exe"; Parameters: "delete AssetManagerApi"; Flags: runhidden; RunOnceId: "DeleteApi"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""AssetManager API (TCP 5000)"""; Flags: runhidden; RunOnceId: "DeleteFirewall"

[Code]
var
  ServerSetupFailed: Boolean;

// Thiết lập máy chủ lỗi thì bộ cài trả mã thoát 20 (cài im lặng và CI biết là lỗi).
function GetCustomSetupExitCode: Integer;
begin
  if ServerSetupFailed then Result := 20 else Result := 0;
end;

function SqlExpressInstalled: Boolean;
var
  Id: String;
begin
  Result := RegQueryStringValue(HKLM64, 'SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL', 'SQLEXPRESS', Id);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
#if !Defined(WithSql) && !Defined(SqlOnline)
  if WizardIsComponentSelected('server') and not SqlExpressInstalled then
  begin
    Result := 'Máy này chưa cài phần máy chủ. Bộ cập nhật chỉ dùng cho máy đã cài; hãy chạy bộ cài AssetManager-Setup.';
    Exit;
  end;
#endif
  // Dừng dịch vụ API cũ trước khi chép file, vì file exe đang chạy bị khóa.
  Exec(ExpandConstant('{sys}\sc.exe'), 'stop AssetManagerApi', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(2000);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM AssetManager.Api.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

procedure RunServerSetup;
var
  Code: Integer;
  Log, Params: String;
begin
  Log := ExpandConstant('{commonappdata}\AssetManager\cai-dat.log');
  if SqlExpressInstalled then
    WizardForm.StatusLabel.Caption := 'Đang thiết lập máy chủ: dịch vụ và tường lửa, vui lòng chờ...'
  else
#ifdef SqlOnline
    WizardForm.StatusLabel.Caption := 'Đang tải SQL Server Express từ Microsoft (khoảng 260 MB) và cài đặt. Lần cài đầu có thể mất 15-30 phút, vui lòng chờ...';
#else
    WizardForm.StatusLabel.Caption := 'Đang cài SQL Server Express, dịch vụ và tường lửa. Lần cài đầu có thể mất 10-20 phút, vui lòng chờ...';
#endif
  WizardForm.ProgressGauge.Style := npbstMarquee;
  Params := '-NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{app}\Setup\server-setup.ps1') + '"' +
            ' -AppDir "' + ExpandConstant('{app}') + '"' +
#ifdef WithSql
            ' -SqlSetup "' + ExpandConstant('{tmp}\SQLEXPR_x64_ENU.exe') + '"' +
#endif
#ifdef SqlOnline
            ' -SqlDownload' +
#endif
            ' -Log "' + Log + '"';
  if not Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Params, '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Code := -1;
  WizardForm.ProgressGauge.Style := npbstNormal;
  if Code = 3 then
    SuppressibleMsgBox('Đã cài xong nhưng dịch vụ máy chủ chưa phản hồi. Khởi động lại máy rồi mở phần mềm. Nếu vẫn lỗi, gửi tệp ' + Log + ' cho Nam Linh qua Zalo 0968.646.853.', mbInformation, MB_OK, IDOK)
  else if Code <> 0 then
  begin
    ServerSetupFailed := True;
    SuppressibleMsgBox('Thiết lập máy chủ chưa thành công (mã ' + IntToStr(Code) + '). Chi tiết trong tệp ' + Log + '. Chạy lại bộ cài, hoặc gửi tệp này cho Nam Linh qua Zalo 0968.646.853 để được hỗ trợ.', mbError, MB_OK, IDOK);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    SuppressibleMsgBox('Đã gỡ phần mềm. Dữ liệu tài sản vẫn được giữ trong SQL Server (database AssetManager); cài lại là dùng tiếp được.', mbInformation, MB_OK, IDOK);
end;
