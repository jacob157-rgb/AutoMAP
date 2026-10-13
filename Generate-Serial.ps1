param(
    [string]$Hwid
)

Write-Host "========================================================" -ForegroundColor Cyan
Write-Host "        AutoMAP Serial Key Generator (Admin Jacob)      " -ForegroundColor Yellow
Write-Host "========================================================" -ForegroundColor Cyan
Write-Host ""

if ([string]::IsNullOrWhiteSpace($Hwid)) {
    $Hwid = Read-Host "Masukkan HWID Pembeli (contoh: AMAP-XXXX-XXXX-XXXX-XXXX)"
}

if ([string]::IsNullOrWhiteSpace($Hwid)) {
    Write-Host "[ERROR] HWID tidak boleh kosong!" -ForegroundColor Red
    return
}

$Hwid = $Hwid.Trim()

$exePath = $null
$candidates = @(
    "$PSScriptRoot\publish-standalone\AutoMAP.App.exe",
    "$PSScriptRoot\publish\AutoMAP.App.exe",
    "$PSScriptRoot\AutoMAP.App\bin\Release\net10.0-windows\AutoMAP.App.exe",
    "$PSScriptRoot\AutoMAP.App\bin\Debug\net10.0-windows\AutoMAP.App.exe"
)

foreach ($path in $candidates) {
    if (Test-Path $path) {
        $exePath = $path
        break
    }
}

if (-not $exePath) {
    Write-Host "[ERROR] File AutoMAP.App.exe belum ditemukan! Silakan build proyek terlebih dahulu." -ForegroundColor Red
    return
}

& $exePath --keygen $Hwid | Out-Host

