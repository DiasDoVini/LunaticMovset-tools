# Recolours the cultist's robe with a gradient map instead of a hue shift: every robe
# shade is placed on a three-stop ramp (shadow, main, highlight) by its brightness, so a
# robe can be dark in the folds and a second colour at the edges. A sparse speckle of a
# fourth colour gives it texture (embers, stars, sparkles).
# Only pixels in the robe's blue range are touched, so the white mask and gold trim stay.
#
# Usage:
#   recolor-robe-gradient.ps1 -Source in.png -Output out.png
#       -Shadow "r,g,b" -Main "r,g,b" -Highlight "r,g,b"
#       [-Speckle "r,g,b" -SpeckleRate 37] [-Frames 16] [-Gamma "1.3"]
# Frames is how many frames are stacked in the sheet, so the speckle sits at the same
# spot in every frame instead of crawling.
param(
    [string]$Source,
    [string]$Output,
    [string]$Shadow,
    [string]$Main,
    [string]$Highlight,
    [string]$Speckle = "",
    [int]$SpeckleRate = 0,
    [int]$Frames = 1,
    [string]$Gamma = "1.3"
)

$invariant = [System.Globalization.CultureInfo]::InvariantCulture
$GammaValue = [double]::Parse($Gamma, $invariant)

Add-Type -AssemblyName System.Drawing

$RobeHueMin = 195
$RobeHueMax = 275
$RobeMinSaturation = 0.15

function Parse-Colour([string]$text) {
    $parts = $text.Split(',') | ForEach-Object { [int]$_.Trim() }
    return ,$parts
}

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

function Is-Robe($p) {
    if ($p.A -eq 0) { return $false }
    $hsv = Get-Hsv $p.R $p.G $p.B
    return ($hsv[0] -ge $RobeHueMin -and $hsv[0] -le $RobeHueMax -and $hsv[1] -ge $RobeMinSaturation)
}

function Lerp-Colour($a, $b, [double]$t) {
    return @(
        [int]($a[0] + ($b[0] - $a[0]) * $t),
        [int]($a[1] + ($b[1] - $a[1]) * $t),
        [int]($a[2] + ($b[2] - $a[2]) * $t))
}

$shadowColour = Parse-Colour $Shadow
$mainColour = Parse-Colour $Main
$highlightColour = Parse-Colour $Highlight
$speckleColour = if ($Speckle -ne "") { Parse-Colour $Speckle } else { $null }

$image = [System.Drawing.Bitmap]::FromFile($Source)
$frameHeight = [int]($image.Height / [Math]::Max(1, $Frames))

# First pass: the darkest and brightest robe shades, so the ramp spans the whole robe.
$low = 1.0; $high = 0.0
for ($y = 0; $y -lt $image.Height; $y++) {
    for ($x = 0; $x -lt $image.Width; $x++) {
        $p = $image.GetPixel($x, $y)
        if (Is-Robe $p) {
            $v = (Get-Hsv $p.R $p.G $p.B)[2]
            if ($v -lt $low) { $low = $v }
            if ($v -gt $high) { $high = $v }
        }
    }
}
$span = [Math]::Max(0.01, $high - $low)

$result = New-Object System.Drawing.Bitmap $image.Width, $image.Height, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)

for ($y = 0; $y -lt $image.Height; $y++) {
    for ($x = 0; $x -lt $image.Width; $x++) {
        $p = $image.GetPixel($x, $y)

        if (-not (Is-Robe $p)) {
            $result.SetPixel($x, $y, $p)
            continue
        }

        $v = (Get-Hsv $p.R $p.G $p.B)[2]
        $t = [Math]::Pow(($v - $low) / $span, $GammaValue)

        if ($t -lt 0.5) {
            $rgb = Lerp-Colour $shadowColour $mainColour ($t * 2.0)
        } else {
            $rgb = Lerp-Colour $mainColour $highlightColour (($t - 0.5) * 2.0)
        }

        # A fixed scatter of bright specks on the lit parts of the robe, the same in
        # every frame.
        if ($speckleColour -ne $null -and $SpeckleRate -gt 0 -and $t -gt 0.25) {
            $hash = (([long]$x * 73856093) -bxor ([long]($y % $frameHeight) * 19349663)) -band 0x7fffffff
            if (($hash % $SpeckleRate) -eq 0) { $rgb = $speckleColour }
        }

        $result.SetPixel($x, $y, [System.Drawing.Color]::FromArgb($p.A, $rgb[0], $rgb[1], $rgb[2]))
    }
}

$image.Dispose()
$result.Save($Output, [System.Drawing.Imaging.ImageFormat]::Png)
$result.Dispose()
Write-Output "Saved: $Output"
