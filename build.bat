@echo off
setlocal
where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET SDK 8 belum terpasang. Jalankan:  winget install Microsoft.DotNet.SDK.8
  pause
  exit /b 1
)
echo Membangun Paynamic Island (satu file .exe, ringan)...
dotnet publish Paynamic.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:PublishReadyToRun=true -o dist
if errorlevel 1 (
  echo.
  echo Build gagal. Salin pesan error di atas dan kirim ke Claude.
  pause
  exit /b 1
)
echo.
echo Selesai: dist\Paynamic.exe
echo (Butuh .NET 8 Desktop Runtime. Kalau belum ada: winget install Microsoft.DotNet.DesktopRuntime.8)
pause
