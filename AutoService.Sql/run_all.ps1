param(
  [string]$Host = "localhost",
  [int]   $Port = 5432,
  [string]$Db   = "autoservice",
  [string]$User = "postgres"
)

$ErrorActionPreference = "Stop"
$files = @(
  "00_schemas.sql",
  "01_tables.sql",
  "02_constraints_indexes.sql",
  "03_roles_grants.sql",
  "04_functions_procedures.sql",
  "05_views.sql",
  "06_seed_minimal.sql",
  "07_demo_users.sql"
)

foreach($f in $files){
  Write-Host ">> $f"
  psql "host=$Host port=$Port dbname=$Db user=$User" -v ON_ERROR_STOP=1 -f $PSScriptRoot\$f
}

Write-Host "All done."
