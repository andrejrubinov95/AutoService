param(
  [string]$Server = "localhost",
  [int]$Port = 5433,
  [string]$Database = "autoservice",
  [string]$User = "postgres"
)

$ErrorActionPreference = 'Stop'
if (-not $env:PGPASSWORD) {
  Write-Warning "Set PGPASSWORD environment variable before running."
}

# Paths
$root   = Get-Location
$seedDir = Join-Path $root 'AutoService.Sql\seed'
$pre    = Join-Path $seedDir '00_preflight.sql'
$smoke  = Join-Path $seedDir '01_smoke_dryrun.sql'

if (-not (Test-Path $pre))   { throw "Not found: $pre" }
if (-not (Test-Path $smoke)) { throw "Not found: $smoke" }

Write-Host "[i] Running preflight..." -ForegroundColor Cyan
& psql -h $Server -p $Port -U $User -d $Database -X -v ON_ERROR_STOP=1 -f $pre
if ($LASTEXITCODE -ne 0) { throw "Preflight failed." }

Write-Host "[i] Running smoke dry-run..." -ForegroundColor Cyan
& psql -h $Server -p $Port -U $User -d $Database -X -v ON_ERROR_STOP=1 -f $smoke
if ($LASTEXITCODE -ne 0) { throw "Smoke dry-run failed." }

Write-Host "[OK] Preflight + smoke passed. Ready for full seed." -ForegroundColor Green
