# Runs one resource-heavy operation (Unity tests, a build, an asset import) under the machine-wide heavy lock.
# Shared by the main development session and the review loop, so at most one heavy Unity job runs at a time and only
# when enough RAM is free (16 GB machine). Waits up to -WaitMinutes, then gives up with exit code 75 (busy).
#
#   powershell -File Tools\Automation\heavy.ps1 -Project <path> -UnityArgs '-runTests','-testPlatform','EditMode',...
#   powershell -File Tools\Automation\heavy.ps1 -Command 'dotnet test ...'      (a non-Unity command, same lock)
# Under -File the comma list arrives as ONE string; it is split on commas (paths must not contain commas).
# A Unity job running longer than -TimeoutMinutes is killed (exit 124) so a hung batchmode Editor cannot hold the lock.
param(
    [string]$Project,
    [string[]]$UnityArgs,
    [string]$Command,
    [int]$WaitMinutes = 30,
    [int]$TimeoutMinutes = 120,
    [double]$MinFreeGb = 5.0,
    [string]$Label = 'heavy job'
)

. (Join-Path $PSScriptRoot 'common.ps1')
$heavyLock = Join-Path $script:StateDir 'heavy.lock'
$unityExe = 'C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Unity.exe'

function Get-FreeGb { (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB }

$deadline = (Get-Date).AddMinutes($WaitMinutes)
$held = $false
while (-not $held) {
    # a lock whose process is gone is stale
    if (Test-Path $heavyLock) {
        $holder = 0
        [void][int]::TryParse(((Get-Content $heavyLock -Raw) -split "`n")[0].Trim(), [ref]$holder)
        if ($holder -le 0 -or -not (Test-ProcessAlive $holder)) { Remove-Item $heavyLock -Force -Confirm:$false -ErrorAction SilentlyContinue }
    }

    $free = Get-FreeGb
    $sameProjectOpen = $false
    if ($Project) {
        # never two editors on the same project (Unity refuses, and it would corrupt Library)
        $full = (Resolve-Path $Project).Path.TrimEnd('\')
        foreach ($p in Get-CimInstance Win32_Process -Filter "Name='Unity.exe'") {
            if ($p.CommandLine -and $p.CommandLine.Replace('/', '\') -like "*$full*") { $sameProjectOpen = $true }
        }
    }

    if (-not $sameProjectOpen -and $free -ge $MinFreeGb) {
        try {
            $fs = [System.IO.File]::Open($heavyLock, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write)
            $b = [System.Text.Encoding]::UTF8.GetBytes("$PID`n$Label`n$(Get-Date -Format o)`n")
            $fs.Write($b, 0, $b.Length)
            $fs.Close()
            $held = $true
            break
        } catch { }
    }

    if ((Get-Date) -gt $deadline) {
        Write-LoopLog ("Heavy job '$Label' gave up: lock busy or RAM low ({0:N1} GB free, same project open: {1})." -f $free, $sameProjectOpen)
        exit 75
    }

    Start-Sleep -Seconds 20
}

try {
    Write-LoopLog ("Heavy job '$Label' started ({0:N1} GB free)." -f (Get-FreeGb))
    if ($Project) {
        $args2 = Join-NativeArgs (@('-batchmode', '-projectPath', $Project) + (Expand-CommaArgs $UnityArgs))
        $p = Start-Process -FilePath $unityExe -ArgumentList $args2 -PassThru -WindowStyle Hidden
        [void]$p.Handle   # keep the handle so ExitCode is available after WaitForExit (PS 5.1)
        if ($p.WaitForExit($TimeoutMinutes * 60 * 1000)) {
            $code = $p.ExitCode
        } else {
            Write-LoopLog "Heavy job '$Label' exceeded $TimeoutMinutes min: Unity (pid $($p.Id)) and its child processes killed."
            Stop-ProcessTree $p.Id
            [void]$p.WaitForExit(60000)
            $code = 124
        }
    } else {
        $global:LASTEXITCODE = 0
        Invoke-Expression $Command
        $code = $LASTEXITCODE
    }

    Write-LoopLog "Heavy job '$Label' finished with exit code $code."
    exit $code
} finally {
    Remove-Item $heavyLock -Force -Confirm:$false -ErrorAction SilentlyContinue
}
