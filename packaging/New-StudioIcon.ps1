$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sizes = 16,24,32,48,64,128,256
$path = Join-Path $PSScriptRoot '..\src\NetSim.UI\Studio.ico'
$icon = [IO.BinaryWriter]::new([IO.File]::Create($path))
try {
    $icon.Write([uint16]0)
    $icon.Write([uint16]1)
    $icon.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    $images = foreach ($n in $sizes) {
        $bmp = [Drawing.Bitmap]::new($n,$n)
        $g = [Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = 'AntiAlias'
        $g.ScaleTransform($n/64,$n/64)
        $shape = [Drawing.Drawing2D.GraphicsPath]::new()
        $shape.AddArc(2,2,24,24,180,90)
        $shape.AddArc(38,2,24,24,270,90)
        $shape.AddArc(38,38,24,24,0,90)
        $shape.AddArc(2,38,24,24,90,90)
        $shape.CloseFigure()
        $gradient = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,64,64),[Drawing.Color]::RoyalBlue,[Drawing.Color]::MidnightBlue,60.0)
        $g.FillPath($gradient,$shape)
        $edge = [Drawing.Pen]::new([Drawing.Color]::White,4)
        # TopoKurgu'nun T harfi: üç düğümü bağlayan ortak hat.
        $g.DrawLine($edge,15,20,49,20)
        $g.DrawLine($edge,32,20,32,47)
        foreach ($x in 15,49) { $g.FillEllipse([Drawing.Brushes]::White,$x-6,14,12,12) }
        $g.FillEllipse([Drawing.Brushes]::White,26,41,12,12)
        $g.FillEllipse([Drawing.Brushes]::Turquoise,25,13,14,14)
        $stream = [IO.MemoryStream]::new()
        $bmp.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
        $icon.Write([byte]($n % 256))
        $icon.Write([byte]($n % 256))
        $icon.Write([uint16]0)
        $icon.Write([uint16]1)
        $icon.Write([uint16]32)
        $icon.Write([int]$stream.Length)
        $icon.Write([int]$offset)
        $offset += $stream.Length
        ,$stream.ToArray()
        foreach ($resource in $stream,$edge,$shape,$gradient,$g,$bmp) { $resource.Dispose() }
    }
    foreach ($data in $images) { $icon.Write([byte[]]$data) }
} finally { $icon.Dispose() }
