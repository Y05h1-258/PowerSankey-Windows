Add-Type -AssemblyName System.Drawing
$pic=[Drawing.Bitmap]::new(768,768)
$g=[Drawing.Graphics]::FromImage($pic)
$g.SmoothingMode='AntiAlias'
$g.ScaleTransform(6,6)
$rect=[Drawing.RectangleF]::new(0,0,128,128)
$path=[Drawing.Drawing2D.GraphicsPath]::new()
$path.AddArc(2,2,56,56,180,90)
$path.AddArc(70,2,56,56,270,90)
$path.AddArc(70,70,56,56,0,90)
$path.AddArc(2,70,56,56,90,90)
$path.CloseFigure()
function Get-Color([string]$x){[Drawing.ColorTranslator]::FromHtml($x)}
$bg=[Drawing.Drawing2D.LinearGradientBrush]::new($rect,(Get-Color '#25C4FF'),(Get-Color '#5C30E9'),60.0)
$blend=[Drawing.Drawing2D.ColorBlend]::new(3)
$blend.Positions=[single[]](0,0.5,1)
$blend.Colors=[Drawing.Color[]]@((Get-Color '#10D9E9'),(Get-Color '#147AFE'),(Get-Color '#6028DB'))
$bg.InterpolationColors=$blend
$g.FillPath($bg,$path)
$g.DrawPath([Drawing.Pen]::new([Drawing.Color]::FromArgb(110,255,255,255),2),$path)
function Add-Band([int]$a,[int]$b,[int]$width,[string]$col) {
    $p=[Drawing.Drawing2D.GraphicsPath]::new()
    $p.AddBezier(25,$a,64,$a,63,$b,101,$b)
    $p.AddArc(101-$width/2,$b,$width,$width,-90,180)
    $p.AddBezier(101,($b+$width),63,($b+$width),64,($a+$width),25,($a+$width))
    $p.AddArc(25-$width/2,$a,$width,$width,90,180)
    $p.CloseFigure()
    $g.FillPath([Drawing.SolidBrush]::new((Get-Color $col)),$p)
}
Add-Band 38 19 21 '#FFFFFF'
Add-Band 63 58 14 '#BCFFFA'
Add-Band 81 94 10 '#98D5FF'
$g.Dispose()
$mem=[IO.MemoryStream]::new()
$bw=[IO.BinaryWriter]::new($mem)
$sizes=@(16,20,24,32,40,48,64,96,128,256)
$bw.Write([int16]0);$bw.Write([int16]1);$bw.Write([int16]$sizes.Count)
$idx=6+16*$sizes.Count
$bytes=[IO.MemoryStream]::new()
foreach ($sz in $sizes){
    $bmp=[Drawing.Bitmap]::new($sz,$sz)
    $g=[Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode='HighQualityBicubic'
    $g.PixelOffsetMode='HighQuality'
    $g.DrawImage($pic,0,0,$sz,$sz)
    $g.Dispose()
    $v=[IO.MemoryStream]::new()
    $bmp.Save($v,[Drawing.Imaging.ImageFormat]::Png)
    $bw.Write([byte]($sz%256));$bw.Write([byte]($sz%256));$bw.Write([int16]0)
    $bw.Write([int16]1);$bw.Write([int16]32)
    $bw.Write([int32]$v.Length);$bw.Write([int32]$idx)
    $idx+=$v.Length;$v.WriteTo($bytes);$v.Dispose();$bmp.Dispose()
}
$bytes.WriteTo($mem)
[IO.File]::WriteAllBytes("$PSScriptRoot\PowerSankey.ico",$mem.ToArray())
$pic.Dispose()
