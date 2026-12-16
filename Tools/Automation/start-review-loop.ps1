# Registers the review loop as a Windows scheduled task (current user, every N minutes, only while logged on).
# Clears the STOP flag. Does not run a cycle by itself; the first one starts at the next interval.
. (Join-Path $PSScriptRoot 'common.ps1')
$cfg = $script:Config
if (Test-Path $script:StopFile) { Remove-Item $script:StopFile -Force -Confirm:$false }
$script = Join-Path $PSScriptRoot 'review-loop.ps1'
$action = "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$script`""
$start = (Get-Date).AddMinutes(2).ToString('HH:mm')
schtasks /Create /F /SC MINUTE /MO $cfg.interval_minutes /ST $start /TN $script:TaskName /TR $action | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Output "Could not register the task (schtasks exit $LASTEXITCODE)."; exit 1 }
Write-LoopLog "Scheduled task '$($script:TaskName)' registered: every $($cfg.interval_minutes) min from $start."
schtasks /Query /TN $script:TaskName /FO LIST | Select-String 'TaskName|Status|Next Run Time|Следующий|Состояние'
