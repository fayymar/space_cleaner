# Aggregates M14StressProbe tables of an A/B run: mean (min-max) per build, target and scenario.
# Usage: powershell -File Tools/Perf/aggregate_ab.ps1 -Dir D:\perf_ab -Out docs\perf\stress_ab_m14_m15.md
param([string]$Dir = 'D:\perf_ab', [string]$Out = 'docs\perf\stress_ab_m14_m15.md', [string]$Prefix = 'ab', [string]$Title = 'A/B M14 (522cb47) vs M15 (this session): stress, same machine, same fixed probe')

$rows = @()
foreach ($d in Get-ChildItem $Dir -Directory -Filter ($Prefix + '_*')) {
    $parts = $d.Name.Split('_')   # ab_<build>_r<n>
    $file = Get-ChildItem $d.FullName -Filter 'stress_*.md' | Select-Object -First 1
    if (-not $file) { continue }
    foreach ($line in Get-Content $file.FullName | Select-Object -Skip 6) {
        $f = $line.Split('|') | ForEach-Object { $_.Trim() }
        if ($f.Count -lt 23) { continue }
        $deaths = if ($f[22] -match 'deaths (\d+)') { [int]$Matches[1] } else { -1 }
        $rows += [pscustomobject]@{
            Build = $parts[1]; Round = $parts[2]; Target = [int]$f[1]; Scenario = $f[4]
            Fps = [double]$f[5]; Low1 = [double]$f[6]; Low01 = [double]$f[7]; P99 = [double]$f[9]; Max = [double]$f[10]
            Cpu = [double]$f[11]; Gpu = [double]$f[12]; Dc = [double]($f[15] -replace '[^\d.]', ''); Deaths = $deaths
        }
    }
}

function Stat($values) {
    $m = ($values | Measure-Object -Average -Minimum -Maximum)
    '{0:0.#} ({1:0.#}–{2:0.#})' -f $m.Average, $m.Minimum, $m.Maximum
}

$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('# ' + $Title)
[void]$sb.AppendLine('')
[void]$sb.AppendLine('GTX 1660 SUPER, Ryzen 7 2700, 16 GB, 1920x1080 windowed, High, compass on, 20 s per scenario, 3 alternating rounds (A B A B A B). Mean (min–max) over the rounds. The probe keeps oxygen and radiation reset: no deaths during samples (column Deaths sums all rounds).')
[void]$sb.AppendLine('')
[void]$sb.AppendLine('| Target | Scenario | Build | FPS avg | 1% low | 0.1% low | p99 ms | max ms | CPU ms | GPU ms | Draw calls (avg) | Deaths |')
[void]$sb.AppendLine('|---|---|---|---|---|---|---|---|---|---|---|---|')
foreach ($g in $rows | Group-Object Target, Scenario, Build | Sort-Object { $_.Group[0].Target }, { $_.Group[0].Scenario }, { $_.Group[0].Build }) {
    $x = $g.Group
    [void]$sb.AppendLine(('| {0} | {1} | {2} | {3} | {4} | {5} | {6} | {7} | {8} | {9} | {10} | {11} |' -f $x[0].Target, $x[0].Scenario, $x[0].Build,
        (Stat $x.Fps), (Stat $x.Low1), (Stat $x.Low01), (Stat $x.P99), (Stat $x.Max), (Stat $x.Cpu), (Stat $x.Gpu), (Stat $x.Dc), (($x.Deaths | Measure-Object -Sum).Sum)))
}
Set-Content -Path $Out -Value $sb.ToString() -Encoding UTF8
"rows: $($rows.Count)"
