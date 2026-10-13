param(
    [string]$Version = "1.0.0",
    [string]$ReleaseNotes = "Rilis resmi AutoMAP dengan fitur Auto-Update GitHub, putaran ulang NIK dari atas ketika semua sudah terpakai, serta penanganan blocker 'Pelanggan Tidak Dapat Transaksi di Pangkalan Ini'."
)

$ErrorActionPreference = "Stop"
$RepoOwner = "jacob157-rgb"
$RepoName = "AutoMAP"
$TagName = if ($Version.StartsWith("v")) { $Version } else { "v$Version" }
$CleanVer = $Version.TrimStart('v', 'V')

Write-Host "========================================================" -ForegroundColor Cyan
Write-Host "  AutoMAP - Build, Push & Publish GitHub Release ($TagName)" -ForegroundColor Cyan
Write-Host "========================================================" -ForegroundColor Cyan

# 1. Temukan dotnet.exe
$DotnetExe = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $DotnetExe)) { $DotnetExe = "dotnet" }

# 2. Pastikan playwright-driver.zip siap untuk embedded single-file
$DriverZip = Join-Path $PSScriptRoot "AutoMAP.App\Resources\playwright-driver.zip"
if (-not (Test-Path $DriverZip)) {
    $StandalonePw = Join-Path $PSScriptRoot "publish-standalone\.playwright"
    if (Test-Path $StandalonePw) {
        Write-Host "[1/5] Menyiapkan paket driver Playwright embedded..." -ForegroundColor Yellow
        New-Item -ItemType Directory -Path (Split-Path $DriverZip) -Force | Out-Null
        Compress-Archive -Path $StandalonePw -DestinationPath $DriverZip -CompressionLevel Optimal -Force
    }
}

# 3. Update versi di AutoMAP.App.csproj
$CsprojPath = Join-Path $PSScriptRoot "AutoMAP.App\AutoMAP.App.csproj"
$CsprojContent = Get-Content $CsprojPath -Raw
$CsprojContent = $CsprojContent -replace "<Version>.*?</Version>", "<Version>$CleanVer</Version>"
$CsprojContent = $CsprojContent -replace "<AssemblyVersion>.*?</AssemblyVersion>", "<AssemblyVersion>$CleanVer.0</AssemblyVersion>"
$CsprojContent = $CsprojContent -replace "<FileVersion>.*?</FileVersion>", "<FileVersion>$CleanVer.0</FileVersion>"
Set-Content -Path $CsprojPath -Value $CsprojContent -Encoding UTF8

# 4. Publish Single-File AutoMAP.exe
Write-Host "[2/5] Membangun Single-File Executable AutoMAP.exe (v$CleanVer)..." -ForegroundColor Yellow
$OutDir = Join-Path $PSScriptRoot "publish-single-exe"
& $DotnetExe publish "$CsprojPath" -c Release -r win-x64 `
    -p:Version=$CleanVer `
    -p:AssemblyVersion="$CleanVer.0" `
    -p:FileVersion="$CleanVer.0" `
    -p:SelfContained=true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o "$OutDir"

if ($LASTEXITCODE -ne 0) {
    throw "Gagal membangun AutoMAP.exe!"
}

# Bersihkan file sementara di publish-single-exe
Remove-Item -Path (Join-Path $OutDir ".playwright") -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path (Join-Path $OutDir "AutoMAP.pdb") -Force -ErrorAction SilentlyContinue
Remove-Item -Path (Join-Path $OutDir "playwright.ps1") -Force -ErrorAction SilentlyContinue

$ExePath = Join-Path $OutDir "AutoMAP.exe"
if (-not (Test-Path $ExePath)) {
    throw "File $ExePath tidak ditemukan!"
}

# 5. Commit & Push ke GitHub
Write-Host "[3/5] Menyinkronkan & Push Source Code ke GitHub ($RepoOwner/$RepoName)..." -ForegroundColor Yellow
if (-not (Test-Path (Join-Path $PSScriptRoot ".git"))) {
    git init
    git branch -M main
}

$remotes = git remote
if ($remotes -notcontains "origin") {
    git remote add origin "https://github.com/$RepoOwner/$RepoName.git"
} else {
    git remote set-url origin "https://github.com/$RepoOwner/$RepoName.git"
}

git add -A
$status = git status --porcelain
if ($status) {
    git commit -m "Release AutoMAP $TagName"
}
git push -u origin main --force

# 6. Ambil token GitHub dari Git Credential Manager untuk membuat Release & Upload Asset AutoMAP.exe
Write-Host "[4/5] Membuat GitHub Release $TagName..." -ForegroundColor Yellow
$credStr = ("protocol=https`nhost=github.com`n" | git credential fill) -join "`n"
if ($credStr -notmatch "password=([^\r\n]+)") {
    throw "Token GitHub tidak ditemukan di Git Credential Manager."
}
$Token = $Matches[1].Trim()

$Headers = @{
    "Authorization" = "Bearer $Token"
    "Accept"        = "application/vnd.github+json"
    "User-Agent"    = "AutoMAP-Release-Publisher"
    "X-GitHub-Api-Version" = "2022-11-28"
}

# Cek apakah release dengan tag ini sudah ada
$ReleaseObj = $null
try {
    $ReleaseObj = Invoke-RestMethod -Uri "https://api.github.com/repos/$RepoOwner/$RepoName/releases/tags/$TagName" -Headers $Headers -Method Get
    Write-Host "Release $TagName sudah ada, memperbarui asset..." -ForegroundColor Gray
} catch {
    $BodyJson = @{
        tag_name               = $TagName
        target_commitish       = "main"
        name                   = "AutoMAP $TagName"
        body                   = $ReleaseNotes
        draft                  = $false
        prerelease             = $false
        generate_release_notes = $false
    } | ConvertTo-Json -Depth 5

    $ReleaseObj = Invoke-RestMethod -Uri "https://api.github.com/repos/$RepoOwner/$RepoName/releases" `
        -Headers $Headers -Method Post -Body $BodyJson -ContentType "application/json; charset=utf-8"
}

# Hapus asset AutoMAP.exe lama pada release tersebut jika ada
if ($ReleaseObj.assets) {
    foreach ($asset in $ReleaseObj.assets) {
        if ($asset.name -eq "AutoMAP.exe") {
            Invoke-RestMethod -Uri "https://api.github.com/repos/$RepoOwner/$RepoName/releases/assets/$($asset.id)" -Headers $Headers -Method Delete
        }
    }
}

# 7. Upload AutoMAP.exe ke GitHub Release menggunakan curl.exe agar stabil untuk file besar
Write-Host "[5/5] Mengunggah AutoMAP.exe ke GitHub Release $TagName..." -ForegroundColor Yellow
$UploadUrl = ($ReleaseObj.upload_url -replace "\{\?name,label\}", "") + "?name=AutoMAP.exe"

$CurlOut = & curl.exe -sS -X POST `
    -H "Authorization: Bearer $Token" `
    -H "Accept: application/vnd.github+json" `
    -H "X-GitHub-Api-Version: 2022-11-28" `
    -H "Content-Type: application/octet-stream" `
    --data-binary "@$ExePath" `
    "$UploadUrl"

$UploadedAsset = $CurlOut | ConvertFrom-Json

Write-Host ""
Write-Host "========================================================" -ForegroundColor Green
Write-Host "  RILIS GITHUB BERHASIL DIPUBLIKASIKAN!" -ForegroundColor Green
Write-Host "  Tag Release : $TagName" -ForegroundColor Green
Write-Host "  Halaman     : $($ReleaseObj.html_url)" -ForegroundColor Green
Write-Host "  Unduh EXE   : $($UploadedAsset.browser_download_url)" -ForegroundColor Green
Write-Host "========================================================" -ForegroundColor Green

