# Regenerates src/SnappiSnippy/Assets/app.ico and recording.ico (multi-size, PNG-compressed).
# Run:  powershell -File tools/make-icons.ps1
Add-Type -AssemblyName System.Drawing

$assets = Join-Path $PSScriptRoot '..\src\SnappiSnippy\Assets'
New-Item -ItemType Directory -Force $assets | Out-Null

function New-RoundedRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function Render-Icon([int]$size, [bool]$recording) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)

    # Rounded gradient tile
    $m = $size * 0.04
    $tile = New-RoundedRect $m $m ($size - 2 * $m) ($size - 2 * $m) ($size * 0.22)
    $rect = New-Object System.Drawing.RectangleF 0, 0, $size, $size
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect,
        ([System.Drawing.Color]::FromArgb(255, 0x14, 0xB8, 0xA6)),
        ([System.Drawing.Color]::FromArgb(255, 0x4F, 0x46, 0xE5)), 45.0
    $g.FillPath($grad, $tile)

    # Viewfinder corner brackets
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([single][Math]::Max(1.2, $size * 0.075))
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $a = $size * 0.25; $b = $size * 0.75; $arm = $size * 0.17
    $g.DrawLine($pen, $a, $a + $arm, $a, $a); $g.DrawLine($pen, $a, $a, $a + $arm, $a)
    $g.DrawLine($pen, $b - $arm, $a, $b, $a); $g.DrawLine($pen, $b, $a, $b, $a + $arm)
    $g.DrawLine($pen, $a, $b - $arm, $a, $b); $g.DrawLine($pen, $a, $b, $a + $arm, $b)
    $g.DrawLine($pen, $b - $arm, $b, $b, $b); $g.DrawLine($pen, $b, $b, $b, $b - $arm)

    # Shutter dot
    $c = $size / 2; $rad = $size * 0.11
    $g.FillEllipse([System.Drawing.Brushes]::White, $c - $rad, $c - $rad, 2 * $rad, 2 * $rad)

    # Recording badge: red dot with a white ring, bottom-right
    if ($recording) {
        $br = $size * 0.23; $bx = $size * 0.70; $by = $size * 0.70
        $ring = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([single][Math]::Max(1.0, $size * 0.05))
        $g.FillEllipse((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0xE5, 0x25, 0x3B))), $bx - $br, $by - $br, 2 * $br, 2 * $br)
        $g.DrawEllipse($ring, $bx - $br, $by - $br, 2 * $br, 2 * $br)
    }
    $g.Dispose()
    return $bmp
}

function Write-Ico([string]$path, [bool]$recording) {
    $sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
    $pngs = foreach ($s in $sizes) {
        $bmp = Render-Icon $s $recording
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        , $ms.ToArray()
    }
    $fs = [System.IO.File]::Create($path)
    $w = New-Object System.IO.BinaryWriter $fs
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $s = $sizes[$i]; $len = $pngs[$i].Length
        $w.Write([byte]$(if ($s -ge 256) { 0 } else { $s })); $w.Write([byte]$(if ($s -ge 256) { 0 } else { $s }))
        $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([uint16]1); $w.Write([uint16]32)
        $w.Write([uint32]$len); $w.Write([uint32]$offset)
        $offset += $len
    }
    foreach ($p in $pngs) { $w.Write($p) }
    $w.Close(); $fs.Close()
}

Write-Ico (Join-Path $assets 'app.ico') $false
Write-Ico (Join-Path $assets 'recording.ico') $true

# Preview sheet for eyeballing (not used by the app)
$sheet = New-Object System.Drawing.Bitmap 560, 280
$sg = [System.Drawing.Graphics]::FromImage($sheet)
$sg.Clear([System.Drawing.Color]::FromArgb(255, 0x30, 0x30, 0x30))
$sg.DrawImage((Render-Icon 256 $false), 10, 10, 256, 256)
$sg.DrawImage((Render-Icon 256 $true), 290, 10, 256, 256)
$preview = Join-Path $env:TEMP 'snappisnippy-icons-preview.png'
$sheet.Save($preview)
Write-Host "Wrote app.ico and recording.ico to $assets (preview: $preview)"
