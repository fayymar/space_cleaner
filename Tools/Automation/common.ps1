# Shared helpers of the review loop (dot-sourced). No secrets: GitHub and Claude Code use their own logins.

$script:Here = $PSScriptRoot
$script:RepoRoot = (Resolve-Path (Join-Path $script:Here '..\..')).Path
$script:Config = Get-Content (Join-Path $script:Here 'config.json') -Raw -Encoding UTF8 | ConvertFrom-Json

# State lives OUTSIDE the repository (never committed): lock, processed comments, logs, pause and stop flags.
$script:StateDir = Join-Path $env:LOCALAPPDATA 'SpaceCleanerReviewLoop'
$script:LogDir = Join-Path $script:StateDir 'logs'
$script:LockFile = Join-Path $script:StateDir 'loop.lock'
$script:StopFile = Join-Path $script:StateDir 'STOP'
$script:PauseFile = Join-Path $script:StateDir 'paused-until.txt'
$script:ProcessedFile = Join-Path $script:StateDir 'processed.json'
$script:ResponsesDir = Join-Path $script:StateDir 'responses'
$script:TaskName = 'SpaceCleanerReviewLoop'
foreach ($d in @($script:StateDir, $script:LogDir, $script:ResponsesDir)) {
    if (-not (Test-Path $d)) { New-Item -ItemType Directory -Path $d | Out-Null }
}

# git, gh and claude may be missing from the PATH of a scheduled task
$env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')

function Write-LoopLog([string]$Message) {
    $line = '{0:yyyy-MM-dd HH:mm:ss} [{1}] {2}' -f (Get-Date), $PID, $Message
    Add-Content -Path (Join-Path $script:LogDir ('{0:yyyy-MM-dd}.log' -f (Get-Date))) -Value $line -Encoding UTF8
    Write-Output $line
}

function Get-Processed {
    if (Test-Path $script:ProcessedFile) {
        $obj = Get-Content $script:ProcessedFile -Raw -Encoding UTF8 | ConvertFrom-Json
        $table = @{}
        foreach ($p in $obj.PSObject.Properties) { $table[$p.Name] = $p.Value }
        return $table
    }
    return @{}
}

function Save-Processed($Table) {
    ($Table | ConvertTo-Json -Depth 5) | Set-Content -Path $script:ProcessedFile -Encoding UTF8
}

function Test-ProcessAlive([int]$ProcessId) {
    return $null -ne (Get-Process -Id $ProcessId -ErrorAction SilentlyContinue)
}

# Exclusive lock: CreateNew fails if the file exists, so two runs can never both hold it.
function Enter-LoopLock {
    if (Test-Path $script:LockFile) {
        $info = Get-Content $script:LockFile -Raw -ErrorAction SilentlyContinue
        $holder = 0
        [void][int]::TryParse(($info -split "`n")[0].Trim(), [ref]$holder)
        $age = (Get-Date) - (Get-Item $script:LockFile).LastWriteTime
        if ($holder -gt 0 -and (Test-ProcessAlive $holder) -and $age.TotalHours -lt $script:Config.stale_lock_hours) {
            return $false
        }
        Write-LoopLog "Removing a stale lock (pid $holder, age $([int]$age.TotalMinutes) min)."
        Remove-Item $script:LockFile -Force -Confirm:$false
    }
    try {
        $fs = [System.IO.File]::Open($script:LockFile, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write)
        $bytes = [System.Text.Encoding]::UTF8.GetBytes("$PID`n$(Get-Date -Format o)`n")
        $fs.Write($bytes, 0, $bytes.Length)
        $fs.Close()
        return $true
    } catch {
        return $false
    }
}

# gh prints hints on stderr; Windows PowerShell 5.1 turns native stderr into errors under 'Stop'. Read stdout only.
function Invoke-Gh([string[]]$GhArgs) {
    $old = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $out = & gh @GhArgs 2>$null
        if ($LASTEXITCODE -ne 0) { throw "gh $($GhArgs -join ' ') failed (exit $LASTEXITCODE)" }
        return (@($out) | Where-Object { $_ -is [string] }) -join "`n"
    } finally {
        $ErrorActionPreference = $old
    }
}

$script:ClosedStatuses = @('FIXED', 'VERIFIED', 'DISAGREE', 'OWNER_REQUIRED', 'BLOCKED')

# Gate of a review or audit job from its processed.json record: 'run', 'closed' (already answered for good) or
# 'limit' (max attempts used: hand it to the owner instead of re-running the agent every cycle).
function Get-JobGate($Prev, [int]$MaxAttempts) {
    if (-not $Prev) { return 'run' }
    if ($script:ClosedStatuses -contains [string]$Prev.status) { return 'closed' }
    if ([int]$Prev.attempts -ge $MaxAttempts) { return 'limit' }
    return 'run'
}

# SHA of origin/<Branch> in the given worktree (after a fetch), or '' when the remote branch does not exist.
function Get-RemoteBranchHead([string]$Worktree, [string]$Branch) {
    $old = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $r = & git -C $Worktree rev-parse --verify -q "refs/remotes/origin/$Branch" 2>$null
        if ($LASTEXITCODE -eq 0 -and $r) { return ([string]@($r)[0]).Trim() }
        return ''
    } finally {
        $ErrorActionPreference = $old
    }
}

# Start-Process -ArgumentList (Windows PowerShell 5.1) joins an array with spaces WITHOUT quoting, so a path like
# 'D:\games\space cleaner\...\editmode.xml' would be split in two. Quote every argument that contains whitespace.
function Join-NativeArgs([string[]]$Arguments) {
    return (@($Arguments) | ForEach-Object {
        $a = [string]$_
        if ($a -match '\s' -and -not ($a.StartsWith('"') -and $a.EndsWith('"'))) { '"' + $a + '"' } else { $a }
    }) -join ' '
}

# 'powershell -File heavy.ps1 -UnityArgs 'a','b'' does NOT build an array: -File hands the script one string 'a,b'.
# Unity then gets '-runTests,-testPlatform,...' as one unknown argument, opens the project in batchmode and never quits.
# Split every element on commas (Unity arguments and our paths never contain commas).
function Expand-CommaArgs([string[]]$Arguments) {
    return @(@($Arguments) | ForEach-Object { ([string]$_) -split ',' } | Where-Object { $_ -ne '' })
}

# Self-audit applies to the PR branches themselves, NOT to the loop's own draft review PRs (claude/review/...):
# since review branches are stacked (their head moves), auditing them would make the agent audit its own audit
# commits and open review-of-review PRs in a chain. [AI-REVIEW] comments on such PRs are still handled.
function Test-AuditableBranch([string]$HeadRef, [string]$Prefix) {
    if (-not $HeadRef -or -not $HeadRef.StartsWith($Prefix)) { return $false }
    return -not $HeadRef.StartsWith('claude/review/')
}

# Process.Kill() in .NET Framework (PS 5.1) kills ONE process. A batchmode Unity has children (AssetImportWorker*,
# shader compiler, bee) and the workers are Unity.exe with the same -projectPath: left alive they would keep Library
# locked and make heavy.ps1 see 'same project open' until its wait gives up. Kill the whole tree.
function Stop-ProcessTree([int]$ProcessId) {
    $old = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & taskkill.exe /PID $ProcessId /T /F 2>$null | Out-Null }
    finally { $ErrorActionPreference = $old }
    if (Test-ProcessAlive $ProcessId) { try { Stop-Process -Id $ProcessId -Force -ErrorAction Stop } catch { } }
}

function Exit-LoopLock {
    if (Test-Path $script:LockFile) {
        $holder = (Get-Content $script:LockFile -Raw).Split("`n")[0].Trim()
        if ($holder -eq "$PID") { Remove-Item $script:LockFile -Force -Confirm:$false }
    }
}
