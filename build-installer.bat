@echo off
setlocal
rem Membuat dist\Paynamic-Setup.exe. Butuh .NET 8 SDK dan Inno Setup 6.5+ (winget install JRSoftware.InnoSetup).
set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%LocalAppData%\Programs\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" (
  echo Inno Setup belum terpasang. Jalankan:  winget install JRSoftware.InnoSetup
  pause
  exit /b 1
)
dotnet publish Paynamic.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:DebugType=none -o dist-installer
if errorlevel 1 ( pause & exit /b 1 )
"%ISCC%" /Qp installer\Paynamic.iss
if errorlevel 1 ( pause & exit /b 1 )
echo Selesai: dist\Paynamic-Setup.exe
pause
