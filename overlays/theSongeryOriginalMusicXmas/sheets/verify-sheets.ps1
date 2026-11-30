<#
.SYNOPSIS
  Checks the sheets in ui\public\images\originalMusicRavenXmas\ against renders\export (every
  frame present once, pixels within a few levels). Writes renders\sheets\compare.png and
  verify-report.txt. Uses davinci\.venv. Optional args: other sheet folders to check instead.
#>
$ErrorActionPreference = 'Stop'
$davinci = Join-Path $PSScriptRoot '..\davinci'
$py = Join-Path $davinci '.venv\Scripts\python.exe'
if (-not (Test-Path $py)) {
    Write-Host "Creating davinci\.venv ..."
    python -m venv (Join-Path $davinci '.venv')
    & $py -m pip install -q -r (Join-Path $davinci 'requirements.txt')
}
& $py -I (Join-Path $PSScriptRoot 'verify_sheets.py') @args
exit $LASTEXITCODE
