# Registers the ONE weekly review task (current user, no admin, no stored password):
#   SpaceCleanerReviewWeekly : Sunday 03:00 PC time (Asia/Tashkent, UTC+5), review-loop.ps1 -Mode weekly.
#     StartWhenAvailable: a run missed while the PC was off starts at the next opportunity (after power-on / logon).
#     MultipleInstances IgnoreNew: never two at once (the script also holds its own lock).
# Older tasks (30-min loop / poll) are removed only AFTER the weekly task is registered and readable.
. (Join-Path $PSScriptRoot 'common.ps1')
$cfg = $script:Config
if (Test-Path $script:StopFile) { Remove-Item $script:StopFile -Force -Confirm:$false }
$loop = Join-Path $PSScriptRoot 'review-loop.ps1'

try {
    $action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$loop`" -Mode weekly" -WorkingDirectory $script:RepoRoot
    $at = [datetime]::Today.Add([timespan]::Parse($cfg.weekly_time))
    $trigger = New-ScheduledTaskTrigger -Weekly -DaysOfWeek $cfg.weekly_day -At $at
    $settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 10) -StartWhenAvailable -DontStopIfGoingOnBatteries -AllowStartIfOnBatteries -WakeToRun
    Register-ScheduledTask -TaskName $script:WeeklyTaskName -Action $action -Trigger $trigger -Settings $settings -Description 'SPACE CLEANER weekly AI review (Tools/Automation, v4)' -Force -ErrorAction Stop | Out-Null
} catch {
    Write-Output ("Could not register the weekly task: " + $_.Exception.Message); exit 1
}

$check = Get-ScheduledTask -TaskName $script:WeeklyTaskName -ErrorAction SilentlyContinue
if (-not $check -or -not $check.Settings.Enabled) { Write-Output 'Weekly task not readable after registration: old tasks are kept.'; exit 1 }
foreach ($old in @($script:TaskName, $script:PollTaskName)) {
    if (Get-ScheduledTask -TaskName $old -ErrorAction SilentlyContinue) {
        Unregister-ScheduledTask -TaskName $old -Confirm:$false
        Write-LoopLog "Old task '$old' removed (replaced by the weekly task)."
    }
}
$i = $check | Get-ScheduledTaskInfo
Write-LoopLog "Task '$($script:WeeklyTaskName)' registered; next run $($i.NextRunTime)."
