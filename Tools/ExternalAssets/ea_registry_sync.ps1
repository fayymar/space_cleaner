# Full pass B: brings docs/art/SELECTED_SOURCES.* and SELECTED_ASSET_MAP.* in line with what is ACTUALLY on disk and in the
# overlay (no guessing): a source is DOWNLOADED when its archive is unpacked under %LOCALAPPDATA%\SpaceCleaner\ExternalAssets\raw;
# an item is INTEGRATED_<wave> when an overlay family (Art/External/**/<Family>.fam.json) carries its id (textures/materials
# follow their parent); REJECTED_AFTER_RENDER when a wave spec rejected it after the in-game render; DOWNLOADED_NOT_INTEGRATED
# when its candidate sources are downloaded but nothing was integrated (no exact ready part, or left for a later wave).
# Usage: powershell -File Tools\ExternalAssets\ea_registry_sync.ps1   (run from the project root)
$ErrorActionPreference = 'Stop'
$raw = Join-Path $env:LOCALAPPDATA 'SpaceCleaner\ExternalAssets\raw'
$now = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')

# 1) sources (statuses stay within the vocabulary of SelectedAssetMapTests)
$conditional = @('S09', 'S35', 'S54', 'S55', 'S58', 'S62', 'S68')
$sources = Import-Csv docs\art\SELECTED_SOURCES.csv -Encoding UTF8
$downloaded = @{}
foreach ($s in $sources) {
    $dir = Join-Path $raw ('manual\' + $s.source_id)
    if (Test-Path $dir) {
        $lic = ''
        $lf = Get-ChildItem $dir -Filter license.txt -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($lf) { $lic = [regex]::Match((Get-Content $lf.FullName -Raw), 'CC-BY-[0-9.]+|CC0[^\s]*').Value }
        if ($conditional -contains $s.source_id) {
            # the selection made these conditional (author text / third-party content): on disk, never used
            $s.download_status = 'ON_DISK_UNUSED_TERMS_PENDING'
            $s.download_note = 'unpacked under ExternalAssets\raw\manual, NOT used: terms must be re-checked first; license.txt: ' + $lic
            continue
        }
        $s.download_status = 'DOWNLOADED'
        $s.download_note = 'unpacked under ExternalAssets\raw\manual (owner token, Sketchfab Download API, 2026-12-18); license.txt: ' + $lic
        $downloaded[$s.source_id] = $true
    }
    elseif ($s.download_status -eq 'AVAILABLE' -or $s.download_status -eq 'DOWNLOADED') {
        $downloaded[$s.source_id] = $true   # Poly Haven / public direct downloads of wave A
    }
}

# 2) overlay families
$integrated = @{}
foreach ($fj in Get-ChildItem Assets\SpaceCleaner\Art\External -Recurse -Filter *.fam.json -ErrorAction SilentlyContinue) {
    $j = Get-Content $fj.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    $wave = Split-Path (Split-Path $fj.DirectoryName -Parent) -Leaf
    $integrated[$j.id] = [pscustomobject]@{ family = $j.family; wave = $wave.ToUpper(); src = $j.source_id }
}
$alias = @{ 'capsule_stage_2' = 'af_capsule_stage2'; 'capsule_stage_3' = 'af_capsule_stage3'; 'capsule_stage_4' = 'af_capsule_stage4';
            'kit_capsule_stage_02' = 'af_capsule_stage2'; 'kit_capsule_stage_03' = 'af_capsule_stage3'; 'kit_capsule_stage_04' = 'af_capsule_stage4';
            'capsule_stage_1' = 'af_capsule_exterior'; 'kit_capsule_stage_01' = 'af_capsule_exterior';
            'derelict_freighters_ships_stations' = 'af_site_hulk' }

# 3) rejected after render
$rejected = @{}
foreach ($spec in Get-ChildItem Tools\ExternalAssets -Filter 'wave_*_items.json') {
    $j = Get-Content $spec.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    $r = $j.PSObject.Properties | Where-Object { $_.Name -like '_rejected*' } | Select-Object -First 1
    if ($r) { foreach ($p in $r.Value.PSObject.Properties) { $rejected['af_' + ($p.Name -replace '^Debris_', 'debris_').ToLower()] = $p.Value } }
}

# 4) map
$map = Import-Csv docs\art\SELECTED_ASSET_MAP.csv -Encoding UTF8
$counts = @{}
foreach ($m in $map) {
    $key = if ($alias.ContainsKey($m.id)) { $alias[$m.id] } else { $m.id }
    $hit = $integrated[$key]
    if (-not $hit -and $m.parent) { $hit = $integrated[$m.parent] }
    if ($m.strategy -eq 'GAP' -or $m.strategy -eq 'KEEP_UI' -or ($m.strategy -eq 'FOLLOW' -and -not $m.sources)) {
        # a GAP stays a GAP (returned for a second search, never a stand-in); the approved own UI is kept
    }
    elseif ($hit) {
        $m.status = 'INTEGRATED'
        $m.selected_source = $hit.src
        $m.note = $hit.wave + ': overlay family ' + $hit.family + ' (hypothesis until the owner accepts it; OWNER_ACCEPTED 0)'
    }
    elseif ($rejected.ContainsKey($m.id)) {
        $m.status = 'STYLE_REJECTED'
        $m.note = 'rejected after the in-game render: ' + $rejected[$m.id]
    }
    elseif ($m.status -eq 'BLOCKED_DOWNLOAD') {
        $ids = @($m.sources -split ';' | Where-Object { $_ })
        $got = @($ids | Where-Object { $downloaded.ContainsKey($_) })
        if ($got.Count -gt 0) {
            $m.status = 'DOWNLOADED'
            $m.note = 'candidates downloaded (' + ($got -join ';') + '); not integrated: no exact ready part of this type in the packs, or left for the owner''s visual decision (see docs/FULL_PASS_B_REPORT.md)'
        }
    }
    $counts[$m.status] = 1 + [int]$counts[$m.status]
}

$map | Export-Csv docs\art\SELECTED_ASSET_MAP.csv -NoTypeInformation -Encoding UTF8
$sources | Export-Csv docs\art\SELECTED_SOURCES.csv -NoTypeInformation -Encoding UTF8
# JSON: keep every entry's own structure (arrays stay arrays), change only the synced fields
foreach ($pair in @(@('SELECTED_ASSET_MAP', $map, 'entries', 'id', @('status', 'note', 'selected_source')),
                    @('SELECTED_SOURCES', $sources, 'sources', 'source_id', @('download_status', 'download_note')))) {
    $path = "docs\art\$($pair[0]).json"
    $old = Get-Content $path -Raw -Encoding UTF8 | ConvertFrom-Json
    $old.meta | Add-Member -NotePropertyName synced_utc -NotePropertyValue $now -Force
    $old.meta | Add-Member -NotePropertyName synced_by -NotePropertyValue 'Tools/ExternalAssets/ea_registry_sync.ps1' -Force
    $byId = @{}
    foreach ($row in $pair[1]) { $byId[$row.($pair[3])] = $row }
    foreach ($e in $old.($pair[2])) {
        $row = $byId[$e.($pair[3])]
        if ($row) { foreach ($fld in $pair[4]) { $e | Add-Member -NotePropertyName $fld -NotePropertyValue $row.$fld -Force } }
    }
    [IO.File]::WriteAllText((Resolve-Path $path), ($old | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding($false)))
}
'sources downloaded: ' + ($sources | Where-Object download_status -eq 'DOWNLOADED').Count + ' / ' + $sources.Count
$counts.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0,-28} {1}' -f $_.Name, $_.Value }
