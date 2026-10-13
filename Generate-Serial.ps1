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

$cleanHwid = $Hwid.Trim().ToUpperInvariant()

# Algoritma Master HMAC-SHA256 Resmi AutoMAP
$MasterSecret = "AutoMAP-Jacob157-Commercial-Secret-2026-MasterKey-v1!"
$Base32Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ"

$hmac = [System.Security.Cryptography.HMACSHA256]::new([System.Text.Encoding]::UTF8.GetBytes($MasterSecret))
$hash = $hmac.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($cleanHwid))

$sb = [System.Text.StringBuilder]::new(20)
for ($i = 0; $i -lt 20; $i++) {
    $idx = $hash[$i % $hash.Length] -bxor $hash[($i + 7) % $hash.Length]
    $sb.Append($Base32Alphabet[$idx % $Base32Alphabet.Length]) | Out-Null
}

$raw = $sb.ToString()
$serialKey = $raw.Substring(0, 5) + "-" + $raw.Substring(5, 5) + "-" + $raw.Substring(10, 5) + "-" + $raw.Substring(15, 5)

# Salin otomatis ke Clipboard
try {
    if (Get-Command Set-Clipboard -ErrorAction SilentlyContinue) {
        Set-Clipboard -Value $serialKey
    } elseif ([System.Windows.Forms.Clipboard] -ne $null) {
        [System.Windows.Forms.Clipboard]::SetText($serialKey)
    }
} catch { }

Write-Host ""
Write-Host "========================================================" -ForegroundColor Green
Write-Host "HWID Pembeli : $cleanHwid" -ForegroundColor White
Write-Host "SERIAL KEY   : $serialKey" -ForegroundColor Yellow
Write-Host "========================================================" -ForegroundColor Green
Write-Host "[OK] Serial Key telah disalin ke Clipboard! (Tinggal Ctrl+V)" -ForegroundColor Green
Write-Host ""
return $serialKey
