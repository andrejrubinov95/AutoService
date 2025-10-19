# tools\check-db.ps1
[CmdletBinding()]
param(
  [string]$Server   = "localhost",
  [int]   $Port     = 5433,
  [string]$Database = "autoservice",   # <— было: Db
  [string]$User     = "postgres",
  [string]$Password = "123",
  [switch]$VerboseLog
)

$ErrorActionPreference = "Stop"

function Info($m){ Write-Host "[i] $m" -ForegroundColor Cyan }
function Ok($m){ Write-Host "[+] $m" -ForegroundColor Green }
function Err($m){ Write-Host "[x] $m" -ForegroundColor Red }

function Invoke-PSQL([string]$Sql) {
  $psql = (Get-Command psql -ErrorAction Stop).Source
  $old = $env:PGPASSWORD
  $env:PGPASSWORD = $Password
  try {
    & $psql "--host=$Server" "--port=$Port" "--username=$User" "--dbname=$Database" `
      "-v" "ON_ERROR_STOP=1" "-Atc" $Sql
  } finally { $env:PGPASSWORD = $old }
}

function Test-Exists([string]$Sql, [string]$What) {
  $r = Invoke-PSQL $Sql
  if ($r -eq '1') { Ok $What } else { Err $What }
}

# ---- Ping (устойчиво к PS5: без "||", используем concat) ----
$ping = Invoke-PSQL @'
select concat(current_user,'@',inet_server_addr()::text,':',inet_server_port()::text,'/',current_database());
'@
Info "Connected as $ping"

# ---- Schemas ----
foreach($s in 'ref','doc','inv','rpt','audit'){
  Test-Exists "select case when exists (select 1 from pg_namespace where nspname='$s') then 1 else 0 end" "schema $s"
}

# ---- Key tables ----
foreach($t in @(
  'ref.TaxRate','ref.ServiceOperation','ref.PaymentMethod','ref.Warehouse','ref.Part',
  'doc.WorkOrder','inv.StockBalance'
)){
  Test-Exists "select case when to_regclass('$t') is not null then 1 else 0 end" "table $t"
}

# ---- Views ----
foreach($v in @(
  'rpt.vw_WO_Summary','rpt.vw_InventoryOnDate','rpt.vw_Sales','rpt.vw_Purchases','rpt.vw_AR_Aging','rpt.vw_AP_Aging'
)){
  Test-Exists "select case when to_regclass('$v') is not null then 1 else 0 end" "view $v"
}

# ---- Functions (exact signatures) ----
$funcs = @(
  'ref.price_get(uuid, text, date)',
  'ref.tax_calc(uuid, numeric)',
  'inv.inv_inventory_snapshot(timestamptz)',
  'doc.svc_conduct_workorder(uuid)',
  'doc.svc_cancel_workorder(uuid)',
  'doc.ap_apply_payment(uuid)',
  'doc.ar_apply_payment(uuid)',
  'ref.io_import_pricelist(bytea)'
)
foreach($f in $funcs){
  Test-Exists "select case when exists (
     select 1 from pg_proc p join pg_namespace n on n.oid=p.pronamespace
     where (n.nspname||'.'||p.proname||'('||pg_get_function_identity_arguments(p.oid)||')') = '$f'
  ) then 1 else 0 end" "function $f"
}
