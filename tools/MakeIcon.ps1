$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework

$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\src\Keycap.xaml') -Raw
$resources = [Windows.Markup.XamlReader]::Parse($source)
$mark = $resources['AppMark'].LoadContent()
$mark.Measure([Windows.Size]::new(64,64))
$mark.Arrange([Windows.Rect]::new(0,0,64,64))
$sizes = 256,128,96,64,48,40,32,24,20,16
$images = foreach ($size in $sizes) {
    $dpi = 96 * $size / 64
    $bmp = [Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,$dpi,$dpi,[Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($mark)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $stream = [IO.MemoryStream]::new()
    $encoder.Save($stream)
    ,$stream.ToArray()
    $stream.Dispose()
}
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot '..\src\AltLang.ico')))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Length)
    $offset = 6 + 16 * $sizes.Length
    for ($i=0; $i -lt $images.Length; ++$i) {
        $side = [byte]($sizes[$i] % 256)
        $writer.Write($side)
        $writer.Write($side)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$images[$i].Length)
        $writer.Write([uint32]$offset)
        $offset += $images[$i].Length
    }
    foreach ($bytes in $images) { $writer.Write([byte[]]$bytes) }
} finally {
    $writer.Dispose()
}
