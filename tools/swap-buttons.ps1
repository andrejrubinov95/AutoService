<#
  swap-buttons.ps1 (robust ASCII)
  Safe replace of System.Windows.Forms.Button =>
    - AutoService.App.Controls.DangerButton (for "danger" texts)
    - AutoService.App.Controls.PrimaryButton (for others)

  Features:
    - Idempotent, Dry-run by default
    - Optional backups (-Backup)
    - Skips *.Designer.cs, *.g*.cs, bin/obj
    - Handles "new Button { ... }" and "new Button()"
#>

[CmdletBinding()]
param(
  [string]$Root = "AutoService.App",
  [switch]$Apply,
  [switch]$Backup,
  [string[]]$DangerKeywords = @("Удалить","Отмена","Отменить проведение","Delete","Cancel","Revert","Void"),
  [string]$PrimaryFqn = "AutoService.App.Controls.PrimaryButton",
  [string]$DangerFqn  = "AutoService.App.Controls.DangerButton",
  [switch]$VerboseLog
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Info($m){ Write-Host "[i] $m" -ForegroundColor Cyan }
function Warn($m){ Write-Host "[!] $m" -ForegroundColor Yellow }
function Ok($m){ Write-Host "[+] $m" -ForegroundColor Green }
function Err($m){ Write-Host "[x] $m" -ForegroundColor Red }

# Ensure controls exist
$controlsPath = Join-Path $Root "Controls"
$primaryPath  = Join-Path $controlsPath "PrimaryButton.cs"
$dangerPath   = Join-Path $controlsPath "DangerButton.cs"
if (-not (Test-Path $primaryPath) -or -not (Test-Path $dangerPath)) {
  Err ("Controls not found: {0} / {1}" -f $primaryPath, $dangerPath)
  exit 1
}

# Collect files and force array
$files = @(
  Get-ChildItem -Path $Root -Recurse -Include *.cs -File |
    Where-Object {
      $p = $_.FullName
      ($p -notlike "*\.Designer.cs") -and
      ($p -notlike "*\.g.cs") -and
      ($p -notlike "*\.g.i.cs") -and
      ($p -notlike "*\bin\*") -and
      ($p -notlike "*\obj\*") -and
      ($p -notlike "*\Controls\PrimaryButton.cs") -and
      ($p -notlike "*\Controls\DangerButton.cs") -and
      ($p -notlike "*\Controls\FormHeader.cs")
    }
)

if (-not $files -or $files.Count -eq 0) { Warn ("No .cs files found in {0}" -f $Root); exit 0 }

Info ("Files to scan: {0}" -f $files.Count)

# Regex helpers (ASCII only)
$rxButtonInit     = [regex]'new\s+(?:System\.Windows\.Forms\.)?Button\s*\{[^}]*\}'
$rxButtonCtor     = [regex]'new\s+(?:System\.Windows\.Forms\.)?Button\s*\(\s*\)'
$rxPrimaryInit    = [regex]('new\s+' + [regex]::Escape($PrimaryFqn) + '\s*\{[^}]*\}')
$rxIsPrimaryInit  = [regex]('^\s*new\s+' + [regex]::Escape($PrimaryFqn) + '\s*\{')
$rxIsDangerInit   = [regex]('^\s*new\s+' + [regex]::Escape($DangerFqn)  + '\s*\{')
$rxSkipHint       = [regex]'new\s+(MaterialSkin\.Controls\.MaterialButton|ToolStripButton|IconButton|DevExpress\.)'

function BodyHasDangerText([string]$initializer, [string[]]$dangerWords) {
  $m = [regex]::Match($initializer, 'Text\s*=\s*"([^"]+)"')
  if (-not $m.Success) { return $false }
  $text = $m.Groups[1].Value
  foreach ($w in $dangerWords) {
    if ($text -like ("*" + $w + "*")) { return $true }
  }
  return $false
}

function ToDangerInit([string]$initializer, [string]$dangerFqn) {
  [regex]::Replace($initializer, '^\s*new\s+[^\{]+\{', ('new ' + $dangerFqn + ' {'))
}

function ToPrimaryInit([string]$initializer, [string]$primaryFqn) {
  [regex]::Replace($initializer, '^\s*new\s+[^\{]+\{', ('new ' + $primaryFqn + ' {'))
}

function Process-File([IO.FileInfo]$f) {
  $orig = Get-Content $f.FullName -Raw -Encoding UTF8
  $text = $orig
  $changes = New-Object System.Collections.Generic.List[string]

  if ($rxSkipHint.IsMatch($text) -and $VerboseLog) {
    Warn (("3rd party button types in {0} - still processing WinForms Button" -f $f.Name))
  }

  # 1) Button { Text="danger" } -> Danger
  $text = $rxButtonInit.Replace($text, {
    param($m)
    $init = $m.Value
    if (BodyHasDangerText $init $DangerKeywords) {
      $new = ToDangerInit $init $DangerFqn
      if ($new -ne $init) { [void]$changes.Add(("Danger (Button->Danger) in {0}" -f $f.Name)) }
      return $new
    }
    return $init
  })

  # 2) Primary { Text="danger" } -> Danger
  $text = $rxPrimaryInit.Replace($text, {
    param($m)
    $init = $m.Value
    if (BodyHasDangerText $init $DangerKeywords) {
      $new = ToDangerInit $init $DangerFqn
      if ($new -ne $init) { [void]$changes.Add(("Danger (Primary->Danger) in {0}" -f $f.Name)) }
      return $new
    }
    return $init
  })

  # 3) Remaining Button inits -> Primary
  $text = $rxButtonInit.Replace($text, {
    param($m)
    $init = $m.Value
    if ($rxIsPrimaryInit.IsMatch($init) -or $rxIsDangerInit.IsMatch($init)) { return $init }
    $new = ToPrimaryInit $init $PrimaryFqn
    if ($new -ne $init) { [void]$changes.Add(("Primary (init) in {0}" -f $f.Name)) }
    return $new
  })

  # 4) Remaining Button() -> PrimaryButton()
  $text = $rxButtonCtor.Replace($text, {
    param($m)
    $ctor = $m.Value
    $new = ('new {0}()' -f $PrimaryFqn)
    if ($new -ne $ctor) { [void]$changes.Add(("Primary (ctor) in {0}" -f $f.Name)) }
    return $new
  })

  if ($text -ne $orig -and $Apply) {
    if ($Backup) {
      $bak = "$($f.FullName).bak"
      if (-not (Test-Path $bak)) { Set-Content -Path $bak -Value $orig -Encoding UTF8 }
    }
    Set-Content -Path $f.FullName -Value $text -Encoding UTF8
  }

  return @($changes.ToArray())
}

$total = @()
foreach ($f in $files) {
  $chs = @(Process-File $f)
  if ($chs -and $chs.Count -gt 0) {
    $total += $chs
    if ($VerboseLog) {
      foreach ($c in $chs) { Write-Host ("  - {0}" -f $c) -ForegroundColor Gray }
    }
  }
}

if (-not $total -or $total.Count -eq 0) {
  Ok "No changes needed."
} else {
  Info ("Planned changes: {0}" -f $total.Count)
  ($total | Group-Object | Sort-Object Count -Descending) | ForEach-Object {
    Write-Host ("  {0} x {1}" -f $_.Count, $_.Name) -ForegroundColor Gray
  }
  if ($Apply) {
    Ok "Changes applied."
  } else {
    Warn "Dry-run: re-run with -Apply (add -Backup for .bak files)."
  }
}
