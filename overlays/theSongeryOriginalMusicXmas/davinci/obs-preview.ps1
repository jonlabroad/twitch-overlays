<#
.SYNOPSIS
  Transparent WebM previews for an OBS Media Source (VP9 with alpha: the format OBS reliably keeps
  transparency for; its decoder drops the alpha of the 12-bit ProRes .mov files).

  renders\preview\snow-only-alpha.webm   Unity Back + Front only (no logo), 1280x456, frames 0..947
  renders\preview\overlay-alpha.webm     the full Resolve render (renders\export, 1080x385)  [-Full]

  In OBS: Media Source -> the .webm, UNTICK "Use hardware decoding when available", tick Loop.
  This is only a look-preview; the overlay itself ships as the PNG sequence in renders\export.
.PARAMETER Full
  Also build the full-overlay preview from the Resolve render.
#>
param([switch]$Full)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$r = Join-Path $root 'renders'
$out = Join-Path $r 'preview'
New-Item -ItemType Directory -Force $out | Out-Null
$ffmpeg = (Get-Command ffmpeg -ErrorAction SilentlyContinue).Source
if (-not $ffmpeg) { $ffmpeg = 'C:\Programs\bin\ffmpeg.exe' }
if (-not (Test-Path $ffmpeg)) { throw "ffmpeg not found (put it on PATH)" }
$vp9 = @('-c:v', 'libvpx-vp9', '-pix_fmt', 'yuva420p', '-auto-alt-ref', '0', '-b:v', '0', '-crf', '24', '-row-mt', '1')

& $ffmpeg -v error -y -framerate 60 -i "$r\Back\Xmas_Back_%04d.png" -framerate 60 -i "$r\Front\Xmas_Front_%04d.png" `
    -filter_complex "[0:v]format=rgba[b];[1:v]format=rgba[f];[b][f]overlay=format=auto,format=yuva420p" `
    -frames:v 948 @vp9 "$out\snow-only-alpha.webm"
if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed (snow-only)" }
Write-Host "wrote $out\snow-only-alpha.webm"

if ($Full) {
    & $ffmpeg -v error -y -framerate 60 -i "$r\export\TheSongeryOriginalMusicXmas%04d.png" -frames:v 948 @vp9 "$out\overlay-alpha.webm"
    if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed (overlay)" }
    Write-Host "wrote $out\overlay-alpha.webm"
}
