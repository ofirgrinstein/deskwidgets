@echo off
rem Installs DeskWidgets-Setup.exe from beside this file into the folder "installed" here, to try it out.
rem A copy in %LOCALAPPDATA%\DeskWidgets, its settings and its sign-in entry are not touched. It is only closed meanwhile.
setlocal
if not exist "%~dp0DeskWidgets-Setup.exe" (echo DeskWidgets-Setup.exe was not found beside this file. & pause & exit /b 1)
set "DESKWIDGETS_HOME=%~dp0installed\DeskWidgets"
echo Installing...
"%~dp0DeskWidgets-Setup.exe" /SILENT "/DIR=%DESKWIDGETS_HOME%"
if errorlevel 1 (echo Installing failed. & pause & exit /b 1)
start "" "%DESKWIDGETS_HOME%\app\DeskWidgets.exe"
echo.
echo The trial is running. To remove it and return to your own copy, run 2-remove.cmd
pause
