$DistDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$TargetExe = Join-Path $DistDir "P4SyncServer.exe"
$Desktop = [Environment]::GetFolderPath("Desktop")
$ShortcutPath = Join-Path $Desktop "P4 Sync Server.lnk"

$Wsh = New-Object -ComObject WScript.Shell
$Sc = $Wsh.CreateShortcut($ShortcutPath)
$Sc.TargetPath = $TargetExe
$Sc.WorkingDirectory = $DistDir
$Sc.Description = "P4 Sync Server — Multi-PC Perforce Workspace & Get Latest Control"
$Sc.Save()

Write-Host "Desktop shortcut created: $ShortcutPath" -ForegroundColor Green
