# Registers the review loop as a Windows scheduled task (current user, every N minutes, only while logged on).
# Clears the STOP flag. Does not run a cycle by itself; the first one starts at the next interval.
. (Join-Path $PSScriptRoot 'common.ps1')
$cfg = $script:Config
if (Test-Path $script:StopFile) { Remove-Item $script:StopFile -Force -Confirm:$false }
$script = Join-Path $PSScriptRoot 'review-loop.ps1'
# ScheduledTasks cmdlets (current user, no admin): a path with spaces survives intact, unlike schtasks /TR quoting
$action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$script`"" -WorkingDirectory $script:RepoRoot
$startAt = (Get-Date).AddMinutes(2)
$start = $startAt.ToString('HH:mm')
$trigger = New-ScheduledTaskTrigger -Once -At $startAt -RepetitionInterval (New-TimeSpan -Minutes ([int]$cfg.interval_minutes)) -RepetitionDuration (New-TimeSpan -Days 3650)
$settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 2) -StartWhenAvailable -DontStopIfGoingOnBatteries -AllowStartIfOnBatteries
try {
    Register-ScheduledTask -TaskName $script:TaskName -Action $action -Trigger $trigger -Settings $settings -Description 'SPACE CLEANER AI review loop (Tools/Automation)' -Force -ErrorAction Stop | Out-Null
} catch {
    Write-Output ("Could not register the task: " + $_.Exception.Message); exit 1
}
Write-LoopLog "Scheduled task '$($script:TaskName)' registered: every $($cfg.interval_minutes) min from $start."

