# ref\AppIcon.png(1024px)로 Windows 아이콘(.ico, PNG 압축 여러 크기)과 창에 쓸 256px PNG를 만든다.
#   pwsh tools\MakeIcon.ps1
param(
  [string]$Source = "$PSScriptRoot\..\ref\AppIcon.png",
  [string]$OutDir = "$PSScriptRoot\..\src\Tacked.App\Assets"
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $OutDir | Out-Null
$src = [System.Drawing.Image]::FromFile((Resolve-Path $Source))
try {
  function Get-Png([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.DrawImage($src, 0, 0, $size, $size)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return ,$ms.ToArray()
  }
  $sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
  $images = foreach ($s in $sizes) { ,(Get-Png $s) }
  $out = New-Object System.IO.MemoryStream
  $w = New-Object System.IO.BinaryWriter $out
  $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
  $offset = 6 + 16 * $sizes.Count
  for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $images[$i].Length
    $w.Write([byte]($s % 256)); $w.Write([byte]($s % 256)); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$len); $w.Write([uint32]$offset)
    $offset += $len
  }
  foreach ($img in $images) { $w.Write($img) }
  $w.Flush()
  [System.IO.File]::WriteAllBytes((Join-Path $OutDir 'AppIcon.ico'), $out.ToArray())
  [System.IO.File]::WriteAllBytes((Join-Path $OutDir 'AppIcon.png'), (Get-Png 256))
} finally { $src.Dispose() }
Get-ChildItem $OutDir | Select-Object Name, Length
