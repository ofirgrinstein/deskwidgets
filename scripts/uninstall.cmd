@echo off
rem Stops the app, removes the sign-in entry and deletes %LOCALAPPDATA%\DeskWidgets.
rem The Windows wallpaper was never changed, so nothing else needs restoring.
set "ROOT=%LOCALAPPDATA%\DeskWidgets"
echo This deletes the app together with your settings, connected links, tasks and note:
echo   %ROOT%
choice /m "Continue"
if errorlevel 2 exit /b 1
if exist "%ROOT%\app\DeskWidgets.exe" "%ROOT%\app\DeskWidgets.exe" --stop
ping -n 3 127.0.0.1 >nul
rem Only the entry of this copy.
set "RUN=HKCU\Software\Microsoft\Windows\CurrentVersion\Run"
reg query "%RUN%" /v DeskWidgets 2>nul | find /i "%ROOT%\app\DeskWidgets.exe" >nul && reg delete "%RUN%" /v DeskWidgets /f >nul
cd /d "%TEMP%"
echo DeskWidgets removed.
(goto) 2>nul & rmdir /s /q "%ROOT%"
