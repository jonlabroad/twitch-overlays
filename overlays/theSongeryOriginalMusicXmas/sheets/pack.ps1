<#
.SYNOPSIS
  Packs renders\export into the spritesheets the React overlay loads:
    ui\public\images\originalMusicRavenXmas\TheSongeryOriginalMusicXmas-{n}.json + .webp
  (replacing the old ones). Installs this folder's node_modules on first run. See README.md.
#>
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    if (-not (Test-Path (Join-Path $PSScriptRoot 'node_modules'))) {
        Write-Host "Installing packer dependencies ..."
        npm ci --no-audit --no-fund
        if ($LASTEXITCODE -ne 0) { throw "npm ci failed" }
    }
    node pack.mjs @args
    exit $LASTEXITCODE
} finally {
    Pop-Location
}
