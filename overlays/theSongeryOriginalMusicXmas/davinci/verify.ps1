<#
.SYNOPSIS
  Verifies the Resolve render (renders\export, renders\export-native) against the source layers.
  Creates davinci\.venv (numpy + pillow) on first run. Extra args go to verify.py (e.g. -- --every 5).
#>
$ErrorActionPreference = 'Stop'
$venv = Join-Path $PSScriptRoot '.venv'
$py = Join-Path $venv 'Scripts\python.exe'
if (-not (Test-Path $py)) {
    Write-Host "Creating $venv ..."
    python -m venv $venv
    & $py -m pip install -q -r (Join-Path $PSScriptRoot 'requirements.txt')
}
& $py -I (Join-Path $PSScriptRoot 'verify.py') @args
exit $LASTEXITCODE
