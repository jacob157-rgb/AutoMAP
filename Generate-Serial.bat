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

set "EXE_PATH="
if exist "%~dp0publish-standalone\AutoMAP.App.exe" (
    set "EXE_PATH=%~dp0publish-standalone\AutoMAP.App.exe"
) else if exist "%~dp0publish\AutoMAP.App.exe" (
    set "EXE_PATH=%~dp0publish\AutoMAP.App.exe"
) else if exist "%~dp0AutoMAP.App\bin\Release\net10.0-windows\AutoMAP.App.exe" (
    set "EXE_PATH=%~dp0AutoMAP.App\bin\Release\net10.0-windows\AutoMAP.App.exe"
) else if exist "%~dp0AutoMAP.App\bin\Debug\net10.0-windows\AutoMAP.App.exe" (
    set "EXE_PATH=%~dp0AutoMAP.App\bin\Debug\net10.0-windows\AutoMAP.App.exe"
)

if "%EXE_PATH%"=="" (
    echo.
    echo [ERROR] File AutoMAP.App.exe belum ditemukan!
    echo Silakan jalankan publish atau compile terlebih dahulu.
    echo.
    pause
    exit /b 1
)

echo.
echo Sedang menghitung Serial Key resmi untuk HWID: !TARGET_HWID!...
echo.

powershell -NoProfile -ExecutionPolicy Bypass -Command "& '%EXE_PATH%' --keygen '!TARGET_HWID!' | Out-Host"

echo.
echo ========================================================
echo Selesai. Serial Key sudah otomatis disalin ke Clipboard.
echo Tinggal paste (Ctrl+V) ke chat WhatsApp atau pesan pembeli!
echo ========================================================
echo.
if "%~1"=="" pause
