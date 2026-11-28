#Requires -RunAsAdministrator
# Cài đặt thử phần mềm quản lý tài sản: SQL Server Express + API (dịch vụ Windows) + client.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$installDir = Join-Path $env:ProgramFiles 'AssetManager'
$serverDir = Join-Path $installDir 'Server'
$clientDir = Join-Path $installDir 'Client'
$instance = 'SQLEXPRESS'
$serviceName = 'AssetManagerApi'
$firewallName = 'AssetManager API (TCP 5000)'

Write-Host '== Bước 1/4: SQL Server Express' -ForegroundColor Cyan
$instanceKey = 'HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL'
$hasSql = (Test-Path $instanceKey) -and ((Get-ItemProperty $instanceKey).PSObject.Properties.Name -contains $instance)
if ($hasSql) {
    Write-Host 'Đã có SQL Server instance SQLEXPRESS, bỏ qua bước cài SQL.'
} else {
    Write-Host 'Đang cài SQL Server Express. Bước này có thể mất 10-20 phút, vui lòng chờ.'
    $sqlArgs = '/QS /ACTION=Install /FEATURES=SQLENGINE /INSTANCENAME=SQLEXPRESS /SQLSYSADMINACCOUNTS="BUILTIN\Administrators" /IACCEPTSQLSERVERLICENSETERMS /UPDATEENABLED=0 /SQLSVCSTARTUPTYPE=Automatic'
    $p = Start-Process -FilePath (Join-Path $root 'SQLEXPR_x64_ENU.exe') -ArgumentList $sqlArgs -Wait -PassThru
    if ($p.ExitCode -notin 0, 3010) { throw "Cài SQL Server thất bại, mã lỗi $($p.ExitCode)." }
}

Write-Host '== Bước 2/4: Sao chép phần mềm' -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $serverDir, $clientDir | Out-Null
Copy-Item -Path (Join-Path $root 'api\*') -Destination $serverDir -Recurse -Force
Copy-Item -Path (Join-Path $root 'client\*') -Destination $clientDir -Recurse -Force
# Client trên cùng máy kết nối API tại localhost. Máy khác trong LAN: sửa ServerAddress thành IP của máy này.
Set-Content -Path (Join-Path $clientDir 'appsettings.json') -Encoding UTF8 -Value '{ "ServerAddress": "http://localhost:5000" }'

Write-Host '== Bước 3/4: Dịch vụ API và tường lửa' -ForegroundColor Cyan
if (Get-Service $serviceName -ErrorAction SilentlyContinue) {
    Stop-Service $serviceName -Force -ErrorAction SilentlyContinue
    sc.exe delete $serviceName | Out-Null
    Start-Sleep -Seconds 2
}
sc.exe create $serviceName binPath= "`"$serverDir\AssetManager.Api.exe`"" start= auto DisplayName= "Quản lý tài sản - API" | Out-Null
sc.exe description $serviceName 'Máy chủ API phần mềm quản lý tài sản' | Out-Null
sc.exe failure $serviceName reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
if (-not (Get-NetFirewallRule -DisplayName $firewallName -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -DisplayName $firewallName -Direction Inbound -Protocol TCP -LocalPort 5000 -Action Allow | Out-Null
}
Start-Service $serviceName

Write-Host '== Bước 4/4: Kiểm tra và tạo lối tắt' -ForegroundColor Cyan
$ready = $false
for ($i = 0; $i -lt 40; $i++) {
    try {
        Invoke-RestMethod -Uri 'http://localhost:5000/api/setup/status' | Out-Null
        $ready = $true
        break
    } catch {
        Start-Sleep -Seconds 3
    }
}
$desktop = [Environment]::GetFolderPath('CommonDesktopDirectory')
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut((Join-Path $desktop 'Quan ly tai san.lnk'))
$shortcut.TargetPath = Join-Path $clientDir 'AssetManager.exe'
$shortcut.WorkingDirectory = $clientDir
$shortcut.Save()

if ($ready) {
    Write-Host 'Cài đặt xong. API đang chạy. Mở lối tắt "Quan ly tai san" trên màn hình để thiết lập tài khoản kế toán đầu tiên.' -ForegroundColor Green
} else {
    Write-Host 'Đã cài xong nhưng API chưa phản hồi. Mở services.msc, kiểm tra dịch vụ "Quản lý tài sản - API", hoặc gửi file nhật ký cho bên hỗ trợ.' -ForegroundColor Yellow
}
