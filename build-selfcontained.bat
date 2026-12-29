@echo off
rem Versi mandiri (~70 MB): tidak butuh .NET terpasang di PC tujuan.
dotnet publish Paynamic.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist-selfcontained
if errorlevel 1 ( pause & exit /b 1 )
echo Selesai: dist-selfcontained\Paynamic.exe
pause
