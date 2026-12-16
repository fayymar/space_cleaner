# State of the review loop: scheduled task (enabled, interval, script, folder, last/next run), tools and logins,
# worktree, locks, flags, processed jobs, disk usage, recent log.
. (Join-Path $PSScriptRoot 'common.ps1')
$cfg = $script:Config
Write-Output "State folder: $($script:StateDir)"
$task = Get-ScheduledTask -TaskName $script:TaskName -ErrorAction SilentlyContinue
if ($task) {
    $info = $task | Get-ScheduledTaskInfo
    $a = $task.Actions[0]
    $rep = $task.Triggers[0].Repetition.Interval
    Write-Output ("Task '{0}': state {1}, enabled {2}, every {3}" -f $script:TaskName, $task.State, $task.Settings.Enabled, $rep)
    Write-Output ("  action: {0} {1}" -f $a.Execute, $a.Arguments)
    Write-Output ("  working folder: {0}" -f $a.WorkingDirectory)
    Write-Output ("  last run {0} (result {1}), next run {2}" -f $info.LastRunTime, $info.LastTaskResult, $info.NextRunTime)
} else { Write-Output 'Scheduled task: not registered.' }

$old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
$ghUser = (& gh api user --jq .login 2>$null)
$claudeVer = (& claude --version 2>$null)
$ErrorActionPreference = $old
Write-Output ("GitHub CLI: " + $(if ($ghUser) { "logged in as $ghUser" } else { 'NOT logged in / unavailable' }))
Write-Output ("Claude Code CLI: " + $(if ($claudeVer) { $claudeVer } else { 'unavailable' }))

$wt = $cfg.review_worktree
if (Test-Path (Join-Path $wt '.git')) {
    $head = (& git -C $wt rev-parse --short HEAD 2>$null)
    $dirty = [bool](& git -C $wt status --porcelain 2>$null)
    Write-Output ("Review worktree: {0} at {1}, {2}" -f $wt, $head, $(if ($dirty) { 'HAS CHANGES' } else { 'clean' }))
} else { Write-Output "Review worktree: $wt MISSING" }

Write-Output ("STOP flag: " + $(if (Test-Path $script:StopFile) { 'set' } else { 'no' }))
Write-Output ("Paused until: " + $(if (Test-Path $script:PauseFile) { (Get-Content $script:PauseFile -Raw).Trim() } else { '-' }))
Write-Output ("Cycle lock: " + $(if (Test-Path $script:LockFile) { (Get-Content $script:LockFile) -join ' | ' } else { 'free' }))
$hl = Join-Path $script:StateDir 'heavy.lock'
Write-Output ("Heavy (Unity) lock: " + $(if (Test-Path $hl) { (Get-Content $hl) -join ' | ' } else { 'free' }))
$p = Get-Processed
Write-Output "Processed jobs: $($p.Count)"
$p.GetEnumerator() | Group-Object { $_.Value.status } | ForEach-Object { Write-Output "  $($_.Name): $($_.Count)" }
$size = { param($d) if (Test-Path $d) { '{0:N1} GB' -f ((Get-ChildItem $d -Recurse -File -Force -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum / 1GB) } else { '-' } }
Write-Output ("Disk: review worktree {0}, state {1}" -f (& $size $wt), (& $size $script:StateDir))
$log = Get-ChildItem $script:LogDir -Filter *.log -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 1
if ($log) { Write-Output "Log: $($log.FullName)"; Get-Content $log.FullName -Tail 10 }
