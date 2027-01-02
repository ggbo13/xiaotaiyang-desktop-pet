param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
& (Join-Path $root 'frog.ps1') -LoadOnly

# 每个尺寸都从小蛙本体的矢量图重新绘制，保留透明轮廓和荷叶帽。
$sizes=16,20,24,32,40,48,64,96,128,256
$frames=foreach($size in $sizes){
    $visual=[Windows.Media.DrawingVisual]::new()
    $drawing=$visual.RenderOpen()
    try {
        [SunFrog.Art]::Frog($drawing,[Windows.Point]::new(($size*.522),($size*.508)),($size*.99),0,0,0,$false,$false)
    } finally {$drawing.Close()}
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream=[IO.MemoryStream]::new()
    try {
        $encoder.Save($stream)
        [pscustomobject]@{Size=$size;Bytes=$stream.ToArray()}
    } finally {$stream.Dispose()}
}
$writer=[IO.BinaryWriter]::new([IO.File]::Open($Destination,[IO.FileMode]::CreateNew))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$frames.Count)
    $offset=6+16*$frames.Count
    foreach($frame in $frames){
        $writer.Write([byte]($frame.Size % 256))
        $writer.Write([byte]($frame.Size % 256))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frame.Bytes.Length)
        $writer.Write([uint32]$offset)
        $offset+=$frame.Bytes.Length
    }
    foreach($frame in $frames){$writer.Write([byte[]]$frame.Bytes)}
} finally {$writer.Dispose()}
