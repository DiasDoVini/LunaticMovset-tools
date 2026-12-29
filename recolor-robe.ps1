# Recolours the cultist's robe for the elemental forms.
# Only pixels whose hue falls in the robe's blue range are touched, so the white mask
# and the gold trim keep their colours.
# Usage: recolor-robe.ps1 <source.png> <output.png> <hue> <saturationScale> <valueScale> [valueFloor]
# The brightness of each shade becomes valueFloor + value * valueScale.
param(
    [string]$Source,
    [string]$Output,
    [string]$HueText,
    [string]$SaturationText = "1",
    [string]$ValueText = "1",
    [string]$FloorText = "0"
)

# Numbers arrive as text and are read with a fixed culture, so a decimal comma locale
# can't turn "0.5" into 5.
$invariant = [System.Globalization.CultureInfo]::InvariantCulture
$Hue = [double]::Parse($HueText, $invariant)
$SaturationScale = [double]::Parse($SaturationText, $invariant)
$ValueScale = [double]::Parse($ValueText, $invariant)
$ValueFloor = [double]::Parse($FloorText, $invariant)

Add-Type -AssemblyName System.Drawing

$RobeHueMin = 195
$RobeHueMax = 275
$RobeMinSaturation = 0.15

function Get-Hsv([int]$r, [int]$g, [int]$b) {
    $rf = $r / 255.0; $gf = $g / 255.0; $bf = $b / 255.0
    $max = [Math]::Max($rf, [Math]::Max($gf, $bf))
    $min = [Math]::Min($rf, [Math]::Min($gf, $bf))
    $d = $max - $min
    $h = 0.0
    if ($d -gt 0) {
        if ($max -eq $rf) { $h = 60 * ((($gf - $bf) / $d) % 6) }
        elseif ($max -eq $gf) { $h = 60 * ((($bf - $rf) / $d) + 2) }
        else { $h = 60 * ((($rf - $gf) / $d) + 4) }
    }
    if ($h -lt 0) { $h += 360 }
    $s = if ($max -eq 0) { 0 } else { $d / $max }
    return @($h, $s, $max)
}

function Get-Rgb([double]$h, [double]$s, [double]$v) {
    $c = $v * $s
    $x = $c * (1 - [Math]::Abs((($h / 60) % 2) - 1))
    $m = $v - $c
    switch ([int][Math]::Floor($h / 60) % 6) {
        0 { $r = $c; $g = $x; $b = 0 }
        1 { $r = $x; $g = $c; $b = 0 }
        2 { $r = 0; $g = $c; $b = $x }
        3 { $r = 0; $g = $x; $b = $c }
        4 { $r = $x; $g = 0; $b = $c }
        default { $r = $c; $g = 0; $b = $x }
    }
    return @([int](($r + $m) * 255), [int](($g + $m) * 255), [int](($b + $m) * 255))
}

$image = [System.Drawing.Bitmap]::FromFile($Source)
$result = New-Object System.Drawing.Bitmap $image.Width, $image.Height, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)

for ($y = 0; $y -lt $image.Height; $y++) {
    for ($x = 0; $x -lt $image.Width; $x++) {
        $p = $image.GetPixel($x, $y)
        $hsv = Get-Hsv $p.R $p.G $p.B

        if ($p.A -eq 0 -or $hsv[0] -lt $RobeHueMin -or $hsv[0] -gt $RobeHueMax -or $hsv[1] -lt $RobeMinSaturation) {
            $result.SetPixel($x, $y, $p)
            continue
        }

        # Keep the robe's shading: shift the hue by the same amount for every shade.
        $shade = $hsv[0] - 220
        $h = ($Hue + $shade + 360) % 360
        # 1.0, not 1: with an integer first argument PowerShell picks the integer overload.
        $s = [Math]::Min(1.0, $hsv[1] * $SaturationScale)
        $v = [Math]::Min(1.0, $ValueFloor + $hsv[2] * $ValueScale)
        $rgb = Get-Rgb $h $s $v
        $result.SetPixel($x, $y, [System.Drawing.Color]::FromArgb($p.A, $rgb[0], $rgb[1], $rgb[2]))
    }
}

$image.Dispose()
$result.Save($Output, [System.Drawing.Imaging.ImageFormat]::Png)
$result.Dispose()
Write-Output "Saved: $Output"
