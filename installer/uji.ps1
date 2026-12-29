# Uji ujung ke ujung di Windows sungguhan: pasang, buka, pakai, timpa dengan versi yang sama, lalu hapus.
param([Parameter(Mandatory)][string]$Setup, [string]$Out = 'uji')
$ErrorActionPreference = 'Stop'
$Out = (New-Item -ItemType Directory -Force $Out).FullName
$Setup = (Resolve-Path $Setup).Path
$app = "$env:LOCALAPPDATA\Programs\Paynamic"; $exe = "$app\Paynamic.exe"; $data = "$env:APPDATA\Paynamic"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$link = [Environment]::GetFolderPath('Programs') + '\Paynamic Island.lnk'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Namespace Uji -Name Win -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint f, uint x, uint y, int d, UIntPtr e);
[DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr e);
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Titik p);
[DllImport("user32.dll")] public static extern bool GetCursorPos(out Titik p);
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Kotak r);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
public struct Titik { public int X, Y; }
public struct Kotak { public int L, T, R, B; }
public static string Info(IntPtr h) {
  if (h == IntPtr.Zero) return "tidak ada";
  var c = new System.Text.StringBuilder(80); GetClassName(h, c, 80); Kotak r; GetWindowRect(h, out r); uint pid; GetWindowThreadProcessId(h, out pid);
  string n = "?"; try { n = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; } catch { }
  return n + " [" + c + "] " + r.L + "," + r.T + " - " + r.R + "," + r.B;
}
public static string Kursor() { Titik p; if (!GetCursorPos(out p)) return "kursor tidak terbaca"; return p.X + "," + p.Y + " di atas " + Info(WindowFromPoint(p)); }
'@
$fail = @()
function Cek($ok, $nama) { if ($ok) { "LULUS  $nama" } else { "GAGAL  $nama"; $script:fail += $nama; "::error::$nama" } }
$scr = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $mid = [int]($scr.Width / 2)
function Foto($nama) {
  $b = New-Object Drawing.Bitmap $scr.Width, ([Math]::Min(420, $scr.Height)); $g = [Drawing.Graphics]::FromImage($b)
  try { $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $b.Save("$Out\$nama.png") } catch { "tidak bisa memotret: $_" }
  $g.Dispose(); $b.Dispose()
}
# Persen titik yang berubah jelas antara dua foto (contoh tiap 4 piksel)
function Beda($a, $b) {
  $p = New-Object Drawing.Bitmap "$Out\$a.png"; $q = New-Object Drawing.Bitmap "$Out\$b.png"; $n = 0; $d = 0
  for ($y = 0; $y -lt $p.Height; $y += 4) { for ($x = 0; $x -lt $p.Width; $x += 4) {
    $c = $p.GetPixel($x, $y); $e = $q.GetPixel($x, $y); $n++
    if ([Math]::Abs($c.R - $e.R) + [Math]::Abs($c.G - $e.G) + [Math]::Abs($c.B - $e.B) -gt 40) { $d++ }
  } }
  $p.Dispose(); $q.Dispose(); [Math]::Round(100 * $d / $n, 1)
}
function Ke($x, $y) { [void][Uji.Win]::SetCursorPos($x - 3, $y); Start-Sleep -Milliseconds 30; [void][Uji.Win]::SetCursorPos($x, $y); [Uji.Win]::mouse_event(1, 1, 0, 0, [UIntPtr]::Zero) }
function Hidup { [bool](Get-Process Paynamic -ErrorAction SilentlyContinue) }
function Pasang($ket) {
  $p = Start-Process $Setup -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TASKS=autostart /LOG=`"$Out\pasang-$ket.txt`"" -Wait -PassThru
  Cek ($p.ExitCode -eq 0) "pasang ($ket), kode $($p.ExitCode)"
}

"Windows $([Environment]::OSVersion.Version), layar $($scr.Width)x$($scr.Height)"
Pasang 'baru'
Cek (Test-Path $exe) 'berkas aplikasi ada'
Cek (Test-Path $link) 'pintasan Start Menu ada'
Cek ((Get-ItemProperty $run).Paynamic -eq "`"$exe`"") 'autostart mengarah ke aplikasi'

function Nyalakan {
  Start-Process $exe
  for ($i = 0; $i -lt 60 -and -not (Get-Process Paynamic -ErrorAction SilentlyContinue | Where-Object { $_.TotalProcessorTime.TotalSeconds -gt 1 }); $i++) { Start-Sleep -Milliseconds 500 }
  Start-Sleep 6
}
Foto '0-sebelum'; Nyalakan; Cek (Hidup) 'aplikasi menyala'; Foto '1-awal'
"Jendela depan: $([Uji.Win]::Info([Uji.Win]::GetForegroundWindow()))"
"Pulau tampil: berubah $(Beda '0-sebelum' '1-awal')%"
# Pengingat sholat sengaja ditahan saat ditunjuk kursor. Matikan supaya hasil uji tidak bergantung pada jam berapa uji berjalan.
Get-Process Paynamic | Stop-Process -Force; Start-Sleep 1
[void](New-Item -ItemType Directory -Force $data)
$set = if (Test-Path "$data\settings.json") { Get-Content "$data\settings.json" -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
$set | Add-Member PrayerAlerts $false -Force; [IO.File]::WriteAllText("$data\settings.json", ($set | ConvertTo-Json -Depth 20))
Nyalakan
Ke $mid 22; Start-Sleep -Milliseconds 250; Foto '2-membuka'; Start-Sleep 2; Foto '3-terbuka'
"Kursor: $([Uji.Win]::Kursor())"
foreach ($n in 1..8) { [Uji.Win]::mouse_event(0x0800, 0, 0, -120, [UIntPtr]::Zero); Start-Sleep -Milliseconds 900; Foto "4-halaman$n" }
Ke 40 ($scr.Height - 120); Start-Sleep 2; Foto '5-tertutup'
# Kursor singgah di bayangan pulau (yang tembus klik), pindah sekali ke pulau, lalu diam
$buka = 0; $kali = 0
foreach ($y in 48, 58) { foreach ($ms in 20, 35, 200) {
  [void][Uji.Win]::SetCursorPos($mid, $y); Start-Sleep -Milliseconds $ms
  [void][Uji.Win]::SetCursorPos($mid, 20); Start-Sleep -Milliseconds 900; Foto 'lompat'; $kali++
  if ((Beda '5-tertutup' 'lompat') -gt 8) { $buka++ }
  [void][Uji.Win]::SetCursorPos(40, $scr.Height - 120); Start-Sleep -Milliseconds 1000
} }
Cek ($buka -eq $kali) "membuka walau kursor lewat bayangan ($buka dari $kali)"
Ke 40 ($scr.Height - 120); Start-Sleep 2
foreach ($k in 0x11, 0x12, 0x20) { [Uji.Win]::keybd_event($k, 0, 0, [UIntPtr]::Zero) }
foreach ($k in 0x20, 0x12, 0x11) { [Uji.Win]::keybd_event($k, 0, 2, [UIntPtr]::Zero) }
Start-Sleep 2; [Windows.Forms.SendKeys]::SendWait('12*8{+}4'); Start-Sleep 1; Foto '6-tanya'
[Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 1; [Windows.Forms.SendKeys]::SendWait('/todo uji installer{ENTER}'); Start-Sleep 1; Foto '7-perintah'
[Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 2; Foto '8-selesai'
Cek (Hidup) 'aplikasi bertahan setelah dipakai'
$buka = Beda '5-tertutup' '3-terbuka'; Cek ($buka -gt 8) "pulau membuka saat disentuh dan menutup lagi (berubah $buka%)"
$hal = @(Beda '3-terbuka' '4-halaman1'); foreach ($n in 2..8) { $hal += Beda "4-halaman$($n - 1)" "4-halaman$n" }
Cek (-not ($hal | Where-Object { $_ -lt 0.5 })) "roda mouse mengganti halaman (berubah $($hal -join '%, ')%)"
$tanya = Beda '5-tertutup' '6-tanya'; Cek ($tanya -gt 8) "panel Tanya tampil (berubah $tanya%)"
Cek ((Test-Path "$data\data.json") -and (Select-String 'uji installer' "$data\data.json" -Quiet)) 'pintasan, kotak Tanya, dan penyimpanan data'
$p = Get-Process Paynamic -ErrorAction SilentlyContinue; if ($p) { "Memori $([int]($p.WorkingSet64 / 1MB)) MB, CPU $([int]$p.TotalProcessorTime.TotalSeconds) dtk" }

Pasang 'timpa'
Cek (-not (Hidup)) 'versi lama ditutup sebelum ditimpa'
Cek (Select-String 'uji installer' "$data\data.json" -Quiet) 'data tetap ada setelah update'
Start-Process $exe; Start-Sleep 8; Cek (Hidup) 'menyala lagi setelah update'; Foto '9-setelah-update'

$u = Get-ChildItem "$app\unins*.exe" | Select-Object -First 1
Start-Process $u.FullName -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Wait
for ($i = 0; $i -lt 20 -and (Test-Path $exe); $i++) { Start-Sleep -Milliseconds 500 }
Cek (-not (Hidup) -and -not (Test-Path $exe)) 'aplikasi terhapus'
Cek (-not (Test-Path $link)) 'pintasan terhapus'
Cek (-not (Get-ItemProperty $run).Paynamic) 'autostart terhapus'
Cek (Test-Path "$data\data.json") 'data tidak ikut terhapus'

$log = "$data\log.txt"
if (Test-Path $log) { Copy-Item $log $Out; '--- log aplikasi ---'; $l = Get-Content $log; $l | Select-Object -First 80; foreach ($x in ($l -match '^\[' | Select-Object -Unique -First 8)) { "::warning::log aplikasi: $x" } }
if ($fail) { throw "$($fail.Count) pemeriksaan gagal" }
'Semua pemeriksaan lulus.'
