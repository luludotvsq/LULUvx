$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

$srcPath = "D:\iCloudDrive\IMG_3288.jpg"
$assetsDir = "D:\LULUvx\OpenUtau-source\OpenUtau\Assets"
$iconPng = Join-Path $assetsDir "LULUvx.png"
$iconIco = Join-Path $assetsDir "luluvx.ico"
$icnsPath = Join-Path $assetsDir "LULUvx.icns"
$desktopPath = Join-Path $assetsDir "LULUvx.desktop"

function Get-PngBytes([System.Drawing.Bitmap]$bitmap) {
    $stream = [System.IO.MemoryStream]::new()
    try {
        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        return $stream.ToArray()
    } finally {
        $stream.Dispose()
    }
}

function Write-MultiSizeIcon([string]$path, [System.Collections.IList]$sizes, [System.Collections.IList]$frames) {
    $stream = [System.IO.File]::Open($path, [System.IO.FileMode]::Create)
    $writer = [System.IO.BinaryWriter]::new($stream)
    try {
        $writer.Write([UInt16]0)
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]$sizes.Count)

        $offset = 6 + (16 * $sizes.Count)
        for ($i = 0; $i -lt $sizes.Count; $i++) {
            $size = [int]$sizes[$i]
            $data = [byte[]]$frames[$i]

            $writer.Write([byte]($(if ($size -ge 256) { 0 } else { $size })))
            $writer.Write([byte]($(if ($size -ge 256) { 0 } else { $size })))
            $writer.Write([byte]0)
            $writer.Write([byte]0)
            $writer.Write([UInt16]1)
            $writer.Write([UInt16]32)
            $writer.Write([UInt32]$data.Length)
            $writer.Write([UInt32]$offset)
            $offset += $data.Length
        }

        for ($i = 0; $i -lt $frames.Count; $i++) {
            $writer.Write([byte[]]$frames[$i])
        }
    } finally {
        $writer.Dispose()
        $stream.Dispose()
    }
}

function Get-IconCropRectangle([System.Drawing.Image]$image) {
    $square = [Math]::Min($image.Width, $image.Height)
    $cropSize = [int][Math]::Round($square * 0.74)
    if ($cropSize -le 0) {
        $cropSize = $square
    }
    # Tighten the crop around the face so the portrait stays readable at small shell sizes.
    $x = [int][Math]::Round(($image.Width - $cropSize) * 0.38)
    $y = [int][Math]::Round(($image.Height - $cropSize) * 0.12)
    $x = [Math]::Max(0, [Math]::Min($x, $image.Width - $cropSize))
    $y = [Math]::Max(0, [Math]::Min($y, $image.Height - $cropSize))
    return [System.Drawing.Rectangle]::new($x, $y, $cropSize, $cropSize)
}

$img = [System.Drawing.Image]::FromFile($srcPath)
try {
    $icon = [System.Drawing.Bitmap]::new(512, 512)
    $graphics = [System.Drawing.Graphics]::FromImage($icon)
    try {
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.Clear([System.Drawing.Color]::Transparent)
        $crop = Get-IconCropRectangle $img
        $graphics.DrawImage($img, [System.Drawing.Rectangle]::new(0, 0, 512, 512), $crop, [System.Drawing.GraphicsUnit]::Pixel)
        $icon.Save($iconPng, [System.Drawing.Imaging.ImageFormat]::Png)
        $iconSizes = @(16, 20, 24, 32, 40, 48, 64, 96, 128, 192, 256)
        $iconFrames = [System.Collections.Generic.List[byte[]]]::new()
        foreach ($iconSize in $iconSizes) {
            $frame = [System.Drawing.Bitmap]::new($icon, $iconSize, $iconSize)
            try {
                $iconFrames.Add((Get-PngBytes $frame))
            } finally {
                $frame.Dispose()
            }
        }
        Write-MultiSizeIcon -path $iconIco -sizes $iconSizes -frames $iconFrames
    } finally {
        $graphics.Dispose()
        $icon.Dispose()
    }

    if (Get-Command magick -ErrorAction SilentlyContinue) {
        & magick $iconPng $icnsPath
    }
    Set-Content -Path $desktopPath -Encoding UTF8 -Value @(
        "[Desktop Entry]",
        "",
        "Type=Application",
        "Name=LULUvx",
        "Comment=Singing voice editor",
        "Icon=LULUvx",
        "Categories=AudioVideo;Audio;Midi"
    )
} finally {
    $img.Dispose()
}

Write-Output "Generated LULUvx assets in $assetsDir"
