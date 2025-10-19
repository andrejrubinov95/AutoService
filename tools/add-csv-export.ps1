<#
  add-csv-export.ps1
  Adds CSV export button(s) into existing forms and wires to CsvExporter.Export.
  Dry-run by default. Use -Apply to write files, -Backup to create .bak.

  Targets:
    Forms/WorkOrders/WoListControl.cs           -> _btnExport + Export(_grid,"workorders.csv")
    Forms/Inventory/StockViewControl.cs         -> _btnExportStock/_btnExportAlerts + Export(_gridStock/_gridAlerts)
    Forms/Purchase/PoListControl.cs             -> _btnExport + Export(_grid,"purchase_orders.csv")
    Forms/Sales/CustomerInvoiceListControl.cs   -> _btnExport + Export(_grid,"customer_invoices.csv")
    Forms/Reports/ReportHostForm.cs             -> only ensure using AutoService.App.Utils;
#>

[CmdletBinding()]
param(
  [string]$Root = "AutoService.App",
  [switch]$Apply,
  [switch]$Backup,
  [switch]$VerboseLog
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Info($m){ Write-Host "[i] $m" -ForegroundColor Cyan }
function Warn($m){ Write-Host "[!] $m" -ForegroundColor Yellow }
function Ok($m){ Write-Host "[+] $m" -ForegroundColor Green }

function Read-TextUtf8([string]$path) {
  return Get-Content -LiteralPath $path -Raw -Encoding UTF8
}
function Write-TextUtf8([string]$path, [string]$text, [switch]$Backup) {
  if ($Backup) {
    $bak = "$path.bak"
    if (-not (Test-Path -LiteralPath $bak)) {
      Set-Content -LiteralPath $bak -Value (Read-TextUtf8 $path) -Encoding UTF8
    }
  }
  Set-Content -LiteralPath $path -Value $text -Encoding UTF8
}

# ---- small string helpers ----
function Insert-After([string]$text, [string]$anchor, [string]$insert) {
  $i = $text.IndexOf($anchor, [StringComparison]::Ordinal)
  if ($i -lt 0) { return $text }
  $pos = $i + $anchor.Length
  return $text.Substring(0,$pos) + $insert + $text.Substring($pos)
}
function Ensure-Line([string]$text, [string]$needle, [string]$after) {
  if ($text -like "*$needle*") { return $text }
  return Insert-After $text $after "$needle`r`n"
}

# ---- ensure using AutoService.App.Utils; ----
function Ensure-UsingUtils([string]$text) {
  $rxHas = [System.Text.RegularExpressions.Regex]::new('(?m)^\s*using\s+AutoService\.App\.Utils\s*;\s*$')
  if ($rxHas.IsMatch($text)) { return $text }

  $rxUsings = [System.Text.RegularExpressions.Regex]::new('(?m)^(?:using\s+[^\r\n;]+;\s*\r?\n)+')
  $m = $rxUsings.Match($text)
  if ($m.Success) {
    $insert = $m.Value + "using AutoService.App.Utils;" + [Environment]::NewLine
    return $rxUsings.Replace($text, { param($mm) $insert }, 1)
  } else {
    return "using AutoService.App.Utils;" + [Environment]::NewLine + $text
  }
}

# ---- per-file patchers ----
function Patch-WoList([string]$text) {
  $text = Ensure-UsingUtils $text

  if ($text -notlike "*_btnExport*") {
    $anchor = '_btnRefresh'
    if ($text -like "*$anchor*") {
      $line = "        private readonly Button _btnExport = new() { Text = ""Экспорт CSV"", Width = 120 };"
      $text = Insert-After $text $anchor ($([Environment]::NewLine) + $line)
      if ($VerboseLog) { Info "WoListControl: added field _btnExport" }
    }
  }
  if ($text -notlike "*.Controls.Add(_btnExport);*") {
    $text = Ensure-Line $text "            row.Controls.Add(_btnExport);" "            row.Controls.Add(_btnRefresh);"
    if ($VerboseLog) { Info "WoListControl: added button to top row" }
  }
  if ($text -notlike "*_btnExport.Click*CsvExporter.Export*") {
    $text = Ensure-Line $text "            _btnExport.Click += (_, __) => CsvExporter.Export(_grid, ""workorders.csv"", FindForm());" "            _btnRefresh.Click +="
    if ($VerboseLog) { Info "WoListControl: wired click handler" }
  }
  return $text
}

function Patch-PoList([string]$text) {
  $text = Ensure-UsingUtils $text
  if ($text -notlike "*_btnExport*") {
    $anchor = '_btnPay'
    if ($text -notlike "*$anchor*") { $anchor = '_btnReceive' }
    if ($text -like "*$anchor*") {
      $line = "        private readonly Button _btnExport = new() { Text = ""Экспорт CSV"", Width = 120 };"
      $text = Insert-After $text $anchor ($([Environment]::NewLine) + $line)
      if ($VerboseLog) { Info "PoListControl: added field _btnExport" }
    }
  }
  if ($text -notlike "*.Controls.Add(_btnExport);*") {
    $text = Ensure-Line $text "            row.Controls.Add(_btnExport);" "            row.Controls.Add(_btnRefresh);"
    if ($VerboseLog) { Info "PoListControl: added button to top row" }
  }
  if ($text -notlike "*_btnExport.Click*CsvExporter.Export*") {
    $text = Ensure-Line $text "            _btnExport.Click += (_, __) => CsvExporter.Export(_grid, ""purchase_orders.csv"", FindForm());" "            _btnRefresh.Click +="
    if ($VerboseLog) { Info "PoListControl: wired click" }
  }
  return $text
}

function Patch-InvStock([string]$text) {
  $text = Ensure-UsingUtils $text

  if ($text -notlike "*_btnExportStock*") {
    $ins = @"
        private readonly Button _btnExportStock = new() { Text = "Экспорт CSV", Width = 120 };
"@
    $text = Insert-After $text "private readonly Button _btnSnapshot = new()" ($([Environment]::NewLine) + $ins)
    if ($VerboseLog) { Info "StockView: added _btnExportStock field" }
  }
  if ($text -notlike "*_btnExportAlerts*") {
    $ins = @"
        private readonly Button _btnExportAlerts = new() { Text = "Экспорт CSV", Width = 120 };
"@
    $text = Insert-After $text "private readonly Button _btnSnapshotA = new()" ($([Environment]::NewLine) + $ins)
    if ($VerboseLog) { Info "StockView: added _btnExportAlerts field" }
  }
  if ($text -notlike "*fl.Controls.Add(_btnExportStock);*") {
    $text = Ensure-Line $text "            fl.Controls.Add(_btnExportStock);" "            fl.Controls.Add(_btnRefresh);"
    if ($VerboseLog) { Info "StockView: add _btnExportStock to fl" }
  }
  if ($text -notlike "*fla.Controls.Add(_btnExportAlerts);*") {
    $text = Ensure-Line $text "            fla.Controls.Add(_btnExportAlerts);" "            fla.Controls.Add(_btnRefreshA);"
    if ($VerboseLog) { Info "StockView: add _btnExportAlerts to fla" }
  }
  if ($text -notlike "*_btnExportStock.Click*CsvExporter.Export*") {
    $text = Ensure-Line $text "            _btnExportStock.Click += (_, __) => CsvExporter.Export(_gridStock, ""stock.csv"", FindForm());" "            _btnRefresh.Click +="
    if ($VerboseLog) { Info "StockView: wire _btnExportStock" }
  }
  if ($text -notlike "*_btnExportAlerts.Click*CsvExporter.Export*") {
    $text = Ensure-Line $text "            _btnExportAlerts.Click += (_, __) => CsvExporter.Export(_gridAlerts, ""minstock_alerts.csv"", FindForm());" "            _btnRefreshA.Click +="
    if ($VerboseLog) { Info "StockView: wire _btnExportAlerts" }
  }
  return $text
}

function Patch-InvStock-EnableButtons([string]$text) {
  if ($text -like "*_btnSnapshot.Enabled = CanSnapshot;*") {
    if ($text -notlike "*_btnExportStock.Enabled*") {
      $text = Insert-After $text "_btnSnapshot.Enabled = CanSnapshot;" ($([Environment]::NewLine) + "            _btnExportStock.Enabled = true;")
    }
    if ($text -notlike "*_btnExportAlerts.Enabled*") {
      $text = Insert-After $text "_btnSnapshotA.Enabled = CanSnapshot;" ($([Environment]::NewLine) + "            _btnExportAlerts.Enabled = true;")
    }
  }
  return $text
}

function Patch-CiList([string]$text) {
  $text = Ensure-UsingUtils $text
  if ($text -notlike "*_btnExport*") {
    $anchor = '_btnRefresh'
    if ($text -like "*$anchor*") {
      $line = "        private readonly Button _btnExport = new() { Text = ""Экспорт CSV"", Width = 120 };"
      $text = Insert-After $text $anchor ($([Environment]::NewLine) + $line)
      if ($VerboseLog) { Info "CustomerInvoiceList: added field _btnExport" }
    }
  }
  if ($text -notlike "*.Controls.Add(_btnExport);*") {
    $text = Ensure-Line $text "            row.Controls.Add(_btnExport);" "            row.Controls.Add(_btnRefresh);"
    if ($VerboseLog) { Info "CustomerInvoiceList: add button" }
  }
  if ($text -notlike "*_btnExport.Click*CsvExporter.Export*") {
    $text = Ensure-Line $text "            _btnExport.Click += (_, __) => CsvExporter.Export(_grid, ""customer_invoices.csv"", FindForm());" "            _btnRefresh.Click +="
    if ($VerboseLog) { Info "CustomerInvoiceList: wire click" }
  }
  return $text
}

function Patch-Reports([string]$text) {
  return Ensure-UsingUtils $text
}

# ---- run on targets ----
$targets = @(
  @{ Path = Join-Path $Root "Forms/WorkOrders/WoListControl.cs";        Patch = ${function:Patch-WoList} },
  @{ Path = Join-Path $Root "Forms/Inventory/StockViewControl.cs";      Patch = ${function:Patch-InvStock} },
  @{ Path = Join-Path $Root "Forms/Purchase/PoListControl.cs";          Patch = ${function:Patch-PoList} },
  @{ Path = Join-Path $Root "Forms/Sales/CustomerInvoiceListControl.cs";Patch = ${function:Patch-CiList} },
  @{ Path = Join-Path $Root "Forms/Reports/ReportHostForm.cs";          Patch = ${function:Patch-Reports} }
)

$changed = 0
foreach ($t in $targets) {
  $p = $t.Path
  if (-not (Test-Path -LiteralPath $p)) { Warn "Skip (not found): $p"; continue }

  $orig = Read-TextUtf8 $p
  $text = & $t.Patch $orig
  if ($p -like "*StockViewControl.cs") { $text = Patch-InvStock-EnableButtons $text }

  if ($text -ne $orig) {
    $changed++
    if ($Apply) {
      Write-TextUtf8 -path $p -text $text -Backup:$Backup
      if ($VerboseLog) { Info ("Patched: {0}" -f $p) }
    } else {
      Info ("Will patch: {0}" -f $p)
    }
  } else {
    if ($VerboseLog) { Ok ("No-op: {0}" -f $p) }
  }
}

if ($changed -eq 0) {
  Ok "No changes needed."
} else {
  if ($Apply) { Ok ("Changes applied to {0} file(s)." -f $changed) }
  else { Warn ("Dry-run: re-run with -Apply (add -Backup for .bak files).") }
}
