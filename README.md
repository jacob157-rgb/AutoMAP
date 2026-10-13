# ⚡ AutoMAP - Otomasi Merchant Subsiditepat LPG Pertamina

Aplikasi desktop Windows modern berbasis **WPF (.NET 10)** dan **Playwright** untuk otomasi transaksi pencatatan penjualan gas LPG 3 Kg pada portal resmi **Merchant Subsiditepat LPG Pertamina** (`https://subsiditepatlpg.mypertamina.id`).

---

## 🌟 Fitur Unggulan

### 1. 🔄 Auto-Update Langsung dari GitHub Release
- **Pengecekan Otomatis**: Setiap kali aplikasi dibuka, sistem otomatis memeriksa rilis terbaru di [GitHub Releases AutoMAP](https://github.com/jacob157-rgb/AutoMAP/releases).
- **Pop-up Pembaruan**: Menampilkan jendela pembaruan dengan catatan rilis, ukuran file, dan hitung mundur auto-update.
- **Self-Replacing Executable**: Mengunduh `AutoMAP.exe` baru dan mengganti file `.exe` yang sedang berjalan secara otomatis di sistem Windows tanpa perlu instal ulang atau menghapus file manual.
- **Tombol Manual**: Tersedia tombol `🔄 Cek Update` di header aplikasi untuk mengecek pembaruan kapan saja.

### 2. 🔁 Putaran Ulang NIK Otomatis dari Paling Atas
- Sistem memproses setiap pelanggan **1 tabung terlebih dahulu berurutan dari atas ke bawah** (No. 1, 2, 3, dst.).
- **Ketika semua NIK sudah terpakai**: Jika stok tabung di pangkalan masih ada (`> 0`) dan kuota bulanan belum mencapai batas maksimal (`< 10/10`), sistem **otomatis me-reset status putaran dan mengulang kembali dari NIK paling atas (No. 1)**.
- Riwayat kuota bulanan dan catatan nomor transaksi struk (`No. Trx: LPG...`) tetap tersimpan aman.

### 3. 🛡️ Penanganan Blocker Pintar & Pembersihan Otomatis
Sistem secara otomatis mendeteksi kendala pada portal Pertamina dan mengambil tindakan yang tepat:
- **Pelanggan Tidak Dapat Transaksi di Pangkalan Ini**: Otomatis klik tombol `TUTUP`, menghapus NIK tersebut secara permanen dari daftar profil, dan langsung lanjut memproses NIK berikutnya.
- **NIK Belum 17 Tahun**: Otomatis menutup form input, menghapus NIK secara permanen dari sistem, dan lanjut ke NIK berikutnya.
- **Status Meninggal (Dukcapil)**: Menghapus data NIK secara permanen agar tidak dicoba lagi di masa mendatang.
- **Pelanggan Tidak Terdaftar**: Otomatis klik tombol `TUTUP`, menghapus NIK secara permanen dari database profil.
- **Wajib Upload Foto KTP**: Dihapus secara permanen dari sistem dan lanjut ke NIK berikutnya.
- **Wajib NIB / Usaha Mikro**: Dihapus secara permanen dari sistem (hanya pelanggan Rumah Tangga yang diproses).
- **Melebihi Batas Kewajaran (Limit Kuota Bulanan)**: Ditangguhkan untuk sisa bulan kalender berjalan, dan otomatis aktif kembali pada tanggal 1 bulan berikutnya.

### 4. 📦 Deteksi Stok Kosong (0 Tabung) & Auto-Logout
- Membaca sisa stok tabung secara real-time pada dashboard Merchant Pertamina.
- Jika stok habis (`0 Tabung`), akun merchant otomatis **Logout**, sesi browser ditutup, dan jendela peringatan `StockAlertWindow` muncul di layar monitor.

### 5. 🧩 Slider Captcha Puzzle Bypass
- Algoritma cerdas berbasis *Edge Contour Luminance Gradient Matching* untuk menyelesaikan puzzle slider captcha secara otomatis tanpa intervensi pengguna.

### 6. 👥 Manajemen Multi-Profil Pangkalan Terisolasi
- Mengelola banyak akun pangkalan sekaligus (misal: *Pangkalan Pa Faiq*, *Pangkalan Teh Anah*, dll.).
- Data NIK tersimpan rapi dalam format JSON lokal per profil.
- Deteksi jadwal operasional dinamis harian (Senin, Selasa, Rabu, Kamis, Jumat, Sabtu, Minggu).

### 7. 🔐 Lisensi Mesin Permanen (HWID + HMAC-SHA256)
- Terkunci per perangkat menggunakan Hardware ID unik Windows (`AMAP-XXXX-XXXX-XXXX-XXXX`).
- Aktivasi 1 kali untuk seumur hidup (lisensi permanen).

---

## 🔑 Generator Serial Key (Khusus Admin Jacob)

Untuk mengaktivasi perangkat pembeli, Admin dapat men-generate Serial Key resmi melalui dua cara:

### Cara 1: Tarik & Jalankan Langsung dari Git (Online - Tanpa Perlu File Lokal / Clone Repo)
Admin dapat membuka **PowerShell** di komputer mana saja dan menjalankan perintah 1-baris berikut:

```powershell
irm https://raw.githubusercontent.com/jacob157-rgb/AutoMAP/main/Generate-Serial.ps1 | iex
```

Atau dengan menyertakan HWID langsung:
```powershell
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/jacob157-rgb/AutoMAP/main/Generate-Serial.ps1))) -Hwid "AMAP-XXXX-XXXX-XXXX-XXXX"
```

> **Catatan**: Serial Key yang dihasilkan akan **otomatis disalin ke Clipboard**. Tinggal tekan `Ctrl+V` pada chat WhatsApp pembeli.

### Cara 2: Jalankan dari File Lokal
Jika repo sudah di-clone atau file tersedia di lokal:
- Cukup dobel-klik file **`Generate-Serial.bat`** (atau **`Generate-Serial-Online.bat`**).
- Masukkan HWID yang muncul di layar aplikasi pembeli.

---

## 🛠️ Cara Membangun Executable (.exe Tunggal)

Untuk membuat file executable mandiri (`AutoMAP.exe`) yang siap didistribusikan ke pengguna:

1. Pastikan .NET 10 SDK telah terpasang.
2. Dobel-klik file **`build-exe.bat`**.
3. Hasil build single-file siap pakai akan berada di:
   ```
   publish-single-exe\AutoMAP.exe
   ```

---

## 🚀 Alur Rilis & Pembaruan Aplikasi (GitHub)

- **Update Source Code**:
  ```bash
  git add -A
  git commit -m "Pembaruan kode"
  git push origin main
  ```
- **Publikasi Rilis Baru ke GitHub**:
  Jalankan file **`publish-release.bat`** (atau `publish-release.ps1 -Version "1.0.1"`). Script akan otomatis:
  1. Mem-build `AutoMAP.exe` single-file versi baru.
  2. Menyinkronkan dan push kode ke GitHub.
  3. Membuat GitHub Release baru dengan asset `AutoMAP.exe`.
  4. Aplikasi pengguna yang sedang berjalan akan otomatis mendeteksi update tersebut saat dibuka!

---

## 💻 Spesifikasi Sistem
- **Sistem Operasi**: Windows 10 / Windows 11 (64-bit)
- **Runtime**: Self-contained .NET 10 Windows Desktop (tanpa perlu install .NET manual)
- **Browser Automation**: Playwright Chromium (diunduh otomatis 1x saat aplikasi pertama kali dibuka)

---

**Made by [jacob157](https://github.com/jacob157-rgb)**
