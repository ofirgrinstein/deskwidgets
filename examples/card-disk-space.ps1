# Example for a card: free space on every drive. The card appears under "Hidden" in the Arrange window.
$rows = Get-PSDrive -PSProvider FileSystem | Where-Object Free | ForEach-Object { @{ label = "$($_.Name):"; value = '{0:N0} GB' -f ($_.Free / 1GB) } }
$folder = "$env:LOCALAPPDATA\DeskWidgets\cards"
New-Item -ItemType Directory -Force $folder | Out-Null
ConvertTo-Json @{ title = 'Disk space'; rows = @($rows) } | Set-Content "$folder\disk-space.json" -Encoding utf8
