@echo off
rem For a copy built from source. Everyone else uses DeskWidgets-Setup.exe from the Releases page.
rem Copies the app to %LOCALAPPDATA%\DeskWidgets and starts it. Needs no administrator rights and keeps your settings.
rem   install.cmd            install or update, and start
rem   install.cmd /autostart also start at sign-in (one per-user value in HKCU\...\Run)
setlocal
set "HERE=%~dp0"
set "ROOT=%LOCALAPPDATA%\DeskWidgets"
set "SRC=%HERE%..\dist\app"
if not exist "%SRC%\DeskWidgets.exe" (
  echo DeskWidgets.exe was not found. Run build.cmd first.
  pause
  exit /b 1
)

if exist "%ROOT%\app\DeskWidgets.exe" "%ROOT%\app\DeskWidgets.exe" --stop
ping -n 3 127.0.0.1 >nul

robocopy "%SRC%" "%ROOT%\app" /MIR /NJH /NJS /NFL /NDL /NP /R:5 /W:2 >nul
if errorlevel 8 (echo Copy failed & pause & exit /b 1)
for %%F in (start stop uninstall) do copy /y "%HERE%%%F.cmd" "%ROOT%\%%F.cmd" >nul

if /i "%~1"=="/autostart" (
  reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v DeskWidgets /t REG_SZ /d "\"%ROOT%\app\DeskWidgets.exe\"" /f >nul
  echo Starts at sign-in: on
) else (
  echo To start at every sign-in: install.cmd /autostart
)

start "" "%ROOT%\app\DeskWidgets.exe"
echo Installed to %ROOT%
