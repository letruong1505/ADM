# Thiết lập phần máy chủ sau khi bộ cài đã chép file: SQL Server Express, dịch vụ API (Windows service), tường lửa.
# Bộ cài AssetManager-Setup.exe gọi tệp này với quyền quản trị. Mã thoát: 0 = xong; 3 = xong nhưng API chưa phản hồi; khác = lỗi.
param(
    [Parameter(Mandatory = $true)][string]$AppDir,
    [string]$SqlSetup = '',
    [Parameter(Mandatory = $true)][string]$Log
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Log) | Out-Null
Start-Transcript -Path $Log -Append | Out-Null

$serverDir = Join-Path $AppDir 'Server'
$instance = 'SQLEXPRESS'
$serviceName = 'AssetManagerApi'
$firewallName = 'AssetManager API (TCP 5000)'
$dbName = 'AssetManager'
$instanceKey = 'HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL'

function Test-DatabaseAttached {
    # Database đang gắn vào SQL thì file .mdf/.ldf là file đang dùng, không phải file sót.
    try {
        $cn = New-Object System.Data.SqlClient.SqlConnection "Server=.\$instance;Database=master;Integrated Security=True;Connect Timeout=15"
        $cn.Open()
        $cmd = $cn.CreateCommand()
        $cmd.CommandText = "SELECT DB_ID(N'$dbName')"
        $id = $cmd.ExecuteScalar()
        $cn.Close()
        return -not ($id -is [System.DBNull] -or $null -eq $id)
    } catch {
        Write-Host "Không hỏi được SQL Server ($($_.Exception.Message)); coi như database đang dùng, không di chuyển file."
        return $true
    }
}

try {
    Write-Host "== $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') Bắt đầu thiết lập máy chủ tại $AppDir"

    Write-Host '== Bước 1/5: SQL Server Express'
    $hasSql = (Test-Path $instanceKey) -and ((Get-ItemProperty $instanceKey).PSObject.Properties.Name -contains $instance)
    if ($hasSql) {
        Write-Host 'Đã có SQL Server instance SQLEXPRESS, bỏ qua bước cài SQL.'
    } else {
        if (-not $SqlSetup -or -not (Test-Path $SqlSetup)) {
            throw 'Máy này chưa có SQL Server Express. Hãy dùng bộ cài đầy đủ AssetManager-Setup (không phải bộ cập nhật).'
        }
        Write-Host 'Đang cài SQL Server Express, có thể mất 10-20 phút.'
        $sqlArgs = '/QS /ACTION=Install /FEATURES=SQLENGINE /INSTANCENAME=SQLEXPRESS /SQLSYSADMINACCOUNTS="BUILTIN\Administrators" /IACCEPTSQLSERVERLICENSETERMS /UPDATEENABLED=0 /SQLSVCSTARTUPTYPE=Automatic'
        $p = Start-Process -FilePath $SqlSetup -ArgumentList $sqlArgs -Wait -PassThru
        if ($p.ExitCode -notin 0, 3010) { throw "Cài SQL Server thất bại, mã lỗi $($p.ExitCode)." }
    }

    $instanceId = (Get-ItemProperty $instanceKey).$instance
    $sqlService = "MSSQL`$$instance"
    $dataRoot = (Get-ItemProperty "HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\$instanceId\Setup").SQLDataRoot
    $dataDir = Join-Path $dataRoot 'DATA'

    Write-Host '== Bước 2/5: Đảm bảo SQL Server đang chạy'
    $svc = Get-Service $sqlService -ErrorAction SilentlyContinue
    if (-not $svc) { throw "Không tìm thấy dịch vụ $sqlService. Gỡ SQL cũ hoặc liên hệ Nam Linh." }
    if ($svc.Status -ne 'Running') {
        Set-Service $sqlService -StartupType Automatic
        Start-Service $sqlService
        Write-Host 'Đã khởi động SQL Server.'
    }

    Write-Host '== Bước 3/5: Kiểm tra file database còn sót lại'
    # File .mdf/.ldf còn sót từ lần cài trước (không gắn vào SQL) làm API lỗi khi tạo database. Chuyển sang thư mục sao lưu, không xóa.
    $leftovers = @(Get-ChildItem -Path $dataDir -Filter "$dbName*" -ErrorAction SilentlyContinue)
    if ($leftovers.Count -eq 0) {
        Write-Host 'Không có file cũ.'
    } elseif (Test-DatabaseAttached) {
        Write-Host 'Database đang dùng, giữ nguyên dữ liệu.'
    } else {
        $backupDir = Join-Path $env:SystemDrive ('AssetManager-old-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
        New-Item -ItemType Directory -Force -Path $backupDir | Out-Null
        foreach ($f in $leftovers) { Move-Item -Path $f.FullName -Destination $backupDir }
        Write-Host "Đã chuyển $($leftovers.Count) file cũ sang $backupDir"
    }

    Write-Host '== Bước 4/5: Dịch vụ API và tường lửa'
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

    Write-Host '== Bước 5/5: Chờ máy chủ phản hồi (lần đầu tạo database có thể mất vài phút)'
    for ($i = 0; $i -lt 60; $i++) {
        try {
            Invoke-RestMethod -Uri 'http://localhost:5000/api/setup/status' -TimeoutSec 5 | Out-Null
            Write-Host 'Máy chủ đã chạy.'
            Stop-Transcript | Out-Null
            exit 0
        } catch { Start-Sleep -Seconds 3 }
    }
    Write-Host 'Đã cài xong nhưng máy chủ chưa phản hồi. Xem Event Viewer > Windows Logs > Application, nguồn AssetManagerApi.'
    Stop-Transcript | Out-Null
    exit 3
} catch {
    Write-Host "LỖI: $($_.Exception.Message)"
    Stop-Transcript | Out-Null
    exit 1
}
