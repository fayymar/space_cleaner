# Registers the review loop (current user, no admin), replacing the older single task:
#   SpaceCleanerReviewPoll   : every 30 min, review-loop.ps1 -Mode poll (GitHub via gh + scripted tests, NO AI)
#   SpaceCleanerReviewWeekly : Sunday 03:00 PC time (Asia/Tashkent, UTC+5), review-loop.ps1 -Mode weekly (the AI run).
#                              StartWhenAvailable: a run missed while the PC was off starts at the next opportunity;
#                              the poll task also catches up a weekly run that is overdue by more than weekly_grace_hours.
. (Join-Path $PSScriptRoot 'common.ps1')
$cfg = $script:Config
if (Test-Path $script:StopFile) { Remove-Item $script:StopFile -Force -Confirm:$false }
$loop = Join-Path $PSScriptRoot 'review-loop.ps1'

# the v1/v2 task is replaced
Unregister-ScheduledTask -TaskName $script:TaskName -Confirm:$false -ErrorAction SilentlyContinue

function New-LoopAction([string]$Mode) {
    New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$loop`" -Mode $Mode" -WorkingDirectory $script:RepoRoot
}

try {
    $pollTrigger = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(2) -RepetitionInterval (New-TimeSpan -Minutes ([int]$cfg.interval_minutes)) -RepetitionDuration (New-TimeSpan -Days 3650)
    $pollSettings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 3) -StartWhenAvailable -DontStopIfGoingOnBatteries -AllowStartIfOnBatteries
    Register-ScheduledTask -TaskName $script:PollTaskName -Action (New-LoopAction 'poll') -Trigger $pollTrigger -Settings $pollSettings -Description 'SPACE CLEANER review loop: GitHub poll + scripted tests, no AI (Tools/Automation)' -Force -ErrorAction Stop | Out-Null

    $at = [datetime]::Today.Add([timespan]::Parse($cfg.weekly_time))
    $weeklyTrigger = New-ScheduledTaskTrigger -Weekly -DaysOfWeek $cfg.weekly_day -At $at
    $weeklySettings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 8) -StartWhenAvailable -DontStopIfGoingOnBatteries -AllowStartIfOnBatteries -WakeToRun
    Register-ScheduledTask -TaskName $script:WeeklyTaskName -Action (New-LoopAction 'weekly') -Trigger $weeklyTrigger -Settings $weeklySettings -Description 'SPACE CLEANER review loop: weekly AI review (Tools/Automation)' -Force -ErrorAction Stop | Out-Null
} catch {
    Write-Output ("Could not register the tasks: " + $_.Exception.Message); exit 1
}

# first install: count the weekly clock from now, so the poll does not treat the AI run as "overdue" at once
$weeklyFile = Join-Path $script:StateDir 'weekly.json'
if (-not (Test-Path $weeklyFile)) { (@{ last_run = (Get-Date -Format o); note = 'initialised by start-review-loop.ps1' } | ConvertTo-Json) | Set-Content $weeklyFile -Encoding UTF8 }

foreach ($n in @($script:PollTaskName, $script:WeeklyTaskName)) {
    $i = Get-ScheduledTask -TaskName $n | Get-ScheduledTaskInfo
    Write-LoopLog "Task '$n' registered; next run $($i.NextRunTime)."
}
