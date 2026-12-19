param([string]$Dir = 'D:\games\space cleaner\fpd_work\stress', [string]$Tag = 'd5p', [string[]]$Modes = @('new', 'leg', 'dx11'))
# Full pass D: averages of 3 runs per mode (a, b, c) for every target x scenario, plus VRAM peak (nvidia-smi, MiB) and
# peak working set (from proc_<tag>.txt). Output: markdown on stdout.
$ErrorActionPreference = 'Stop'
$inv = [Globalization.CultureInfo]::InvariantCulture
function Num($s) { $v = 0.0; if ([double]::TryParse(($s -replace '[^0-9.\-]', ''), [Globalization.NumberStyles]::Float, $inv, [ref]$v)) { return $v }; return $null }
$rows = @{}
$meta = @{}
foreach ($m in $Modes) {
    foreach ($r in 'a', 'b', 'c') {
        $f = Join-Path $Dir ("stress_{0}_{1}{2}_1920x1080.md" -f $Tag, $m, $r)
        if (-not (Test-Path $f)) { continue }
        $lines = Get-Content $f -Encoding UTF8
        $api = ($lines | Select-String 'Graphics API: (\S+)').Matches | ForEach-Object { $_.Groups[1].Value } | Select-Object -First 1
        $load = ($lines | Select-String 'first sample[^:]*: ([0-9.]+) s').Matches | ForEach-Object { [double]::Parse($_.Groups[1].Value, $inv) } | Select-Object -First 1
        $gpu = Join-Path $Dir ("gpu_{0}_{1}{2}.csv" -f $Tag, $m, $r)
        $vram = if (Test-Path $gpu) { (Get-Content $gpu | ForEach-Object { ($_ -split ',')[1] } | ForEach-Object { Num $_ } | Measure-Object -Maximum).Maximum } else { $null }
        $meta["$m$r"] = [pscustomobject]@{ api = $api; load = $load; vram = $vram }
        foreach ($l in $lines) {
            if ($l -notmatch '^\| (10000|50000|100000) \| on \|') { continue }
            $c = $l.Split('|')
            $key = "$m|" + $c[1].Trim() + '|' + $c[4].Trim()
            if (-not $rows.ContainsKey($key)) { $rows[$key] = New-Object System.Collections.Generic.List[object] }
            $rows[$key].Add([pscustomobject]@{ fps = Num $c[5]; low1 = Num $c[6]; low01 = Num $c[7]; p95 = Num $c[8]; p99 = Num $c[9]; max = Num $c[10]; cpu = Num $c[11]; gpu = Num $c[12]; dc = Num $c[15]; tris = Num $c[17]; ram = Num $c[19] })
        }
    }
}
$proc = Join-Path $Dir ("proc_{0}.txt" -f $Tag)
$ws = @{}
if (Test-Path $proc) { foreach ($l in Get-Content $proc) { if ($l -match 'stress (\S+) exit (\S+) peakWorkingSetMB (\d+)') { $ws[$Matches[1]] = [int]$Matches[3]; $meta['exit_' + $Matches[1]] = $Matches[2] } } }
function Avg($list, $p) { $v = @($list | ForEach-Object { $_.$p } | Where-Object { $_ -ne $null }); if ($v.Count -eq 0) { return 'n/a' }; $a = ($v | Measure-Object -Average -Minimum -Maximum); if ($p -eq 'tris' -or $p -eq 'dc') { return ('{0:N0}' -f $a.Average).Replace(',', ' ') }; return ('{0:0.0} ({1:0.0}–{2:0.0})' -f $a.Average, $a.Minimum, $a.Maximum).Replace(',', '.') }
"## Per mode and scenario (mean of runs a, b, c; min–max in brackets)"
""
"| Mode | Target | Scenario | FPS avg | 1% low | 0.1% low | p95 ms | p99 ms | max ms | CPU ms | GPU ms | Draw calls | Tris |"
"|---|---|---|---|---|---|---|---|---|---|---|---|---|"
foreach ($m in $Modes) { foreach ($t in '10000', '50000', '100000') { foreach ($s in 'Static', 'Turn', 'Fly', 'MassCollect', 'SectorChange', 'ToolsAndDrones') { $k = "$m|$t|$s"; if (-not $rows.ContainsKey($k)) { continue }; $L = $rows[$k]; "| $m | $t | $s | $(Avg $L 'fps') | $(Avg $L 'low1') | $(Avg $L 'low01') | $(Avg $L 'p95') | $(Avg $L 'p99') | $(Avg $L 'max') | $(Avg $L 'cpu') | $(Avg $L 'gpu') | $(Avg $L 'dc') | $(Avg $L 'tris') |" } } }
""
"## Runs"
""
"| Run | API | Start-up to first sample, s | Peak VRAM (nvidia-smi), MiB | Peak working set, MB | Exit code |"
"|---|---|---|---|---|---|"
foreach ($m in $Modes) { foreach ($r in 'a', 'b', 'c') { $x = $meta["$m$r"]; if ($x) { "| $m$r | $($x.api) | $($x.load) | $($x.vram) | $($ws["$m$r"]) | $($meta['exit_' + "$m$r"]) |" } } }
