Add-Type -AssemblyName System.Drawing
$stream=[IO.File]::Create((Join-Path $PSScriptRoot 'Vela.ico'))
$b=[IO.BinaryWriter]::new($stream)
$sizes=@(16,24,32,48,64,128,256)
$b.Write([uint16]0); $b.Write([uint16]1); $b.Write([uint16]$sizes.Length)
$offset=6+16*$sizes.Length
$data=[System.Collections.ArrayList]::new()
foreach ($size in $sizes) {
 $img=[Drawing.Bitmap]::new($size,$size)
 $g=[Drawing.Graphics]::FromImage($img)
 $g.SmoothingMode='AntiAlias'
 $g.ScaleTransform($size/100.0,$size/100.0)
 $g.FillEllipse([Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#191919')),1,1,98,98)
 function Draw-Sail([string]$color,[int[]]$xy) {
    $pts=for($i=0;$i -lt $xy.Length;$i+=2) { [Drawing.Point]::new($xy[$i],$xy[$i+1]) }
    $brush=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($color))
    $g.FillPolygon($brush,[Drawing.Point[]]$pts)
    $brush.Dispose()
 }
 Draw-Sail '#DADADA' @(20,65,56,13,48,65)
 Draw-Sail '#FFFFFF' @(55,65,60,30,81,65)
 Draw-Sail '#A4A4A4' @(17,71,81,71,68,81,31,81)
 $g.Dispose()
 $buf=[IO.MemoryStream]::new(); $img.Save($buf,[Drawing.Imaging.ImageFormat]::Png); $img.Dispose()
 [void]$data.Add($buf.ToArray())
 $b.Write([byte]($size%256)); $b.Write([byte]($size%256)); $b.Write([uint16]0); $b.Write([uint16]1); $b.Write([uint16]32)
 $b.Write([int]$buf.Length); $b.Write([int]$offset); $offset+=$buf.Length
 $buf.Dispose()
}
foreach($entry in $data) { $b.Write([byte[]]$entry) }
$b.Dispose()
