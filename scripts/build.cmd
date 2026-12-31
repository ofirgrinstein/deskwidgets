@echo off
rem Builds the app into dist\app. Needs the .NET 10 SDK.
setlocal
cd /d "%~dp0.."
where dotnet >nul 2>&1 || (echo The .NET 10 SDK is needed: https://dotnet.microsoft.com/download & exit /b 1)
dotnet publish src\DeskWidgets -c Release -o dist\app --nologo || exit /b 1
echo Built to dist\app. Now run scripts\install.cmd
