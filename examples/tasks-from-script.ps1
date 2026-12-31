# Example for the "JSON file" service: write tasks from any system that has no calendar link.
# Run it on a schedule (Task Scheduler), then connect the file: tray icon > Connect services > JSON file.
$tasks = @(
    @{ title = 'Send the monthly report'; due = (Get-Date).Date.AddDays(2).AddHours(17).ToString('s'); course = 'Work' }
    @{ title = 'Renew the library card'; due = (Get-Date).Date.AddDays(6).AddHours(12).ToString('s'); course = 'Home' }
)
ConvertTo-Json $tasks | Set-Content "$env:LOCALAPPDATA\DeskWidgets\my-tasks.json" -Encoding utf8
