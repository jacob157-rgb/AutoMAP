@echo off
setlocal enabledelayedexpansion
title AutoMAP Serial Key Generator - Admin Jacob
color 0b

echo ========================================================
echo        AutoMAP Serial Key Generator (Admin Jacob)
echo ========================================================
echo.

set "TARGET_HWID=%~1"
if "%TARGET_HWID%"=="" (
    set /p "TARGET_HWID=Masukkan HWID Pembeli (contoh: AMAP-XXXX-XXXX-XXXX-XXXX): "
)

if "%TARGET_HWID%"=="" (
    echo.
    echo [ERROR] HWID tidak boleh kosong!
    echo.
    pause
    exit /b 1
)

echo.
echo Sedang menghitung Serial Key resmi untuk HWID: !TARGET_HWID!...
echo.

if exist "%~dp0Generate-Serial.ps1" (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Generate-Serial.ps1" -Hwid "!TARGET_HWID!"
) else (
    REM Tarik dan jalankan langsung dari GitHub repositori jacob157-rgb/AutoMAP
    powershell -NoProfile -ExecutionPolicy Bypass -Command "& ([scriptblock]::Create((Invoke-RestMethod 'https://raw.githubusercontent.com/jacob157-rgb/AutoMAP/main/Generate-Serial.ps1'))) -Hwid '!TARGET_HWID!'"
)

echo.
if "%~1"=="" pause
