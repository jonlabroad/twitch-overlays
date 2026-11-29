<#
.SYNOPSIS
  Builds renders\hat-check\hat-check-sheet.png from the frames "TheSongery Xmas > 4 Hat Check"
  rendered in Resolve (each next to the same St Paddy's frame) and opens it.
.PARAMETER NoOpen
  Don't open the sheet afterwards.
#>
param([switch]$NoOpen)
$ErrorActionPreference = 'Stop'
$venv = Join-Path $PSScriptRoot '.venv'
$py = Join-Path $venv 'Scripts\python.exe'
if (-not (Test-Path $py)) {
    Write-Host "Creating $venv ..."
    python -m venv $venv
    & $py -m pip install -q -r (Join-Path $PSScriptRoot 'requirements.txt')
}
& $py -I (Join-Path $PSScriptRoot 'tools\hat_check.py')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
if (-not $NoOpen) { Invoke-Item (Join-Path $PSScriptRoot '..\renders\hat-check\hat-check-sheet.png') }
