# Run by CI on Windows: installs, updates and removes with DeskWidgets-Setup.exe, over the 1.0.0 zip, and beside another copy.
param([Parameter(Mandatory)] [string] $Setup)
$ErrorActionPreference = 'Stop'
$home1 = "$env:LOCALAPPDATA\DeskWidgets"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$listed = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\DeskWidgets_is1'
$shortcut = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\DeskWidgets.lnk"
$failed = @()
function Check($what, $ok) { if ($ok) { "ok  $what" } else { "FAILED  $what"; $script:failed += $what } }
function Running($root) { [bool](Get-Process DeskWidgets -ErrorAction SilentlyContinue | Where-Object Path -eq "$root\app\DeskWidgets.exe") }
function Entry { (Get-ItemProperty $run -Name DeskWidgets -ErrorAction SilentlyContinue).DeskWidgets }
function Install($options) {
    $p = Start-Process $Setup "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART `"/LOG=$env:TEMP\setup.log`" $options" -PassThru
    # Not -Wait: that also waits for the app, which Setup opens again after an update.
    $null = $p.Handle
    if (-not $p.WaitForExit(120000)) { Get-Content "$env:TEMP\setup.log" -Tail 60; throw 'Setup did not end.' }
    if ($p.ExitCode) { Get-Content "$env:TEMP\setup.log" -Tail 60; throw "Setup ended with $($p.ExitCode)" }
}
function Remove($options) { Start-Process "$home1\uninstall\unins000.exe" "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART $options" -Wait; Start-Sleep 2 }
function Open { Start-Process "$home1\app\DeskWidgets.exe"; Start-Sleep 5 }

if (Test-Path $home1) { throw "$home1 exists. This check is only for a computer without DeskWidgets." }

'--- New'
Install
Check 'installed' (Test-Path "$home1\app\DeskWidgets.exe")
Check 'in the list of apps' ((Get-ItemProperty $listed).DisplayName -eq 'DeskWidgets')
Check 'in the Start menu' (Test-Path $shortcut)
Check 'starts at sign-in' ((Entry) -eq "`"$home1\app\DeskWidgets.exe`"")
Open
Check 'runs' (Running $home1)

'--- Update'
Set-Content "$home1\notes.txt" 'keep me'
Set-Content "$home1\app\old.dll" 'from an older version'
Install
Start-Sleep 5
Check 'a running copy is replaced and opened again' (Running $home1)
Check 'the files are kept' ((Get-Content "$home1\notes.txt") -eq 'keep me')
Check 'old program files are gone' (-not (Test-Path "$home1\app\old.dll"))
Check 'still starts at sign-in' (Entry)
Install '/TASKS=""'
Check 'starting at sign-in can be turned off' (-not (Entry))
Install
Check 'and an update leaves it off' (-not (Entry))

'--- Remove'
Remove
Check 'the program is removed' (-not (Test-Path "$home1\app"))
Check 'the settings are kept' ((Get-Content "$home1\notes.txt") -eq 'keep me')
Check 'not in the list of apps' (-not (Test-Path $listed))
Check 'not in the Start menu' (-not (Test-Path $shortcut))
Install
Check 'installed again' (Entry)
Remove '/DELETEDATA=1'
Check 'removed with the settings' (-not (Test-Path $home1))
Check 'the sign-in entry is removed' (-not (Entry))

'--- Over the 1.0.0 zip'
$old = Join-Path $env:TEMP 'desk widgets 1.0.0'
curl.exe -sSfL -o "$env:TEMP\old.zip" https://github.com/ofirgrinstein/deskwidgets/releases/download/v1.0.0/DeskWidgets-1.0.0-win-x64.zip
if ($LASTEXITCODE) { throw 'Downloading 1.0.0 failed.' }
Expand-Archive "$env:TEMP\old.zip" $old -Force
foreach ($autostart in '', '/autostart') {
    '' | cmd /c "`"$old\install.cmd`" $autostart"
    Start-Sleep 6
    Check '1.0.0 runs' (Running $home1)
    Set-Content "$home1\notes.txt" 'from 1.0.0'
    $config = (Get-FileHash "$home1\config.json").Hash
    Install
    Start-Sleep 5
    Check 'updated from 1.0.0 and running' (Running $home1)
    Check 'its settings are kept' ((Get-Content "$home1\notes.txt") -eq 'from 1.0.0' -and (Get-FileHash "$home1\config.json").Hash -eq $config)
    Check 'its choice about sign-in is kept' ([bool](Entry) -eq [bool]$autostart)
    Check 'its command files are gone' (-not (Test-Path "$home1\*.cmd"))
    Remove '/DELETEDATA=1'
    Check 'everything is removed' (-not (Test-Path $home1) -and -not (Entry))
}

'--- Beside another copy'
Install
Set-Content "$home1\config.json" '{ }'
Open
Check 'the other copy runs' (Running $home1)
Start-Process "$home1\app\DeskWidgets.exe" '--stop' -Wait
function State { (Get-ChildItem $home1 -Recurse -File | Where-Object Name -ne 'log.txt' | Get-FileHash | ForEach-Object { $_.Path + $_.Hash }) -join "`n" }
$before = State
Open
$trial = Join-Path $env:TEMP 'desk widgets trial'
New-Item -ItemType Directory $trial | Out-Null
Copy-Item $Setup, "$PSScriptRoot\1-install.cmd", "$PSScriptRoot\2-remove.cmd" $trial
'' | cmd /c "`"$trial\1-install.cmd`""
Start-Sleep 6
Check 'the trial runs' (Running "$trial\installed\DeskWidgets")
Check 'the other copy is closed' (-not (Running $home1))
Check 'the trial has its own settings' (Test-Path "$trial\installed\DeskWidgets\config.json")
Check 'the other copy is unchanged' ((State) -eq $before)
'' | cmd /c "`"$trial\2-remove.cmd`""
Start-Sleep 5
Check 'the trial is removed' (-not (Test-Path "$trial\installed\DeskWidgets"))
Check 'the other copy runs again' (Running $home1)
Check 'its files are unchanged' ((State) -eq $before)
Check 'its entries are unchanged' ((Test-Path $listed) -and (Test-Path $shortcut) -and (Entry) -eq "`"$home1\app\DeskWidgets.exe`"")
Remove '/DELETEDATA=1'
if ($failed) { Get-Content "$env:TEMP\setup.log" -Tail 60; throw "FAILED: $($failed -join ', ')" }
