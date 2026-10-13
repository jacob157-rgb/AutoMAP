@echo off
echo ========================================================
echo   AutoMAP - Build Single File Executable (.exe)
echo ========================================================
echo.

set DOTNET_EXE=%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe
if not exist "%DOTNET_EXE%" set DOTNET_EXE=dotnet

echo [1/3] Menyiapkan paket driver Playwright embedded...
if not exist "%~dp0AutoMAP.App\Resources\playwright-driver.zip" (
    if exist "%~dp0publish-standalone\.playwright" (
        powershell -Command "New-Item -ItemType Directory -Path '%~dp0AutoMAP.App\Resources' -Force | Out-Null; Compress-Archive -Path '%~dp0publish-standalone\.playwright' -DestinationPath '%~dp0AutoMAP.App\Resources\playwright-driver.zip' -CompressionLevel Optimal -Force"
    )
)

echo [2/3] Membangun AutoMAP Single-File Executable...
"%DOTNET_EXE%" publish "%~dp0AutoMAP.App\AutoMAP.App.csproj" -c Release -r win-x64 -p:SelfContained=true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o "%~dp0publish-single-exe"

if %ERRORLEVEL% EQU 0 (
    echo [3/3] Membersihkan file sementara...
    if exist "%~dp0publish-single-exe\.playwright" rd /s /q "%~dp0publish-single-exe\.playwright" >nul 2>&1
    if exist "%~dp0publish-single-exe\AutoMAP.pdb" del /f /q "%~dp0publish-single-exe\AutoMAP.pdb" >nul 2>&1
    if exist "%~dp0publish-single-exe\playwright.ps1" del /f /q "%~dp0publish-single-exe\playwright.ps1" >nul 2>&1
    
    echo.
    echo ========================================================
    echo   BUILD BERHASIL! [1 FILE TUNGGAL SIAP DIKIRIM]
    echo   File EXE terletak di:
    echo   %~dp0publish-single-exe\AutoMAP.exe
    echo ========================================================
) else (
    echo.
    echo [ERROR] Gagal melakukan build. Periksa pesan error di atas.
)

pause

