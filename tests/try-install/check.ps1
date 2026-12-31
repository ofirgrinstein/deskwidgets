# Run by CI on Windows: installs, updates and removes a release zip, first the usual way and then beside another copy.
param([Parameter(Mandatory)] [string] $Zip)
$ErrorActionPreference = 'Stop'
$home1 = "$env:LOCALAPPDATA\DeskWidgets"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
function Check($what, $ok) { if (-not $ok) { throw "FAILED: $what" }; "ok  $what" }
function Running($root) { [bool](Get-Process DeskWidgets -ErrorAction SilentlyContinue | Where-Object Path -eq "$root\app\DeskWidgets.exe") }
function Entry { (Get-ItemProperty $run -Name DeskWidgets -ErrorAction SilentlyContinue).DeskWidgets }

if (Test-Path $home1) { throw "$home1 exists. This check is only for a computer without DeskWidgets." }
$package = Join-Path $env:TEMP 'desk widgets package'
Expand-Archive $Zip $package -Force

'' | cmd /c "`"$package\install.cmd`" /autostart"
Start-Sleep 6
Check 'installed and running' (Running $home1)
Check 'starts at sign-in' ((Entry) -eq "`"$home1\app\DeskWidgets.exe`"")
Set-Content "$home1\notes.txt" 'keep me'
'' | cmd /c "`"$package\install.cmd`""
Start-Sleep 6
Check 'running after an update' (Running $home1)
Check 'an update keeps the files' ((Get-Content "$home1\notes.txt") -eq 'keep me')
$watch = [Diagnostics.Stopwatch]::StartNew()
cmd /c "`"$home1\stop.cmd`""
"stopped in $($watch.ElapsedMilliseconds) ms, code $LASTEXITCODE"
Get-Content "$home1\log.txt" -ErrorAction SilentlyContinue | ForEach-Object { "log: $_" }
Get-Process DeskWidgets -ErrorAction SilentlyContinue | ForEach-Object { "process $($_.Id), session $($_.SessionId), window '$($_.MainWindowTitle)', started $($_.StartTime)" }
$p = Start-Process "$home1\app\DeskWidgets.exe" -ArgumentList '--stop' -Wait -PassThru; "again: code $($p.ExitCode)"
Check 'stop.cmd' (-not (Running $home1))
cmd /c "`"$home1\start.cmd`""
Start-Sleep 4
Check 'start.cmd' (Running $home1)
'N' | cmd /c "`"$home1\uninstall.cmd`""
Check 'answering N removes nothing' (Running $home1)
'Y' | cmd /c "`"$home1\uninstall.cmd`""
Start-Sleep 2
Check 'uninstall removes the folder' (-not (Test-Path $home1))
Check 'uninstall removes the sign-in entry' (-not (Entry))

# Beside another copy.
New-Item -ItemType Directory "$home1\app" | Out-Null
Copy-Item "$package\app\*" "$home1\app" -Recurse
Set-Content "$home1\config.json" '{ }'
New-ItemProperty $run -Name DeskWidgets -Value "`"$home1\app\DeskWidgets.exe`"" -Force | Out-Null
Start-Process "$home1\app\DeskWidgets.exe"
Start-Sleep 5
Check 'the other copy runs' (Running $home1)
cmd /c "`"$home1\app\DeskWidgets.exe`" --stop"
Start-Sleep 4
function State { (Get-ChildItem $home1 -Recurse -File | Where-Object Name -ne 'log.txt' | Get-FileHash | ForEach-Object { $_.Path + $_.Hash }) -join "`n" }
$before = State
Start-Process "$home1\app\DeskWidgets.exe"
Start-Sleep 4
$trial = Join-Path $env:TEMP 'desk widgets trial'
New-Item -ItemType Directory $trial | Out-Null
Copy-Item $Zip, "$PSScriptRoot\1-install.cmd", "$PSScriptRoot\2-remove.cmd" $trial
'' | cmd /c "`"$trial\1-install.cmd`""
Start-Sleep 6
Check 'the trial runs' (Running "$trial\installed\DeskWidgets")
Check 'the other copy is closed' (-not (Running $home1))
Check 'the trial has its own settings' (Test-Path "$trial\installed\DeskWidgets\config.json")
Check 'the other copy is unchanged' ((State) -eq $before)
'Y' | cmd /c "`"$trial\2-remove.cmd`""
Start-Sleep 5
Check 'the trial is removed' (-not (Test-Path "$trial\installed\DeskWidgets"))
Check 'the other copy runs again' (Running $home1)
Check 'its files are unchanged' ((State) -eq $before)
Check 'its sign-in entry is unchanged' ((Entry) -eq "`"$home1\app\DeskWidgets.exe`"")
'Y' | cmd /c "`"$home1\app\DeskWidgets.exe`" --stop"
