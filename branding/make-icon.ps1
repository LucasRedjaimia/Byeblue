# Renders the "Leaving Blue" logo with WPF (same geometry as logo.svg / logo-small.svg)
# and writes a multi-size PNG-compressed .ico, the Mac .icns (copy it to mac\branding) and PNG exports.
# Usage: powershell -STA -File branding\make-icon.ps1 [-OutDir <dir>]
param([string]$OutDir = (Join-Path $PSScriptRoot "out"))

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
New-Item -ItemType Directory -Force $OutDir | Out-Null

function C([string]$hex) { [System.Windows.Media.ColorConverter]::ConvertFromString($hex) }
function Grad([string]$a, [string]$b, [bool]$horizontal = $false) {
    $end = if ($horizontal) { New-Object System.Windows.Point(1, 0) } else { New-Object System.Windows.Point(1, 1) }
    $g = New-Object System.Windows.Media.LinearGradientBrush((C $a), (C $b), (New-Object System.Windows.Point(0, 0)), $end)
    $g.Freeze(); $g
}
function RR($x, $y, $w, $h, $r) {
    New-Object System.Windows.Media.RectangleGeometry((New-Object System.Windows.Rect($x, $y, $w, $h)), $r, $r)
}
function Geo([string]$d) { [System.Windows.Media.Geometry]::Parse($d) }

function Solid([string]$hex) { New-Object System.Windows.Media.SolidColorBrush((C $hex)) }

function Draw-Full($dc) {
    $dc.DrawGeometry((Grad "#16223F" "#080C17"), $null, (RR 16 16 480 480 124))
    $pen = New-Object System.Windows.Media.Pen((Solid "#17FFFFFF"), 1)
    $dc.DrawGeometry($null, $pen, (RR 16.5 16.5 479 479 123.5))
    $dc.DrawGeometry((Grad "#5C97FF" "#1F5CF0"), $null, (Geo "M120 112H264V160H312V256H264V304H312V352H264V400H120A28 28 0 0 1 92 372V140A28 28 0 0 1 120 112Z"))
    $dc.DrawGeometry((Solid "#3F7DFA"), $null, (RR 284 108 48 48 8))
    $dc.DrawGeometry((Solid "#5A90FC"), $null, (RR 332 180 48 48 8))
    $dc.DrawGeometry((Solid "#5A90FC"), $null, (RR 332 280 48 48 8))
    $dc.DrawGeometry((Solid "#3F7DFA"), $null, (RR 284 356 48 48 8))
    $dc.DrawGeometry((Solid "#86ADFF"), $null, (RR 356 120 32 32 6))
    $dc.DrawGeometry((Solid "#A9C5FF"), $null, (RR 404 232 32 32 6))
    $dc.DrawGeometry((Solid "#86ADFF"), $null, (RR 356 364 32 32 6))
}

function Draw-Small($dc) {
    $dc.DrawGeometry((Grad "#16223F" "#080C17"), $null, (RR 0 0 512 512 112))
    $dc.DrawGeometry((Grad "#6BA0FF" "#2A66F5"), $null, (Geo "M96 96H256V160H320V256H256V320H320V384H256V416H96Z"))
    $dc.DrawGeometry((Solid "#5A90FC"), $null, (RR 288 64 64 64 0))
    $dc.DrawGeometry((Solid "#86ADFF"), $null, (RR 352 192 64 64 0))
    $dc.DrawGeometry((Solid "#86ADFF"), $null, (RR 352 320 64 64 0))
    $dc.DrawGeometry((Solid "#5A90FC"), $null, (RR 288 416 32 32 0))
    $dc.DrawGeometry((Solid "#A9C5FF"), $null, (RR 448 256 32 32 0))
}

function Render-Png([int]$size, [bool]$small) {
    $dv = New-Object System.Windows.Media.DrawingVisual
    $dc = $dv.RenderOpen()
    $s = $size / 512.0
    $dc.PushTransform((New-Object System.Windows.Media.ScaleTransform($s, $s)))
    if ($small) { Draw-Small $dc } else { Draw-Full $dc }
    $dc.Pop(); $dc.Close()
    $rtb = New-Object System.Windows.Media.Imaging.RenderTargetBitmap($size, $size, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($dv)
    $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($rtb))
    $ms = New-Object System.IO.MemoryStream
    $enc.Save($ms)
    , $ms.ToArray()
}

# Optical switch: <= 24 px uses the simplified variant
$sizes = 16, 20, 24, 32, 40, 48, 64, 96, 128, 256
$images = @()
foreach ($sz in $sizes) {
    $png = Render-Png $sz ($sz -le 24)
    $images += , @{ Size = $sz; Bytes = $png }
    [System.IO.File]::WriteAllBytes((Join-Path $OutDir "logo-$sz.png"), $png)
}
[System.IO.File]::WriteAllBytes((Join-Path $OutDir "logo-512.png"), (Render-Png 512 $false))

# ICO container (PNG-compressed entries, Vista+)
$ms = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($ms)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $dim = if ($img.Size -ge 256) { 0 } else { $img.Size }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$img.Bytes.Length); $bw.Write([uint32]$offset)
    $offset += $img.Bytes.Length
}
foreach ($img in $images) { $bw.Write($img.Bytes) }
$bw.Flush()
$icoPath = Join-Path $OutDir "dumpfinder.ico"
[System.IO.File]::WriteAllBytes($icoPath, $ms.ToArray())
Write-Output "Wrote $icoPath ($([math]::Round((Get-Item $icoPath).Length / 1KB, 1)) KB, $($images.Count) sizes)"

# ICNS container: ARGB entries for 16 and 32 px, PNG above (same entries as Apple's iconutil)
function BE([uint32]$n) { $b = [System.BitConverter]::GetBytes($n); [array]::Reverse($b); , $b }
function Argb-Entry([int]$size) {
    $png = New-Object System.IO.MemoryStream(, (Render-Png $size $false))
    $frame = [System.Windows.Media.Imaging.BitmapFrame]::Create($png)
    $bmp = New-Object System.Windows.Media.Imaging.FormatConvertedBitmap($frame, [System.Windows.Media.PixelFormats]::Bgra32, $null, 0)
    $px = New-Object byte[] ($size * $size * 4)
    $bmp.CopyPixels($px, $size * 4, 0)
    $out = New-Object System.IO.MemoryStream
    $out.Write([System.Text.Encoding]::ASCII.GetBytes("ARGB"), 0, 4)
    foreach ($channel in 3, 2, 1, 0) {
        # Each channel on its own, as literal runs of at most 128 bytes (length - 1, then the bytes)
        for ($i = 0; $i -lt $size * $size; $i += 128) {
            $n = [math]::Min(128, $size * $size - $i)
            $out.WriteByte($n - 1)
            for ($k = 0; $k -lt $n; $k++) { $out.WriteByte($px[($i + $k) * 4 + $channel]) }
        }
    }
    , $out.ToArray()
}
$entries = @(
    @("ic12", (Render-Png 64 $false)), @("ic07", (Render-Png 128 $false)), @("ic13", (Render-Png 256 $false)), @("ic08", (Render-Png 256 $false)),
    @("ic04", (Argb-Entry 16)), @("ic14", (Render-Png 512 $false)), @("ic09", (Render-Png 512 $false)), @("ic05", (Argb-Entry 32)),
    @("ic10", (Render-Png 1024 $false)), @("ic11", (Render-Png 32 $false))
)
$ms = New-Object System.IO.MemoryStream
foreach ($e in $entries) {
    $ms.Write([System.Text.Encoding]::ASCII.GetBytes($e[0]), 0, 4)
    $ms.Write((BE ($e[1].Length + 8)), 0, 4)
    $ms.Write($e[1], 0, $e[1].Length)
}
$icns = New-Object System.IO.MemoryStream
$icns.Write([System.Text.Encoding]::ASCII.GetBytes("icns"), 0, 4)
$icns.Write((BE ($ms.Length + 8)), 0, 4)
$icns.Write($ms.ToArray(), 0, $ms.Length)
$icnsPath = Join-Path $OutDir "Byeblue.icns"
[System.IO.File]::WriteAllBytes($icnsPath, $icns.ToArray())
Write-Output "Wrote $icnsPath ($([math]::Round((Get-Item $icnsPath).Length / 1KB, 1)) KB)"
