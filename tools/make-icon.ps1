#requires -Version 5.1
<#
.SYNOPSIS
    生成应用图标 assets\icon.ico（纯代码绘制，不需要任何图片素材）。
#>
[CmdletBinding()]
param(
    [string]$OutFile = (Join-Path $PSScriptRoot '..\assets\icon.ico'),
    [string]$PreviewPng = ''
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-RoundedRectPath {
    param([single]$X, [single]$Y, [single]$W, [single]$H, [single]$R)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $R * 2
    $path.AddArc($X, $Y, $d, $d, 180, 90)
    $path.AddArc(($X + $W - $d), $Y, $d, $d, 270, 90)
    $path.AddArc(($X + $W - $d), ($Y + $H - $d), $d, $d, 0, 90)
    $path.AddArc($X, ($Y + $H - $d), $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-TimerIcon {
    param([int]$Size)

    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $k = [single]($Size / 256.0)
    $f = [single]$Size

    # 背景：圆角方块 + 纵向渐变
    $bgRect = New-Object System.Drawing.RectangleF(0, 0, $f, $f)
    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $bgRect,
        [System.Drawing.Color]::FromArgb(255, 48, 60, 92),
        [System.Drawing.Color]::FromArgb(255, 20, 24, 38),
        [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
    $g.FillPath($bgBrush, (New-RoundedRectPath -X 0 -Y 0 -W $f -H $f -R ([single](60 * $k))))

    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 236, 240, 247))

    # 顶部按钮与连接柱
    $g.FillPath($white, (New-RoundedRectPath -X ([single](106 * $k)) -Y ([single](34 * $k)) -W ([single](44 * $k)) -H ([single](20 * $k)) -R ([single](6 * $k))))
    $g.FillRectangle($white, [single](119 * $k), [single](50 * $k), [single](18 * $k), [single](20 * $k))

    # 表盘：浅色轨道 + 蓝色进度弧
    $cx  = [single](128 * $k)
    $cy  = [single](144 * $k)
    $rad = [single](66 * $k)
    $pw  = [single](15 * $k)
    $ring = New-Object System.Drawing.RectangleF(($cx - $rad), ($cy - $rad), ($rad * 2), ($rad * 2))

    $track = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(56, 255, 255, 255), $pw)
    $g.DrawEllipse($track, $ring)

    $arc = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 56, 189, 248), $pw)
    $arc.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $arc.EndCap   = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($arc, $ring, [single](-90), [single](270))

    # 指针
    $hand = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 255, 255, 255), [single](11 * $k))
    $hand.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $hand.EndCap   = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($hand, $cx, $cy, $cx, [single]($cy - 40 * $k))
    $g.DrawLine($hand, $cx, $cy, [single]($cx + 30 * $k), $cy)
    $g.FillEllipse($white, [single]($cx - 8 * $k), [single]($cy - 8 * $k), [single](16 * $k), [single](16 * $k))

    $g.Dispose()
    return $bmp
}

function ConvertTo-IconEntry {
    param([System.Drawing.Bitmap]$Bitmap)

    $size = $Bitmap.Width
    $rect = New-Object System.Drawing.Rectangle(0, 0, $size, $size)
    $locked = $Bitmap.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $stride = $locked.Stride
    $pixels = New-Object byte[] ($stride * $size)
    [System.Runtime.InteropServices.Marshal]::Copy($locked.Scan0, $pixels, 0, $pixels.Length)
    $Bitmap.UnlockBits($locked)

    $maskRow  = [int]([Math]::Ceiling($size / 32.0) * 4)
    $maskSize = $maskRow * $size

    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([uint32]40)                              # BITMAPINFOHEADER
    $bw.Write([int32]$size)
    $bw.Write([int32]($size * 2))                      # XOR + AND 高度
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]0)
    $bw.Write([uint32]($size * $size * 4 + $maskSize))
    $bw.Write([int32]0)
    $bw.Write([int32]0)
    $bw.Write([uint32]0)
    $bw.Write([uint32]0)
    for ($y = $size - 1; $y -ge 0; $y--) {
        $bw.Write($pixels, ($y * $stride), $stride)    # 自下而上
    }
    $bw.Write([byte[]]::new($maskSize), 0, $maskSize)  # 全透明掩码，实际由 alpha 决定
    $bw.Flush()

    $data = $ms.ToArray()
    $bw.Close()
    return ,$data
}

$dir = Split-Path -Parent $OutFile
if ($dir -and -not (Test-Path -LiteralPath $dir)) {
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
}

$sizes = @(16, 32, 48, 64, 128, 256)
$entries = @()
foreach ($size in $sizes) {
    $bmp = New-TimerIcon -Size $size
    $entries += ,(ConvertTo-IconEntry -Bitmap $bmp)
    if ($size -eq 256 -and $PreviewPng) {
        $bmp.Save($PreviewPng, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    $bmp.Dispose()
}

$fs = [System.IO.File]::Create($OutFile)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$entries.Count)

$offset = 6 + 16 * $entries.Count
for ($i = 0; $i -lt $entries.Count; $i++) {
    $size = $sizes[$i]
    $dim = if ($size -ge 256) { 0 } else { $size }
    $bw.Write([byte]$dim)
    $bw.Write([byte]$dim)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$entries[$i].Length)
    $bw.Write([uint32]$offset)
    $offset += $entries[$i].Length
}
foreach ($entry in $entries) {
    $bw.Write($entry, 0, $entry.Length)
}
$bw.Flush()
$bw.Close()
$fs.Close()

'图标已生成: {0}  ({1} 字节)' -f $OutFile, (Get-Item -LiteralPath $OutFile).Length
