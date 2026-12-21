# Renders the "Leaving Blue" logo with WPF (same geometry as logo.svg / logo-small.svg)
# and writes a multi-size PNG-compressed .ico and PNG exports.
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
