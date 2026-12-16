# Shows the state of the review loop: scheduled task, lock, pause / stop flags, processed comments, recent log.
. (Join-Path $PSScriptRoot 'common.ps1')
Write-Output "State folder: $($script:StateDir)"
$task = Get-ScheduledTask -TaskName $script:TaskName -ErrorAction SilentlyContinue
if ($task) {
    $info = $task | Get-ScheduledTaskInfo
    Write-Output ("Scheduled task: {0}, last run {1} (result {2}), next run {3}" -f $task.State, $info.LastRunTime, $info.LastTaskResult, $info.NextRunTime)
} else { Write-Output 'Scheduled task: not registered.' }
Write-Output ("STOP flag: " + $(if (Test-Path $script:StopFile) { 'set' } else { 'no' }))
Write-Output ("Paused until: " + $(if (Test-Path $script:PauseFile) { (Get-Content $script:PauseFile -Raw).Trim() } else { '-' }))
if (Test-Path $script:LockFile) { Write-Output ("Lock: held by " + ((Get-Content $script:LockFile) -join ' | ')) } else { Write-Output 'Lock: free' }
$p = Get-Processed
Write-Output "Processed comments: $($p.Count)"
$p.GetEnumerator() | Group-Object { $_.Value.status } | ForEach-Object { Write-Output "  $($_.Name): $($_.Count)" }
$log = Get-ChildItem $script:LogDir -Filter *.log -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 1
if ($log) { Write-Output "Log: $($log.FullName)"; Get-Content $log.FullName -Tail 15 }
