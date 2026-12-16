# Art Delivery V1, wave B: line icons of the 7 PDA tabs after approved board 13 (docs/art/approved/13_pda_holographic.jpg):
# overview = home, quests = clipboard with a tick, signals = antenna waves, mail = envelope, catalog = upgrade chevrons,
# components = gear, research = flask. White strokes on transparency (tinted in the UI: cyan idle, amber active),
# 128 px, 8 px padding, stroke 7 px, round caps. Original procedural drawing (System.Drawing), no third-party art.
# Re-run to regenerate: powershell -File Tools\AssetFactory\ui\make_pda_icons.ps1 [-Out <dir>]
param([string]$Out = (Join-Path $PSScriptRoot '..\..\..\Assets\SpaceCleaner\Resources\UI\Icons'))
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $Out | Out-Null
$S = 128

function New-Icon([string]$name, [scriptblock]$draw, [string]$prefix = 'pda_') {
    $bmp = New-Object System.Drawing.Bitmap $S, $S, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), 7
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    & $draw $g $pen $brush
    $path = Join-Path $Out ($prefix + $name + ".png")
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose(); $pen.Dispose(); $brush.Dispose()
    $path
}

function P([float]$x, [float]$y) { New-Object System.Drawing.PointF $x, $y }

New-Icon 'overview' {
    param($g, $pen, $b)
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P 16 62), (P 64 20), (P 112 62)))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P 30 52), (P 30 108), (P 98 108), (P 98 52)))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P 54 108), (P 54 78), (P 74 78), (P 74 108)))
}
New-Icon 'quests' {
    param($g, $pen, $b)
    $g.DrawRectangle($pen, 26, 22, 76, 92)
    $g.DrawRectangle($pen, 46, 12, 36, 18)
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P 42 66), (P 56 80), (P 86 50)))
    $g.DrawLine($pen, 42, 98, 86, 98)
}
New-Icon 'signals' {
    param($g, $pen, $b)
    $g.FillEllipse($b, 56, 56, 16, 16)
    $g.DrawLine($pen, 64, 72, 64, 112)
    foreach ($r in 24, 42) {
        $g.DrawArc($pen, 64 - $r, 64 - $r, 2 * $r, 2 * $r, 200, 50)
        $g.DrawArc($pen, 64 - $r, 64 - $r, 2 * $r, 2 * $r, 290, 50)
    }
}
New-Icon 'mail' {
    param($g, $pen, $b)
    $g.DrawRectangle($pen, 16, 32, 96, 66)
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P 18 36), (P 64 72), (P 110 36)))
}
New-Icon 'catalog' {
    param($g, $pen, $b)
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P 28 66), (P 64 32), (P 100 66)))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P 28 98), (P 64 64), (P 100 98)))
}
$gear = {
    param($g, $pen, $b)
    # gear outline: 8 flat-topped teeth (outer radius 48) on a body of radius 36, hub hole radius 13
    $pts = New-Object System.Collections.Generic.List[System.Drawing.PointF]
    $n = 8; $step = 2 * [Math]::PI / $n
    for ($i = 0; $i -lt $n; $i++) {
        $c = $i * $step
        # (angle offset in steps, radius): body corner, tooth top, tooth top, body corner
        foreach ($pair in @(@(-0.30, 36), @(-0.16, 48), @(0.16, 48), @(0.30, 36))) {
            $a = $c + $pair[0] * $step
            $pts.Add((P ([float](64 + $pair[1] * [Math]::Cos($a))) ([float](64 + $pair[1] * [Math]::Sin($a)))))
        }
    }
    $g.DrawPolygon($pen, $pts.ToArray())
    $g.DrawEllipse($pen, 51, 51, 26, 26)
}
New-Icon 'components' $gear
New-Icon 'research' {
    param($g, $pen, $b)
    $g.DrawLine($pen, 44, 16, 84, 16)
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P 54 18), (P 54 52), (P 22 108), (P 106 108), (P 74 52), (P 74 18)))
    $g.DrawLine($pen, 38, 80, 90, 80)
}

# Menu icons after approved board 14 (title screen and pause menu): continue/resume = play triangle, new game = plus in a
# frame, save = tray with a down arrow, settings = gear, controls = keyboard, quit = power symbol.
New-Icon 'play' {
    param($g, $pen, $b)
    $g.DrawPolygon($pen, [System.Drawing.PointF[]]@((P 38 22), (P 104 64), (P 38 106)))
} 'menu_'
New-Icon 'new' {
    param($g, $pen, $b)
    $g.DrawRectangle($pen, 20, 20, 88, 88)
    $g.DrawLine($pen, 64, 42, 64, 86)
    $g.DrawLine($pen, 42, 64, 86, 64)
} 'menu_'
New-Icon 'save' {
    param($g, $pen, $b)
    $g.DrawLine($pen, 64, 16, 64, 74)
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P 40 52), (P 64 76), (P 88 52)))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P 18 80), (P 18 108), (P 110 108), (P 110 80)))
} 'menu_'
New-Icon 'settings' $gear 'menu_'
New-Icon 'controls' {
    param($g, $pen, $b)
    $g.DrawRectangle($pen, 12, 34, 104, 62)
    foreach ($x in 30, 50, 70, 90) { $g.FillRectangle($b, $x - 5, 50, 10, 9) }
    $g.DrawLine($pen, 40, 78, 88, 78)
} 'menu_'
New-Icon 'quit' {
    param($g, $pen, $b)
    $g.DrawArc($pen, 22, 26, 84, 84, -60, 300)
    $g.DrawLine($pen, 64, 14, 64, 62)
} 'menu_'
