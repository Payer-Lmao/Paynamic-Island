# Uji ujung ke ujung di Windows sungguhan: pasang, buka, pakai, timpa dengan versi yang sama, lalu hapus.
param([Parameter(Mandatory)][string]$Setup, [string]$Uji, [string]$Out = 'uji')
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
[DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
public static IntPtr Di(int x, int y) { Titik p; p.X = x; p.Y = y; return WindowFromPoint(p); }
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
public struct Titik { public int X, Y; }
public struct Kotak { public int L, T, R, B; }
public static string Info(IntPtr h) {
  if (h == IntPtr.Zero) return "tidak ada";
  var c = new System.Text.StringBuilder(80); GetClassName(h, c, 80); Kotak r; GetWindowRect(h, out r); uint pid; GetWindowThreadProcessId(h, out pid);
  string n = "?"; try { n = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; } catch { }
  return n + " [" + c + "] " + r.L + "," + r.T + " - " + r.R + "," + r.B;
}
public delegate bool Cb(IntPtr h, IntPtr l);
[DllImport("user32.dll")] public static extern bool EnumWindows(Cb c, IntPtr l);
[DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
[DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
[DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int s);
public static string Penuh(int w, int h) {
  int q; SHQueryUserNotificationState(out q); string o = "status " + q;
  EnumWindows(delegate(IntPtr x, IntPtr l) { Kotak r; GetWindowRect(x, out r); if (r.L <= 0 && r.T <= 0 && r.R >= w && r.B >= h) { int c; DwmGetWindowAttribute(x, 14, out c, 4); o += "\n    " + Info(x) + " tampil=" + IsWindowVisible(x) + " cloak=" + c; } return true; }, IntPtr.Zero);
  return o;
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


if ($Uji -eq 'isya') { Set-Date ([DateTime]::SpecifyKind([DateTime]'2026-12-29 12:27:18', 'Utc').ToLocalTime()) | Out-Null }
Start-Process $exe
for ($i = 0; $i -lt 60 -and -not (Get-Process Paynamic -ErrorAction SilentlyContinue | Where-Object { $_.TotalProcessorTime.TotalSeconds -gt 1 }); $i++) { Start-Sleep -Milliseconds 500 }
Start-Sleep 6; "Jam UTC $([DateTime]::UtcNow.ToString('HH:mm:ss'))"
if ($Uji -eq 'isya') {
  Ke $mid 22; Start-Sleep 2; Foto 'terbuka'
  foreach ($n in 1..3) { [Uji.Win]::mouse_event(0x0800, 0, 0, -120, [UIntPtr]::Zero); Start-Sleep -Milliseconds 900; Foto "h$n" }
  Ke 40 ($scr.Height - 120); Start-Sleep 2; Foto 'tertutup'
  "HASIL isya: buka $(Beda 'tertutup' 'terbuka')%, halaman $(Beda 'terbuka' 'h1')% $(Beda 'h1' 'h2')% $(Beda 'h2' 'h3')%"
  Start-Sleep 20; Ke $mid 22; Start-Sleep 2; Foto 'lagi'; "HASIL isya, 20 detik kemudian: buka $(Beda 'tertutup' 'lagi')%"
} else {
  Start-Sleep 8; Ke 40 ($scr.Height - 120); Start-Sleep 2; Foto 'tertutup'
  $h = [Uji.Win]::Di($mid, 20); "Pulau: $([Uji.Win]::Info($h))"
  foreach ($y in 40, 44, 48, 52, 58) {
    $r = ''
    foreach ($ms in 8, 20, 35, 200) {
      [void][Uji.Win]::SetCursorPos($mid, $y); Start-Sleep -Milliseconds $ms; $tembus = ([Uji.Win]::GetWindowLong($h, -20) -band 0x20) -ne 0
      [void][Uji.Win]::SetCursorPos($mid, 20); Start-Sleep -Milliseconds 900; Foto 'l'
      $r += " $ms ms: tembus=$tembus buka=$((Beda 'tertutup' 'l') -gt 8);"
      [void][Uji.Win]::SetCursorPos(40, $scr.Height - 120); Start-Sleep -Milliseconds 1000
    }
    "HASIL y=$y$r"
  }
}
