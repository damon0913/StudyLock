param(
    [string]$SourceImage = "",
    [switch]$GenerateDefault
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$assetsDir = Join-Path $root "assets"
if (-not (Test-Path $assetsDir)) { New-Item -ItemType Directory -Path $assetsDir | Out-Null }

function New-RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $d = $r * 2
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Write-MultiResIco([System.Collections.ArrayList]$bitmaps, [int[]]$sizes, [string]$icoPath) {
    $pngBlobs = @()
    for ($i = 0; $i -lt $bitmaps.Count; $i++) {
        $ms = New-Object System.IO.MemoryStream
        $bitmaps[$i].Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $pngBlobs += ,($ms.ToArray())
        $ms.Dispose()
    }

    $fs = [System.IO.File]::Open($icoPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
    $bw = New-Object System.IO.BinaryWriter($fs)
    try {
        $bw.Write([uint16]0)
        $bw.Write([uint16]1)
        $bw.Write([uint16]$sizes.Count)

        $offset = 6 + (16 * $sizes.Count)
        for ($i = 0; $i -lt $sizes.Count; $i++) {
            $sz = $sizes[$i]
            $blob = $pngBlobs[$i]
            $dimByte = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
            $bw.Write($dimByte)
            $bw.Write($dimByte)
            $bw.Write([byte]0)
            $bw.Write([byte]0)
            $bw.Write([uint16]1)
            $bw.Write([uint16]32)
            $bw.Write([uint32]$blob.Length)
            $bw.Write([uint32]$offset)
            $offset += $blob.Length
        }

        for ($i = 0; $i -lt $pngBlobs.Count; $i++) {
            $bw.Write($pngBlobs[$i])
        }
    } finally {
        $bw.Dispose()
        $fs.Dispose()
    }
}

function New-DefaultIconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)

        $s = [float]$size
        $pad = $s * 0.03
        $bgRect = New-Object System.Drawing.RectangleF($pad, $pad, ($s - $pad * 2), ($s - $pad * 2))
        $bgPath = New-RoundedPath $bgRect.X $bgRect.Y $bgRect.Width $bgRect.Height ($s * 0.22)

        # 深藍漸層底色
        $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            (New-Object System.Drawing.PointF(0, 0)),
            (New-Object System.Drawing.PointF($s, $s)),
            [System.Drawing.Color]::FromArgb(255, 30, 41, 82),
            [System.Drawing.Color]::FromArgb(255, 11, 18, 36)
        )
        $g.FillPath($grad, $bgPath)
        $grad.Dispose()

        # 細緻靛藍外框
        $borderPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(140, 99, 102, 241), [Math]::Max(1.0, $s * 0.024))
        $g.DrawPath($borderPen, $bgPath)
        $borderPen.Dispose()
        $bgPath.Dispose()

        # 專注計時圓環軌道
        $ringMargin = $s * 0.16
        $ringSize = $s - ($ringMargin * 2)
        $ringThickness = [Math]::Max(1.8, $s * 0.075)
        $trackPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(70, 148, 163, 184), $ringThickness)
        $g.DrawEllipse($trackPen, $ringMargin, $ringMargin, $ringSize, $ringSize)
        $trackPen.Dispose()

        # 翠綠專注進度弧線（270 度）
        $arcPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 16, 185, 129), $ringThickness)
        $arcPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $arcPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $g.DrawArc($arcPen, $ringMargin, $ringMargin, $ringSize, $ringSize, -90, 265)
        $arcPen.Dispose()

        # 中央極簡鎖頭（鎖環 + 鎖身 + 翡翠鎖孔）
        $shackleW = $s * 0.24
        $shackleH = $s * 0.22
        $shackleX = ($s - $shackleW) / 2.0
        $shackleY = $s * 0.30
        $shacklePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 248, 250, 252), [Math]::Max(1.5, $s * 0.062))
        $shacklePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $shacklePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $g.DrawArc($shacklePen, $shackleX, $shackleY, $shackleW, $shackleH, 180, 180)
        $g.DrawLine($shacklePen, $shackleX, ($shackleY + $shackleH / 2.0), $shackleX, ($s * 0.49))
        $g.DrawLine($shacklePen, ($shackleX + $shackleW), ($shackleY + $shackleH / 2.0), ($shackleX + $shackleW), ($s * 0.49))
        $shacklePen.Dispose()

        $bodyW = $s * 0.38
        $bodyH = $s * 0.27
        $bodyX = ($s - $bodyW) / 2.0
        $bodyY = $s * 0.47
        $bodyPath = New-RoundedPath $bodyX $bodyY $bodyW $bodyH ($s * 0.06)
        $bodyBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 248, 250, 252))
        $g.FillPath($bodyBrush, $bodyPath)
        $bodyBrush.Dispose()
        $bodyPath.Dispose()

        # 鎖孔亮點
        if ($size -ge 24) {
            $dotSz = $s * 0.085
            $dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 16, 185, 129))
            $g.FillEllipse($dotBrush, (($s - $dotSz) / 2.0), ($bodyY + ($bodyH - $dotSz) / 2.0), $dotSz, $dotSz)
            $dotBrush.Dispose()
        }
    } finally {
        $g.Dispose()
    }
    return $bmp
}

$sizes = @(256, 128, 64, 48, 32, 16)

if ($GenerateDefault -or [string]::IsNullOrWhiteSpace($SourceImage)) {
    $pngOut = Join-Path $assetsDir "StudyLock.png"
    $icoOut = Join-Path $assetsDir "StudyLock.ico"

    $bmps = New-Object System.Collections.ArrayList
    try {
        foreach ($sz in $sizes) {
            [void]$bmps.Add((New-DefaultIconBitmap $sz))
        }
        $bmps[0].Save($pngOut, [System.Drawing.Imaging.ImageFormat]::Png)
        Write-MultiResIco $bmps $sizes $icoOut
    } finally {
        foreach ($b in $bmps) { $b.Dispose() }
    }

    $testIcon = New-Object System.Drawing.Icon($icoOut)
    $testIcon.Dispose()
    Write-Host "Generated open-source default icon: $icoOut" -ForegroundColor Green
    exit 0
}

if (-not (Test-Path $SourceImage)) {
    throw "Source image not found: $SourceImage"
}

$resolvedSrc = (Resolve-Path $SourceImage).Path
$pngOut = Join-Path $assetsDir "custom.png"
$icoOut = Join-Path $assetsDir "custom.ico"

$uri = New-Object Uri($resolvedSrc)
$decoder = [System.Windows.Media.Imaging.BitmapDecoder]::Create(
    $uri,
    [System.Windows.Media.Imaging.BitmapCreateOptions]::None,
    [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad
)
$encoder = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
$encoder.Frames.Add($decoder.Frames[0])

$mem = New-Object System.IO.MemoryStream
$encoder.Save($mem)
$mem.Position = 0

$srcBmp = [System.Drawing.Bitmap]::FromStream($mem)
$bmps = New-Object System.Collections.ArrayList
try {
    $side = [Math]::Min($srcBmp.Width, $srcBmp.Height)
    $cropX = [int](($srcBmp.Width - $side) / 2)
    $cropY = [int](($srcBmp.Height - $side) / 2)

    foreach ($sz in $sizes) {
        $bmp = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        try {
            $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
            $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
            $g.Clear([System.Drawing.Color]::Transparent)

            $path = New-RoundedPath 0 0 $sz $sz ([Math]::Max(2, [int]([Math]::Round($sz * 0.18))))
            $g.SetClip($path)
            $destRect = New-Object System.Drawing.Rectangle(0, 0, $sz, $sz)
            $srcRect = New-Object System.Drawing.Rectangle($cropX, $cropY, $side, $side)
            $g.DrawImage($srcBmp, $destRect, $srcRect, [System.Drawing.GraphicsUnit]::Pixel)
            $path.Dispose()
        } finally {
            $g.Dispose()
        }
        [void]$bmps.Add($bmp)
    }

    $bmps[0].Save($pngOut, [System.Drawing.Imaging.ImageFormat]::Png)
    Write-MultiResIco $bmps $sizes $icoOut
} finally {
    foreach ($b in $bmps) { $b.Dispose() }
    $srcBmp.Dispose()
    $mem.Dispose()
}

$testIcon = New-Object System.Drawing.Icon($icoOut)
$testIcon.Dispose()
Write-Host "Generated local custom icon (gitignored): $icoOut" -ForegroundColor Green
