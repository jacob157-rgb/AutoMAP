@echo off
title AutoMAP Serial Key Generator (Tarik dari Git) - Admin Jacob
color 0a

echo ========================================================
echo   AutoMAP Serial Key Generator - Tarik dari GitHub
echo   Repositori: https://github.com/jacob157-rgb/AutoMAP
echo ========================================================
echo.

set "TARGET_HWID=%~1"
if "%TARGET_HWID%"=="" (
    set /p "TARGET_HWID=Masukkan HWID Pembeli (contoh: AMAP-XXXX-XXXX-XXXX-XXXX): "
)

if "%TARGET_HWID%"=="" (
    echo [ERROR] HWID tidak boleh kosong!
    pause
    exit /b 1
)

echo.
echo Menghubungi GitHub dan menghitung Serial Key...
powershell -NoProfile -ExecutionPolicy Bypass -Command "& ([scriptblock]::Create((Invoke-RestMethod 'https://raw.githubusercontent.com/jacob157-rgb/AutoMAP/main/Generate-Serial.ps1'))) -Hwid '%TARGET_HWID%'"

echo.
if "%~1"=="" pause
