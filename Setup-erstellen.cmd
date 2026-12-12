@echo off
REM Erstellt die Setup-Datei "Setup\ZammadDesk-Setup.exe" (Adminrechte nur, wenn der Zielordner sie braucht).
REM Voraussetzung: .NET 8 SDK. Der Setup-Rahmen wird mit dem in Windows enthaltenen .NET-Framework-Compiler gebaut.
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set STAGE=%~dp0obj\setup-stage
echo.
echo  ZammadDesk-Setup wird erstellt, bitte warten ...
echo.
if exist "%STAGE%" rmdir /s /q "%STAGE%"
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o "%STAGE%"
if errorlevel 1 goto :fehler
powershell -NoProfile -Command "[Diagnostics.FileVersionInfo]::GetVersionInfo('%STAGE%\ZammadDesk.exe').ProductVersion.Split('+')[0] + ' (' + (Get-Date -Format 'dd.MM.yyyy HH:mm') + ')'" > "%STAGE%\version.txt"
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /out:"%STAGE%\Uninstall.exe" /win32icon:app.ico /win32manifest:Installer\app.manifest /r:System.Windows.Forms.dll /r:System.Drawing.dll Installer\Uninstall.cs Installer\Common.cs
if errorlevel 1 goto :fehler
if not exist Setup mkdir Setup
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /out:"Setup\ZammadDesk-Setup.exe" /win32icon:app.ico /win32manifest:Installer\app.manifest /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
  /resource:"%STAGE%\ZammadDesk.exe",ZammadDesk.exe /resource:appsettings.json,appsettings.json ^
  /resource:"%STAGE%\Uninstall.exe",Uninstall.exe /resource:"%STAGE%\version.txt",version.txt ^
  Installer\Setup.cs Installer\Common.cs
if errorlevel 1 goto :fehler
echo.
echo  Fertig!  Setup-Datei: %~dp0Setup\ZammadDesk-Setup.exe
echo.
pause
exit /b 0
:fehler
echo.
echo  FEHLER beim Erstellen - siehe Meldungen oben.
pause
exit /b 1
