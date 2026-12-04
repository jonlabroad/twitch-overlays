<#
.SYNOPSIS
  Headless render of the overlay layers (PNG sequences + ProRes 4444 + preview mp4).
  Close the Unity editor on this project first (Unity can't open a project twice).

.EXAMPLE
  ./render.ps1                          # all frames, layers with render=true, movies + preview
  ./render.ps1 -Start 700 -End 760      # a range (pre-rolls from 0, so frames match a full render)
  ./render.ps1 -Layers Back,Front,Debug -NoMovie
  ./render.ps1 -Build                   # (re)run project setup + scene builder first
  ./render.ps1 -Build -ResetExample     # ...and recreate the example snow
  ./render.ps1 -Bake -NoRender          # re-bake the snow letter maps from the base frames, nothing else
  ./render.ps1 -Build -ResetSnow        # reset the snow caps + SnowLook tuning to the code defaults
  ./render.ps1 -Build -ResetCanes       # reset the candy canes (layout, timing, look, puffs) to the code defaults
  ./render.ps1 -Build -ResetGifts       # reset the gifts (layout, timing, look, puffs) to the code defaults
#>
param(
    [int]$Start = -1,
    [int]$End = -1,
    [string[]]$Layers = @(),
    [switch]$NoMovie,
    [switch]$NoComposite,
    [switch]$Build,
    [switch]$ResetExample,
    [switch]$ResetSnow,
    [switch]$ResetCanes,
    [switch]$ResetGifts,
    [switch]$Bake,
    [switch]$NoRender,
    [string]$Scene = "Assets/Xmas/Scenes/Xmas.unity",
    [string]$Unity = ""
)
$ErrorActionPreference = "Stop"
$project = $PSScriptRoot

if (-not $Unity) {
    $version = (Select-String -Path "$project/ProjectSettings/ProjectVersion.txt" -Pattern 'm_EditorVersion: (.+)').Matches[0].Groups[1].Value.Trim()
    $Unity = "C:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe"
}
if (-not (Test-Path $Unity)) { throw "Unity not found at $Unity (pass -Unity <path>)" }
New-Item -ItemType Directory -Force "$project/Logs" | Out-Null

function Invoke-Unity([string[]]$UnityArgs, [string]$LogName) {
    $log = "$project/Logs/$LogName"
    $all = @("-batchmode", "-projectPath", "`"$project`"", "-logFile", "`"$log`"") + $UnityArgs
    Write-Host "Unity $($UnityArgs -join ' ')"
    $p = Start-Process -FilePath $Unity -ArgumentList $all -Wait -PassThru -NoNewWindow
    # Print our summary blocks ([OverlayKit]/[Xmas] line + its indented lines) and any errors.
    $inBlock = $false
    foreach ($line in Get-Content $log) {
        if ($line -match '^\[(OverlayKit|Xmas)\]') { $inBlock = $true; $line; continue }
        if ($inBlock -and $line -match '^  \S') { $line; continue }
        $inBlock = $false
        if ($line -match 'error CS|Exception:') { $line }
    }
    if ($p.ExitCode -ne 0) { throw "Unity exited with $($p.ExitCode). Full log: $log" }
}

if ($Bake) {
    Invoke-Unity @("-executeMethod", "TheSongery.Xmas.Editor.XmasSnowBake.BakeCli") "bake.log"
}

if ($Build) {
    $buildArgs = @("-executeMethod", "TheSongery.Xmas.Editor.XmasSceneBuilder.BuildCli")
    if ($ResetExample) { $buildArgs += "-resetExample" }
    if ($ResetSnow) { $buildArgs += "-resetSnow" }
    if ($ResetCanes) { $buildArgs += "-resetCanes" }
    if ($ResetGifts) { $buildArgs += "-resetGifts" }
    Invoke-Unity $buildArgs "build.log"
}

if ($NoRender) { return }

$renderArgs = @("-executeMethod", "TheSongery.OverlayKit.Editor.OverlayCli.RenderAll", "-overlayScene", $Scene)
if ($Start -ge 0) { $renderArgs += @("-overlayStart", $Start) }
if ($End -ge 0) { $renderArgs += @("-overlayEnd", $End) }
if ($Layers.Count -gt 0) { $renderArgs += @("-overlayLayers", ($Layers -join ",")) }
if ($NoMovie) { $renderArgs += "-overlayNoMovie" }
if ($NoComposite) { $renderArgs += "-overlayNoComposite" }
Invoke-Unity $renderArgs "render.log"
