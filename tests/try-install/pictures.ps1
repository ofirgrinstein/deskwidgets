# Run by CI on Windows: pictures of the installer's pages in both languages.
param([Parameter(Mandatory)] [string] $Setup, [Parameter(Mandatory)] [string] $Folder)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
function Picture($name) {
    $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = [Drawing.Bitmap]::new($b.Width, $b.Height)
    $g = [Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size); $g.Dispose()
    $bmp.Save("$Folder\$name.png"); $bmp.Dispose()
}
foreach ($lang in 'en', 'he') {
    $p = Start-Process $Setup "/LANG=$lang" -PassThru
    Start-Sleep 5; Picture "setup-$lang-1"
    [Windows.Forms.SendKeys]::SendWait('{ENTER}')
    Start-Sleep 15; Picture "setup-$lang-2"
    [Windows.Forms.SendKeys]::SendWait(' {ENTER}') # Do not open the app.
    if (-not $p.WaitForExit(20000)) { $p.Kill($true); throw "The installer did not end ($lang)" }
    Start-Process "$env:LOCALAPPDATA\DeskWidgets\uninstall\unins000.exe" '/VERYSILENT /SUPPRESSMSGBOXES /DELETEDATA=1' -Wait
}
