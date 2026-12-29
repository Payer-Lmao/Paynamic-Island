# Paynamic Island 3.0

Dynamic Island untuk Windows 10 (2004+) dan Windows 11, native **.NET 8 + WPF**.

![Tampilan Paynamic Island](docs/tampilan.png)

## Unduh

1. Buka **[halaman Releases](https://github.com/Payer-Lmao/Paynamic-Island/releases)** dan unduh `Paynamic-Setup.exe`.
2. Klik dua kali, ikuti langkahnya, selesai. .NET sudah termasuk dan tidak perlu izin administrator.

Installer belum ditandatangani secara digital, jadi Windows bisa menampilkan SmartScreen. Klik **More info**, lalu **Run anyway**.

**Update:** jalankan installer versi baru, pengaturan dan data tetap aman. **Hapus:** Settings > Apps > Paynamic Island.

Tombol hijau **Code > Download ZIP** berisi kode sumber, bukan aplikasinya.

## Yang baru di 3.0

- **Gerak ditulis ulang.** Pegas dihitung dengan rumus eksak per frame, jadi geraknya sama di 60, 120, atau 144 Hz dan bisa disela kapan saja tanpa melompat. Ukuran pulau tidak lagi memicu tata letak ulang di tiap frame.
- **Sampul lagu menyatu.** Sampul di pil membesar menjadi sampul di panel, bukan sekadar memudar.
- **Notifikasi antre** dan punya tombol. Alarm serta waktu sholat tidak hilang saat pulau terbuka atau ada aplikasi layar penuh.
- **Baru:** kirim file ke HP lewat QR, foto area layar, sembunyi cepat, istirahat mata 20-20-20, penjaga fokus, pantau unduhan, kabar headphone dan internet, titik kamera/mikrofon, prakiraan hujan, tema Aurora dan Kertas, level robot, halaman Alat.

## Fitur

| Fitur | Keterangan |
|---|---|
| Musik dan lirik | Kontrol, geser posisi, lirik tersinkron. Klik baris lirik untuk melompat, geser lirik per 0,5 detik kalau meleset |
| Tanya Paynamic | `Ctrl+Alt+Spasi`. Gemini, OpenAI, atau Claude. AI bisa memasang alarm, timer, tugas, catatan, sesi fokus |
| Terjemah | `Tab` di panel Tanya. Bahasa asal dikenali otomatis, 800 karakter, 16 bahasa |
| Jawaban cepat | `12*8+4`, `200+10%`, `100 usd ke idr` terjawab sambil diketik, tanpa AI |
| Perintah | `/alarm 07:30 bangun`, `/timer 10 teh`, `/todo besok 14:00-15:00 rapat`, `/note`, `/fokus`, `/water 250`, `/help` |
| To-do dan kalender | Rentang waktu, pengingat, kalender pekan/bulan, Google Calendar lewat alamat iCal rahasia |
| Fokus | Pomodoro, timer, stopwatch, statistik sepekan, penjaga fokus (menegur saat membuka YouTube dan sejenisnya) |
| Sholat | Kota Indonesia dan dunia, 10 metode, lengkung matahari, tanggal Hijriah, pengingat, jeda musik, suara adzan milikmu |
| Widget | 10 jenis, tampil 3 berdampingan |
| Shelf | Seret file ke pulau, ambil lagi kapan saja. Riwayat clipboard 12 teks (hanya di memori) |
| Kirim ke HP | HP memindai QR, lalu mengunduh isi shelf atau mengirim file ke PC lewat Wi-Fi yang sama |
| Alat | Salin teks layar `Ctrl+Alt+T`, foto layar `Ctrl+Alt+S`, sembunyi cepat `Ctrl+Alt+B`, mikrofon, jangan ganggu, istirahat mata |
| Overlay | Volume, kecerahan, Caps Lock, bahasa keyboard, baterai, unduhan, perangkat suara |
| Robot | Muka LED dot-matrix, ekspresi, topi, level dari kebiasaan baik |
| Tampilan | Malam, Aurora, Kertas, iOS, Minecraft, Retro Y2K, Liquid Glass, gaya melayang atau notch |

Belum bisa: **menyalin notifikasi Windows** (WhatsApp dan lain-lain). Windows hanya mengizinkannya untuk aplikasi yang dipaketkan (MSIX).

## Build

Butuh .NET 8 SDK (`winget install Microsoft.DotNet.SDK.8`).

| Berkas | Hasil |
|---|---|
| `run-dev.bat` | langsung dijalankan |
| `build.bat` | `dist\Paynamic.exe`, kecil, butuh .NET 8 Desktop Runtime |
| `build-selfcontained.bat` | `dist-selfcontained\Paynamic.exe`, besar, tidak butuh apa-apa |
| `build-installer.bat` | `dist\Paynamic-Setup.exe`, butuh Inno Setup 6.5+ (`winget install JRSoftware.InnoSetup`) |

### Merilis versi baru

Naikkan `<Version>` di `Paynamic.csproj`, lalu buka **Releases > Draft a new release**, tulis tag baru dengan nomor yang sama, misalnya `v3.1.0`, dan klik **Publish release** (atau push tag itu lewat git). GitHub Actions membuat installer, mengujinya di Windows (pasang, buka, pakai, update, hapus), lalu memasangnya di rilis itu, sekitar lima menit. Untuk versi percobaan pakai tanda hubung, misalnya `v3.1.0-beta.1`, dan centang **Set as a pre-release**.

## Privasi

- API key dan alamat iCal terenkripsi (DPAPI). Pertanyaan AI dikirim langsung dari PC ke penyedia yang kamu pilih.
- Yang keluar dari PC: judul dan artis lagu ke LRCLIB (lirik), koordinat kota ke MET Norway (cuaca), permintaan kurs ke open.er-api.com, alamat iCal milikmu, dan pertanyaan AI.
- Robot hanya mengenali Ctrl+C/X/V, tombol foto layar, dan jumlah klik. Ketikan tidak dibaca atau disimpan.
- Riwayat clipboard hanya di memori dan melewati salinan yang ditandai pengelola kata sandi.
- Penjaga fokus memeriksa judul jendela di PC ini saja, dan hanya saat sesi fokus berjalan.
- Kirim ke HP hanya hidup selama dipakai, memakai tautan acak, dan mati sendiri setelah 10 menit menganggur. Isinya lewat HTTP biasa di jaringan lokal, jadi pakai di Wi-Fi yang kamu percaya.

## Struktur

```
App.xaml(.cs)             tray, siklus hidup
MainWindow.xaml(.cs)      pulau, jendela, mode, hotkey
MainWindow.Motion.cs      loop gerak, pegas, bentuk pulau
MainWindow.Toast.cs       antrean notifikasi dan overlay
MainWindow.Pages.cs       navigasi halaman           MainWindow.Checks.cs   tugas berkala
MainWindow.<Halaman>.cs   Music, Lyrics, Todo, Timer, Prayer, Widgets, Shelf, Notes, Tools, Ask
SettingsWindow.xaml(.cs)  pengaturan (dibangun lewat kode)
Controls/                 bentuk pulau, ikon, teks berjalan, tab, meter, muka robot
Core/                     logika murni tanpa UI (pegas, kalender, sholat, QR, hitungan, penyimpanan)
Services/                 media, audio, jaringan, cuaca, OCR, overlay, kirim ke HP, tema
installer/                skrip Inno Setup dan uji otomatis di Windows
Fonts/                    Inter dan turunan Press Start 2P bernama "PayUI Pixel" (jarak baris dilonggarkan), SIL OFL
```

Ikon: Phosphor Icons (MIT). Data: `%AppData%\Paynamic\` (settings.json, data.json, log.txt).

## Batasan

- Liquid Glass adalah kaca gelap tembus pandang, belum blur latar sungguhan.
- Overlay kecerahan hanya di laptop yang mendukung. Lirik tergantung isi LRCLIB.
- Waktu sholat adalah perhitungan astronomis, bisa selisih 1 sampai 2 menit dari jadwal resmi.
- Saat pertama memakai Kirim ke HP, Windows bisa meminta izin firewall. Pilih jaringan privat.
