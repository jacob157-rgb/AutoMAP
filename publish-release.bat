@echo off
chcp 65001 >nul
set VERSION=%1
if "%VERSION%"=="" (
    set /p VERSION="Masukkan versi rilis baru (contoh: 1.0.0 atau 1.0.1) [default: 1.0.0]: "
)
if "%VERSION%"=="" set VERSION=1.0.0

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0publish-release.ps1" -Version "%VERSION%"
pause

