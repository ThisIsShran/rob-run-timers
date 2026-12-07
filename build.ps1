# Builds RobRunTimers.exe with the C# compiler that ships with Windows. No installs needed.
#   powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1            (compile only, uses logo\app.ico)
#   powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 -Logo      (redraw the logo and app.ico first)
param([switch]$Logo)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$logoDir = Join-Path $root "logo"
$dist = Join-Path $root "dist"
New-Item -ItemType Directory -Force $dist | Out-Null
Add-Type -AssemblyName System.Drawing

function Hex([string]$h) { return [System.Drawing.ColorTranslator]::FromHtml($h) }

function Round-Path([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return ,$p
}

# Draws the logo at 1024 px. Mirrors logo\logo.svg (full mark) and logo\logo_small.svg (tray sizes).
function Draw-Logo([bool]$small, [string]$png) {
    $bmp = New-Object System.Drawing.Bitmap(1024, 1024, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    if ($small) {
        $bg = Round-Path 16 16 992 992 224
        $g.FillPath((New-Object System.Drawing.SolidBrush (Hex "#12151B")), $bg)
        $track = New-Object System.Drawing.Pen((Hex "#2A2F3A"), 128)
        $g.DrawEllipse($track, 144, 144, 736, 736)
        $gold = New-Object System.Drawing.Pen((Hex "#FBBF24"), 128)
        $g.DrawArc($gold, 144, 144, 736, 736, -90, 305)
        $g.FillEllipse((New-Object System.Drawing.SolidBrush (Hex "#4ADE80")), 336, 336, 352, 352)
    } else {
        $bg = Round-Path 32 32 960 960 216
        $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            [System.Drawing.PointF]::new(0, 30), [System.Drawing.PointF]::new(0, 994), (Hex "#1D212A"), (Hex "#0C0E12"))
        $g.FillPath($bgBrush, $bg)
        $g.DrawPath((New-Object System.Drawing.Pen((Hex "#2C313C"), 6)), $bg)

        $track = New-Object System.Drawing.Pen((Hex "#262B35"), 72)
        $g.DrawEllipse($track, 140, 140, 744, 744)
        $g.DrawEllipse($track, 244, 244, 536, 536)

        $goldBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            [System.Drawing.PointF]::new(100, 100), [System.Drawing.PointF]::new(924, 924), (Hex "#FDE68A"), (Hex "#F59E0B"))
        $gold = New-Object System.Drawing.Pen($goldBrush, 72)
        $gold.StartCap = [System.Drawing.Drawing2D.LineCap]::Round; $gold.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $g.DrawArc($gold, 140, 140, 744, 744, -90, 310)

        $greenBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            [System.Drawing.PointF]::new(0, 200), [System.Drawing.PointF]::new(0, 824), (Hex "#86EFAC"), (Hex "#22C55E"))
        $green = New-Object System.Drawing.Pen($greenBrush, 72)
        $green.StartCap = [System.Drawing.Drawing2D.LineCap]::Round; $green.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $g.DrawArc($green, 244, 244, 536, 536, -90, 180)

        $leafBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            [System.Drawing.PointF]::new(0, 340), [System.Drawing.PointF]::new(0, 690), (Hex "#A7F3D0"), (Hex "#22C55E"))
        $leaflets = @(@(0, 0.98), @(-40, 0.84), @(40, 0.84), @(-80, 0.62), @(80, 0.62), @(-118, 0.34), @(118, 0.34))
        foreach ($l in $leaflets) {
            $p = New-Object System.Drawing.Drawing2D.GraphicsPath
            $p.AddBezier(0, 0, -58, -70, -46, -170, 0, -240)
            $p.AddBezier(0, -240, 46, -170, 58, -70, 0, 0)
            $p.CloseFigure()
            $m = New-Object System.Drawing.Drawing2D.Matrix
            $m.Translate(512, 600); $m.Rotate([single]$l[0]); $m.Scale([single]$l[1], [single]$l[1])
            $p.Transform($m)
            $g.FillPath($leafBrush, $p)
        }
        $stem = Round-Path 503 594 18 74 9
        $g.FillPath($leafBrush, $stem)
    }
    $g.Dispose()
    $bmp.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

function Resize-Png([System.Drawing.Image]$src, [int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $ia = New-Object System.Drawing.Imaging.ImageAttributes
    $ia.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
    $rect = New-Object System.Drawing.Rectangle(0, 0, $size, $size)
    $g.DrawImage($src, $rect, 0, 0, $src.Width, $src.Height, [System.Drawing.GraphicsUnit]::Pixel, $ia)
    $g.Dispose()
    return $bmp
}

function Dib-Bytes([System.Drawing.Bitmap]$bmp) {
    $w = $bmp.Width; $h = $bmp.Height
    $rect = New-Object System.Drawing.Rectangle(0, 0, $w, $h)
    $data = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $px = New-Object byte[] ($w * $h * 4)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $px, 0, $px.Length)
    $bmp.UnlockBits($data)
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([int]40); $bw.Write([int]$w); $bw.Write([int]($h * 2)); $bw.Write([int16]1); $bw.Write([int16]32)
    $bw.Write([int]0); $bw.Write([int]($w * $h * 4)); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0)
    for ($y = $h - 1; $y -ge 0; $y--) { $bw.Write($px, $y * $w * 4, $w * 4) }
    $maskRow = [int]([math]::Floor(($w + 31) / 32)) * 4
    $bw.Write((New-Object byte[] ($maskRow * $h)))
    $bw.Flush()
    return ,$ms.ToArray()
}

if ($Logo -or -not (Test-Path (Join-Path $logoDir "app.ico"))) {
    $big = Join-Path $logoDir "logo_1024.png"
    $small = Join-Path $logoDir "logo_small_1024.png"
    Remove-Item $big, $small -ErrorAction SilentlyContinue
    Draw-Logo $false $big
    Draw-Logo $true $small
    $imgBig = [System.Drawing.Image]::FromFile($big)
    $imgSmall = [System.Drawing.Image]::FromFile($small)

    $entries = @()
    foreach ($size in 16, 20, 24, 32, 48, 64, 256) {
        $src = $imgBig; if ($size -le 24) { $src = $imgSmall }
        $bmp = Resize-Png $src $size
        if ($size -eq 256) {
            $pm = New-Object System.IO.MemoryStream
            $bmp.Save($pm, [System.Drawing.Imaging.ImageFormat]::Png)
            $bytes = $pm.ToArray()
            $bmp.Save((Join-Path $logoDir "logo_256.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        } else {
            $bytes = Dib-Bytes $bmp
        }
        $entries += ,@($size, $bytes)
        $bmp.Dispose()
    }
    $imgBig.Dispose(); $imgSmall.Dispose()

    $ico = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter($ico)
    $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$entries.Count)
    $offset = 6 + 16 * $entries.Count
    foreach ($e in $entries) {
        $sz = $e[0]; $b = $e[1]
        $dim = [byte]($sz % 256)
        $w.Write($dim); $w.Write($dim); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$b.Length); $w.Write([int]$offset)
        $offset += $b.Length
    }
    foreach ($e in $entries) { $w.Write([byte[]]$e[1]) }
    $w.Flush()
    [System.IO.File]::WriteAllBytes((Join-Path $logoDir "app.ico"), $ico.ToArray())
    Write-Host "icon written: logo\app.ico"
}

$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path "$fw\csc.exe")) { $fw = "C:\Windows\Microsoft.NET\Framework\v4.0.30319" }
$speech = Get-ChildItem -Path $fw -Recurse -Filter System.Speech.dll -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $speech) { $speech = Get-ChildItem "C:\Windows\Microsoft.NET\assembly\GAC_MSIL\System.Speech" -Recurse -Filter System.Speech.dll | Select-Object -First 1 }
$ico = Join-Path $logoDir "app.ico"
$out = Join-Path $dist "RobRunTimers.exe"
& "$fw\csc.exe" /nologo /target:winexe /optimize+ /platform:anycpu "/out:$out" "/win32icon:$ico" "/resource:$ico,app.ico" `
    "/r:$($speech.FullName)" /r:System.Windows.Forms.dll /r:System.Drawing.dll (Join-Path $root "src\RobRunTimers.cs")
if ($LASTEXITCODE -ne 0) { throw "compile failed" }
Write-Host ("built: " + $out + "  (" + [math]::Round((Get-Item $out).Length / 1KB) + " KB)")
