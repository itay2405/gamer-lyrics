# Builds the README pictures in docs\ from the self-test's real renders (run build.ps1 first).
# Overlay renders are placed on a dark stand-in "game" backdrop; the settings window and menu are used as rendered.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$root = Resolve-Path "$PSScriptRoot\.."
$t = Join-Path $env:TEMP "gamerlyrics-selftest"
if (-not (Test-Path "$t\readme-karaoke.png")) { throw "run build.ps1 first (no self-test renders in $t)" }
$docs = Join-Path $root "docs"

function Backdrop([int]$w, [int]$h) {
  $b = [Drawing.Bitmap]::new($w, $h); $g = [Drawing.Graphics]::FromImage($b)
  $g.SmoothingMode = "AntiAlias"
  $sky = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0, 0), [Drawing.Point]::new(0, $h),
    [Drawing.Color]::FromArgb(24, 30, 48), [Drawing.Color]::FromArgb(58, 34, 46))
  $g.FillRectangle($sky, 0, 0, $w, $h)
  # far and near hills
  foreach ($layer in @(@{ y = 0.62; c = [Drawing.Color]::FromArgb(36, 30, 44); a = 60 }, @{ y = 0.78; c = [Drawing.Color]::FromArgb(18, 15, 22); a = 90 })) {
    $pts = [Collections.Generic.List[Drawing.PointF]]::new()
    $pts.Add([Drawing.PointF]::new(0, $h))
    for ($x = 0; $x -le $w; $x += 20) { $pts.Add([Drawing.PointF]::new($x, $h * $layer.y + [Math]::Sin($x / 140.0 + $layer.a) * $layer.a * 0.5 + [Math]::Sin($x / 53.0) * 9)) }
    $pts.Add([Drawing.PointF]::new($w, $h))
    $g.FillPolygon([Drawing.SolidBrush]::new($layer.c), $pts.ToArray())
  }
  # moon
  $g.FillEllipse([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(40, 230, 220, 240)), $w * 0.8 - 60, $h * 0.14 - 60, 120, 120)
  $g.FillEllipse([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(200, 225, 218, 232)), $w * 0.8 - 34, $h * 0.14 - 34, 68, 68)
  $g.Dispose(); $b
}

function Scene($overlay, $out, [int]$w = 1280, [int]$h = 520) {
  $bg = Backdrop $w $h
  $o = [Drawing.Image]::FromFile($overlay)
  $scale = [Math]::Min(1.0, ($w - 80) / $o.Width)
  $ow = [int]($o.Width * $scale); $oh = [int]($o.Height * $scale)
  $g = [Drawing.Graphics]::FromImage($bg); $g.InterpolationMode = "HighQualityBicubic"
  $g.DrawImage($o, [int](($w - $ow) / 2), [int](($h - $oh) / 2), $ow, $oh)
  $g.Dispose(); $bg.Save($out); $bg.Dispose(); $o.Dispose()
}

Scene "$t\readme-karaoke.png" "$docs\karaoke.png"
Scene "$t\readme-duet.png" "$docs\duet.png"
Scene "$t\readme-languages.png" "$docs\languages.png"
Copy-Item "$t\settings-karaoke.png" "$docs\settings.png"
Copy-Item "$t\settings-languages.png" "$docs\settings-languages.png"
Copy-Item "$t\menu.png" "$docs\menu.png"
Get-ChildItem $docs | Format-Table Name, Length
