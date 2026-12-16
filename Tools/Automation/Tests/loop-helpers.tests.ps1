# Regression tests of the review-loop helpers (plain asserts, no Pester needed). Exit code 0 = all passed.
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Automation\Tests\loop-helpers.tests.ps1
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\common.ps1')

$script:Failed = 0
function Assert-Equal($Expected, $Actual, [string]$Name) {
    if ("$Expected" -ceq "$Actual") { Write-Output "PASS $Name" }
    else { Write-Output "FAIL $Name : expected '$Expected', got '$Actual'"; $script:Failed++ }
}

# ---- Get-JobGate: an unfinished job is retried only up to the limit (audits used to be retried forever)
Assert-Equal 'run' (Get-JobGate $null 3) 'new job runs'
Assert-Equal 'run' (Get-JobGate ([pscustomobject]@{ status = 'RECEIVED'; attempts = 2 }) 3) 'RECEIVED below the limit runs'
Assert-Equal 'run' (Get-JobGate ([pscustomobject]@{ status = 'IN_PROGRESS'; attempts = 1 }) 3) 'IN_PROGRESS below the limit runs'
Assert-Equal 'limit' (Get-JobGate ([pscustomobject]@{ status = 'RECEIVED'; attempts = 3 }) 3) 'RECEIVED at the limit stops'
Assert-Equal 'limit' (Get-JobGate @{ status = 'IN_PROGRESS'; attempts = 5 } 3) 'hashtable record over the limit stops'
foreach ($s in 'FIXED', 'VERIFIED', 'DISAGREE', 'OWNER_REQUIRED', 'BLOCKED') {
    Assert-Equal 'closed' (Get-JobGate ([pscustomobject]@{ status = $s; attempts = 1 }) 3) "$s is closed"
}

# ---- Join-NativeArgs: heavy.ps1 used to pass Unity arguments with spaces unquoted (Start-Process joins them raw)
Assert-Equal '-batchmode -projectPath "D:\games\space cleaner\space_cleaner" -testResults "D:\games\space cleaner\r.xml"' `
    (Join-NativeArgs @('-batchmode', '-projectPath', 'D:\games\space cleaner\space_cleaner', '-testResults', 'D:\games\space cleaner\r.xml')) 'paths with spaces are quoted'
Assert-Equal '-projectPath "D:\a b"' (Join-NativeArgs @('-projectPath', '"D:\a b"')) 'already quoted argument is kept'
Assert-Equal '-runTests -testPlatform EditMode' (Join-NativeArgs @('-runTests', '-testPlatform', 'EditMode')) 'plain arguments unchanged'
# a real round trip through Start-Process: the child must see the spaced path as ONE argument
$probeDir = Join-Path $env:TEMP ('sc args ' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $probeDir | Out-Null
$probeOut = Join-Path $probeDir 'count.txt'
$probeScript = Join-Path $probeDir 'probe.ps1'
Set-Content -Path $probeScript -Value "`$args.Count | Set-Content -Path '$probeOut'"
Start-Process -FilePath 'powershell.exe' -PassThru -Wait -WindowStyle Hidden `
    -ArgumentList (Join-NativeArgs @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $probeScript, 'D:\x y\z.xml')) | Out-Null
Assert-Equal '1' ((Get-Content $probeOut -Raw).Trim()) 'spaced path arrives as one argument (script path has spaces too)'
Remove-Item $probeDir -Recurse -Force -Confirm:$false -ErrorAction SilentlyContinue

# ---- Expand-CommaArgs: 'powershell -File heavy.ps1 -UnityArgs 'a','b'' (the documented call) gives ONE string 'a,b'
$probeDir = Join-Path $env:TEMP ('sc-file-args-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $probeDir | Out-Null
$probeScript = Join-Path $probeDir 'probe.ps1'
$common = Join-Path $PSScriptRoot '..\common.ps1'
Set-Content -Path $probeScript -Value @"
param([string[]]`$UnityArgs)
. '$common'
"raw=`$(`$UnityArgs.Count) expanded=`$((Expand-CommaArgs `$UnityArgs) -join '|')"
"@
$out = & powershell -NoProfile -ExecutionPolicy Bypass -File $probeScript -UnityArgs '-runTests','-testPlatform','EditMode','-testResults','C:\r\e.xml'
Assert-Equal 'raw=1 expanded=-runTests|-testPlatform|EditMode|-testResults|C:\r\e.xml' ((@($out) | Select-Object -Last 1)) '-File comma list is one string and is split back'
Remove-Item $probeDir -Recurse -Force -Confirm:$false -ErrorAction SilentlyContinue
Assert-Equal '-a|b|c' ((Expand-CommaArgs @('-a', 'b,c')) -join '|') 'real arrays are kept and split'

# ---- Get-RemoteBranchHead: detects an already pushed review branch (so a second cycle stacks on it, no rejected push)
$tmp = Join-Path $env:TEMP ("sc-loop-test-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$origin = Join-Path $tmp 'origin.git'
$work = Join-Path $tmp 'work'
$old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
try {
    New-Item -ItemType Directory -Path $tmp | Out-Null
    & git init -q --bare $origin 2>$null
    & git clone -q $origin $work 2>$null
    & git -C $work -c user.name=t -c user.email=t@t commit -q --allow-empty -m base 2>$null
    $baseSha = (& git -C $work rev-parse HEAD).Trim()
    $branch = 'claude/review/pr1-' + $baseSha.Substring(0, 7)

    Assert-Equal '' (Get-RemoteBranchHead $work $branch) 'missing remote branch gives empty'

    & git -C $work checkout -q -b $branch 2>$null
    & git -C $work -c user.name=t -c user.email=t@t commit -q --allow-empty -m fix1 2>$null
    $fixSha = (& git -C $work rev-parse HEAD).Trim()
    & git -C $work push -q -u origin $branch 2>$null
    & git -C $work fetch -q origin 2>$null

    Assert-Equal $fixSha (Get-RemoteBranchHead $work $branch) 'pushed review branch head is found'

    # the old behaviour: reset the branch to the PR head and commit -> push is rejected; stacking on the head is accepted
    & git -C $work checkout -q -B $branch $baseSha 2>$null
    & git -C $work -c user.name=t -c user.email=t@t commit -q --allow-empty -m fix2 2>$null
    & git -C $work push -q origin $branch 2>$null
    Assert-Equal 'rejected' $(if ($LASTEXITCODE -ne 0) { 'rejected' } else { 'accepted' }) 'reset-to-head second cycle push is rejected (the bug)'

    & git -C $work checkout -q -B $branch (Get-RemoteBranchHead $work $branch) 2>$null
    & git -C $work -c user.name=t -c user.email=t@t commit -q --allow-empty -m fix2 2>$null
    & git -C $work push -q origin $branch 2>$null
    Assert-Equal 'accepted' $(if ($LASTEXITCODE -ne 0) { 'rejected' } else { 'accepted' }) 'stacked second cycle push is accepted (the fix)'
} finally {
    $ErrorActionPreference = $old
    Remove-Item $tmp -Recurse -Force -Confirm:$false -ErrorAction SilentlyContinue
}

# ---- Test-AuditableBranch: the loop's own stacked review PRs must not be self-audited (audit-of-audit chain)
Assert-Equal 'True' (Test-AuditableBranch 'claude/m15-ux-and-beyond' 'claude/') 'PR branch is audited'
Assert-Equal 'False' (Test-AuditableBranch 'claude/review/pr11-c66f309' 'claude/') 'review branch is not audited'
Assert-Equal 'False' (Test-AuditableBranch 'claude/review/pr11-c66f309-2' 'claude/') 'suffixed review branch is not audited'
Assert-Equal 'False' (Test-AuditableBranch 'art/visual-slice-a1' 'claude/') 'foreign prefix is not audited'
Assert-Equal 'False' (Test-AuditableBranch '' 'claude/') 'empty head is not audited'

# ---- Stop-ProcessTree: a timed-out job must not leave child processes behind (Process.Kill kills only the parent)
$childPidFile = Join-Path $env:TEMP ('sc-tree-' + [guid]::NewGuid().ToString('N').Substring(0, 8) + '.txt')
$parentCmd = "`$c = Start-Process powershell.exe -ArgumentList '-NoProfile','-Command','Start-Sleep 120' -PassThru -WindowStyle Hidden; `$c.Id | Set-Content '$childPidFile'; Start-Sleep 120"
$parent = Start-Process powershell.exe -ArgumentList '-NoProfile', '-Command', $parentCmd -PassThru -WindowStyle Hidden
$deadline = (Get-Date).AddSeconds(30)
while (-not (Test-Path $childPidFile) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200 }
$childId = [int]((Get-Content $childPidFile -Raw).Trim())
Assert-Equal 'True' (Test-ProcessAlive $childId) 'child process is running before the kill'
Stop-ProcessTree $parent.Id
Start-Sleep -Seconds 1
Assert-Equal 'False' (Test-ProcessAlive $parent.Id) 'parent is killed'
Assert-Equal 'False' (Test-ProcessAlive $childId) 'child is killed with the parent'
if (Test-ProcessAlive $childId) { Stop-Process -Id $childId -Force -ErrorAction SilentlyContinue }
Remove-Item $childPidFile -Force -ErrorAction SilentlyContinue

if ($script:Failed -gt 0) { Write-Output "$($script:Failed) check(s) failed."; exit 1 }
Write-Output 'All loop helper checks passed.'
exit 0
