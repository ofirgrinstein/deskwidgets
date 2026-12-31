@echo off
rem Installs the release zip beside this file the way a user would, but into the folder "installed" here.
rem A copy in %LOCALAPPDATA%\DeskWidgets, its settings and its sign-in entry are not touched. It is only closed meanwhile.
setlocal
set "ZIP="
for %%Z in ("%~dp0DeskWidgets-*-win-x64.zip") do set "ZIP=%%~fZ"
if not defined ZIP (echo The zip file was not found beside this file. & pause & exit /b 1)
if not exist "%~dp0package" mkdir "%~dp0package"
echo Extracting...
"%SystemRoot%\System32\tar.exe" -xf "%ZIP%" -C "%~dp0package"
if errorlevel 1 (echo Extracting failed. & pause & exit /b 1)

rem Only one copy runs at a time.
"%~dp0package\app\DeskWidgets.exe" --stop
ping -n 4 127.0.0.1 >nul

set "LOCALAPPDATA=%~dp0installed"
set "DESKWIDGETS_HOME=%~dp0installed\DeskWidgets"
call "%~dp0package\install.cmd"
if errorlevel 1 exit /b 1
echo.
echo The trial is running. To remove it and return to your own copy, run 2-remove.cmd
pause
