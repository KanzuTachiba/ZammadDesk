@echo off
REM Erstellt ZammadDesk.exe im Unterordner "Ausgabe" und legt eine Verknuepfung auf dem Desktop an.
REM Voraussetzung: .NET 8 SDK (dotnet --list-sdks)
cd /d "%~dp0"
echo.
echo  ZammadDesk wird erstellt, bitte warten (beim ersten Mal ca. 1-2 Minuten) ...
echo.
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "%~dp0Ausgabe"
if errorlevel 1 (
  echo.
  echo  FEHLER beim Erstellen - siehe Meldungen oben.
  pause
  exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -Command "$l = Join-Path ([Environment]::GetFolderPath('Desktop')) 'ZammadDesk.lnk'; $s = (New-Object -ComObject WScript.Shell).CreateShortcut($l); $s.TargetPath = '%~dp0Ausgabe\ZammadDesk.exe'; $s.WorkingDirectory = '%~dp0Ausgabe'; $s.Save()"
echo.
echo  Fertig!
echo  Programm:     %~dp0Ausgabe\ZammadDesk.exe
echo  Verknuepfung: ZammadDesk auf dem Desktop
echo.
echo  Hinweis: Den Ordner "Ausgabe" nicht verschieben, sonst funktioniert die Verknuepfung nicht mehr.
pause
