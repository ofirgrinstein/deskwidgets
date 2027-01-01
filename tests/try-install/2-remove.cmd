@echo off
rem Removes the trial with its settings, then opens the copy in %LOCALAPPDATA%\DeskWidgets again, if there is one.
setlocal
set "TRIAL=%~dp0installed\DeskWidgets"
if not exist "%TRIAL%\uninstall\unins000.exe" (echo The trial is not installed. & goto own)
"%TRIAL%\uninstall\unins000.exe" /SILENT /DELETEDATA=1
if exist "%TRIAL%\app\DeskWidgets.exe" (echo The trial was not removed. & pause & exit /b 1)
echo The trial is removed.
:own
if exist "%LOCALAPPDATA%\DeskWidgets\app\DeskWidgets.exe" start "" "%LOCALAPPDATA%\DeskWidgets\app\DeskWidgets.exe"
pause
