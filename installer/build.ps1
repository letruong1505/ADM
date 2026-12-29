# Dựng bộ cài trên Windows (GitHub Actions): publish API + client, rồi biên dịch bằng Inno Setup ra 3 file trong thư mục out\:
#   AssetManager-Setup-x.y.z.exe        bộ cài cho máy mới (~95 MB), máy chủ chưa có SQL thì tự tải SQL Server Express từ Microsoft; đưa lên R2
#   AssetManager-Setup-DayDu-x.y.z.exe  bộ cài đầy đủ kèm sẵn SQL (~370 MB) cho máy không có Internet; chỉ lưu artifact (quá giới hạn R2 của wrangler)
#   AssetManager-CapNhat-x.y.z.exe      bộ cập nhật (không kèm SQL), dùng cho cập nhật online
param([switch]$SkipSqlDownload)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

[xml]$clientProj = Get-Content 'src/AssetManager.Client/AssetManager.Client.csproj'
[xml]$apiProj = Get-Content 'src/AssetManager.Api/AssetManager.Api.csproj'
$ver = ($clientProj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
$apiVer = ($apiProj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
if (-not $ver -or $ver -ne $apiVer) { throw "Số phiên bản client ($ver) và API ($apiVer) phải giống nhau." }
Write-Host "Phiên bản $ver"

Remove-Item -Recurse -Force pkg, out -ErrorAction SilentlyContinue
foreach ($p in @(@{ proj = 'src/AssetManager.Api/AssetManager.Api.csproj'; out = 'pkg/api' }, @{ proj = 'src/AssetManager.Client/AssetManager.Client.csproj'; out = 'pkg/client' })) {
    dotnet publish $p.proj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $p.out
    if ($LASTEXITCODE -ne 0) { throw "Publish lỗi: $($p.proj)" }
}

if (-not $SkipSqlDownload) {
    Invoke-WebRequest -Uri 'https://download.microsoft.com/download/3/8/d/38de7036-2433-4207-8eae-06e247e17b25/SQLEXPR_x64_ENU.exe' -OutFile 'pkg/SQLEXPR_x64_ENU.exe' -UseBasicParsing
    $size = (Get-Item 'pkg/SQLEXPR_x64_ENU.exe').Length
    if ($size -lt 100MB) { throw "File SQL tải về quá nhỏ: $size byte" }
}

# Inno Setup 6.5 trở lên (bản dịch tiếng Việt cần bản này).
choco upgrade innosetup -y --no-progress | Out-Host
$iscc = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
if (-not (Test-Path $iscc)) { throw 'Không tìm thấy ISCC.exe sau khi cài Inno Setup.' }

if (-not $SkipSqlDownload) {
    & $iscc /Qp "/DAppVer=$ver" /DWithSql=1 "/DOutName=AssetManager-Setup-DayDu-$ver" installer\AssetManager.iss
    if ($LASTEXITCODE -ne 0) { throw 'Biên dịch bộ cài đầy đủ lỗi.' }
}
& $iscc /Qp "/DAppVer=$ver" /DSqlOnline=1 "/DOutName=AssetManager-Setup-$ver" installer\AssetManager.iss
if ($LASTEXITCODE -ne 0) { throw 'Biên dịch bộ cài lỗi.' }
& $iscc /Qp "/DAppVer=$ver" "/DOutName=AssetManager-CapNhat-$ver" installer\AssetManager.iss
if ($LASTEXITCODE -ne 0) { throw 'Biên dịch bộ cập nhật lỗi.' }
Get-ChildItem out | ForEach-Object { Write-Host ("{0}  {1:N0} byte" -f $_.Name, $_.Length) }
"version=$ver" | Out-File -FilePath $env:GITHUB_OUTPUT -Append -Encoding utf8
