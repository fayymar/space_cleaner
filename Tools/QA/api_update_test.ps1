# Full pass C, owner requirement 13: Direct3D 11 vs Direct3D 12 — clean install, update over the previous version, first and
# repeated launch/exit, N update cycles per API. Every launch is a short real game session that ends through the normal
# Application.Quit path (the M14 stress probe with tiny targets: sandbox save, in-memory settings), so the exit code is the
# game's own: 0 = clean, anything else (0xC0000005 = -1073741819) = crash.
#
# Usage (from the project root):
#   powershell -ExecutionPolicy Bypass -File Tools\QA\api_update_test.ps1 -Old Builds\itch\SpaceCleaner -New Builds\Windows64 `
#       -Out <dir> [-Cycles 3] [-Apis d3d11,d3d12]
#
# Safety: the owner's saves (persistentDataPath) and the game's PlayerPrefs key are backed up first and restored at the end,
# whatever happens. Only the game's own shader-pipeline cache in %TEMP%\SpaceCleanerTeam\SPACE CLEANER is deleted between
# steps (that is the state under test). Nothing is installed system-wide; the install directory is a scratch folder.
param(
    [Parameter(Mandatory = $true)][string]$Old,
    [Parameter(Mandatory = $true)][string]$New,
    [Parameter(Mandatory = $true)][string]$Out,
    [int]$Cycles = 3,
    [string[]]$Apis = @('d3d11', 'd3d12'),
    # 'stress' = a ~20 s session (tiny stress probe); 'capture' = the long 'hands' capture session (EVA, tools, hatch,
    # ship, ~50 s): many more shader pipelines reach the D3D12 cache, closer to a real play session
    [string]$Session = 'stress'
)
$Apis = @($Apis | ForEach-Object { $_ -split '[, ]' } | Where-Object { $_ })
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Out | Out-Null
$install = Join-Path $Out 'install'
$cache = Join-Path $env:TEMP 'SpaceCleanerTeam\SPACE CLEANER'
$saves = Join-Path $env:USERPROFILE 'AppData\LocalLow\SpaceCleanerTeam\SPACE CLEANER'
$regKey = 'HKCU\Software\SpaceCleanerTeam\SPACE CLEANER'
$backup = Join-Path $Out 'owner_backup'
$rows = New-Object System.Collections.Generic.List[object]

function Backup-Owner {
    New-Item -ItemType Directory -Force $backup | Out-Null
    if (Test-Path $saves) { robocopy $saves (Join-Path $backup 'saves') /MIR /R:2 /W:2 /XF *.log TestResults*.xml /XD Unity /NFL /NDL /NJH /NJS /NP | Out-Null }
    # via cmd: reg.exe writes to stderr, which PowerShell 5.1 turns into a terminating error under 'Stop'
    cmd /c ('reg export "{0}" "{1}" /y >nul 2>&1' -f $regKey, (Join-Path $backup 'prefs.reg')) | Out-Null
}

function Restore-Owner {
    if (Test-Path (Join-Path $backup 'saves')) { robocopy (Join-Path $backup 'saves') $saves /MIR /R:2 /W:2 /XF *.log TestResults*.xml /XD Unity /NFL /NDL /NJH /NJS /NP | Out-Null }
    if (Test-Path (Join-Path $backup 'prefs.reg')) {
        cmd /c ('reg delete "{0}" /f >nul 2>&1 & reg import "{1}" >nul 2>&1' -f $regKey, (Join-Path $backup 'prefs.reg')) | Out-Null
    }
}

function Clear-Cache { if (Test-Path $cache) { Get-ChildItem $cache -Filter '*pso_cache*' -ErrorAction SilentlyContinue | Remove-Item -Force } }

function Install-Build([string]$from) {
    New-Item -ItemType Directory -Force $install | Out-Null
    robocopy $from $install /MIR /R:3 /W:5 /XD '*DoNotShip*' /NFL /NDL /NJH /NJS /NP | Out-Null
}

function Run-Game([string]$api, [string]$step) {
    $log = Join-Path $Out ("{0}_{1}.log" -f $api, $step)
    $sd = Join-Path $Out ("stress_{0}_{1}" -f $api, $step)
    New-Item -ItemType Directory -Force $sd | Out-Null
    if ($Session -eq 'capture') {
        $args2 = @("-force-$api", '-sc-capture', $sd, '-sc-scenario', 'hands', '-sc-lang', 'ru',
            '-screen-width', '1920', '-screen-height', '1080', '-screen-fullscreen', '0', '-logFile', $log)
    }
    else {
        $args2 = @("-force-$api", '-sc-stress', $sd, '-sc-stress-targets', '1000', '-sc-stress-seconds', '1', '-sc-stress-label', $step,
            '-screen-width', '1280', '-screen-height', '720', '-screen-fullscreen', '0', '-logFile', $log)
    }
    $args2 = @($args2 | ForEach-Object { if ($_ -match ' ') { '"' + $_ + '"' } else { $_ } })   # Start-Process does not quote paths with spaces
    $t0 = Get-Date
    $p = Start-Process -FilePath (Join-Path $install 'SpaceCleaner.exe') -ArgumentList $args2 -PassThru
    if (-not $p.WaitForExit(600000)) { $p.Kill(); $code = 'TIMEOUT' } else { $code = $p.ExitCode }
    $secs = [math]::Round(((Get-Date) - $t0).TotalSeconds, 1)
    $text = if (Test-Path $log) { Get-Content $log -Raw -ErrorAction SilentlyContinue } else { '' }
    $device = ([regex]::Match($text, 'Direct3D:\s*\r?\n\s*Version:\s*([^\r\n]+)')).Groups[1].Value
    if (-not $device) { $device = ([regex]::Match($text, 'Direct3D \d+[^\r\n]*')).Value }
    $crash = [regex]::IsMatch($text, 'Crash!!!|Received signal|access violation|0xC0000005|UnityCrashHandler')
    $shaderErr = ([regex]::Matches($text, '(?i)shader[^\r\n]*(error|not supported|failed)')).Count
    $cacheFile = Get-ChildItem $cache -Filter 'dx12_pso_cache_lib.bin' -ErrorAction SilentlyContinue
    $row = [pscustomobject]@{
        api = $api; step = $step; exit = $code; seconds = $secs; device = $device.Trim(); crash_in_log = $crash; shader_errors = $shaderErr
        pso_cache_bytes = if ($cacheFile) { $cacheFile.Length } else { 0 }
    }
    $rows.Add($row)
    $row | Export-Csv (Join-Path $Out 'api_update_rows.csv') -NoTypeInformation -Encoding UTF8 -Append   # survives an interrupted run
    "{0,-6} {1,-26} exit={2,-12} {3,6}s crashlog={4} shaderErr={5} pso={6} {7}" -f $api, $step, $code, $secs, $crash, $shaderErr, $row.pso_cache_bytes, $row.device
}

Backup-Owner
try {
    foreach ($api in $Apis) {
        # clean install: no previous version, no cache
        Clear-Cache
        if (Test-Path $install) { Remove-Item $install -Recurse -Force }
        Install-Build $New
        Run-Game $api 'clean_first'
        Run-Game $api 'clean_second'
        for ($c = 1; $c -le $Cycles; $c++) {
            # previous version installed and played once (its cache and prefs exist), then the new build copied over it
            Clear-Cache
            if (Test-Path $install) { Remove-Item $install -Recurse -Force }
            Install-Build $Old
            Run-Game $api "cycle${c}_old"
            Install-Build $New
            Run-Game $api "cycle${c}_update_first"
            Run-Game $api "cycle${c}_update_second"
            Run-Game $api "cycle${c}_update_third"
        }
    }
}
finally {
    try { $rows | Export-Csv (Join-Path $Out 'api_update_results.csv') -NoTypeInformation -Encoding UTF8 } catch { "results csv: $_" }
    Restore-Owner
    "RESULTS -> " + (Join-Path $Out 'api_update_results.csv') + " (owner saves and PlayerPrefs restored)"
}
