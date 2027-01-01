# Builds dist\DeskWidgets-Setup.exe. Needs the .NET 10 SDK and Inno Setup 6.7 or later (https://jrsoftware.org/isdl.php).
param([string] $Version = '0.0.0')
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot\.."
$app = 'dist\win-x64\app'
if (Test-Path $app) { Remove-Item $app -Recurse }
dotnet publish src/DeskWidgets -c Release -r win-x64 --self-contained true -p:Version=$Version -o $app
if ($LASTEXITCODE) { throw 'Building the app failed.' }
$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 was not found.' }
& $iscc /Q "/DVersion=$Version" installer\DeskWidgets.iss
if ($LASTEXITCODE) { throw 'Building the installer failed.' }
Get-Item dist\DeskWidgets-Setup.exe
