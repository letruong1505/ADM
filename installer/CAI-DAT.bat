@echo off
chcp 65001 >nul
rem Tự nâng quyền quản trị, chờ tiến trình cài đặt chạy xong rồi mới thoát.
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs -Wait"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1"
pause
