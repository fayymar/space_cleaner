# Stops the review loop: sets the STOP flag (every cycle checks it first) and removes the scheduled task.
#   -Emergency : also kills a running cycle and its Claude Code process (work in progress may be left uncommitted).
param([switch]$Emergency)
. (Join-Path $PSScriptRoot 'common.ps1')
Set-Content -Path $script:StopFile -Value (Get-Date -Format o)
foreach ($n in @($script:TaskName, $script:PollTaskName, $script:WeeklyTaskName)) { Unregister-ScheduledTask -TaskName $n -Confirm:$false -ErrorAction SilentlyContinue }
Write-LoopLog 'STOP flag set, scheduled task removed.'
if ($Emergency -and (Test-Path $script:LockFile)) {
    foreach ($line in Get-Content $script:LockFile) {
        $id = 0
        if ([int]::TryParse(($line -replace '^agent\s+', '').Trim(), [ref]$id) -and $id -gt 0 -and $id -ne $PID) {
            Stop-Process -Id $id -Force -Confirm:$false -ErrorAction SilentlyContinue
            Write-LoopLog "Emergency stop: process $id killed."
        }
    }
    Remove-Item $script:LockFile -Force -Confirm:$false -ErrorAction SilentlyContinue
}
