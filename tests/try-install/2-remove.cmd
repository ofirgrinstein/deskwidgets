@echo off
rem Runs the real uninstall.cmd on the trial, then opens the copy in %LOCALAPPDATA%\DeskWidgets again, if there is one.
setlocal
set "TRIAL=%~dp0installed\DeskWidgets"
if not exist "%TRIAL%\uninstall.cmd" (echo The trial is not installed. & goto own)
setlocal
set "LOCALAPPDATA=%~dp0installed"
set "DESKWIDGETS_HOME=%TRIAL%"
cmd /c ""%TRIAL%\uninstall.cmd""
endlocal
if exist "%TRIAL%\app\DeskWidgets.exe" (echo The trial was not removed. & pause & exit /b 1)
:own
if exist "%LOCALAPPDATA%\DeskWidgets\app\DeskWidgets.exe" start "" "%LOCALAPPDATA%\DeskWidgets\app\DeskWidgets.exe"
pause
