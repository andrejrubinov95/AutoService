<#
  wrap-errors.ps1
  Автоматическая обёртка async-обработчиков Click в ErrorHandler.RunUiSafe,
  и добавление using AutoService.App.Utils;
  Dry-run по умолчанию, опции -Apply и -Backup.

  Запуск:
    powershell -ExecutionPolicy Bypass -File tools\wrap-errors.ps1 -Root AutoService.App -VerboseLog
    powershell -ExecutionPolicy Bypass -File tools\wrap-errors.ps1 -Root AutoService.App -Apply -Backup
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

# Собираем файлы форм
$formsPath = Join-Path $Root "Forms"
if (-not (Test-Path $formsPath)) {
  Warn ("Not found: {0}" -f $formsPath)
  exit 0
}

$files = @(
  Get-ChildItem -Path $formsPath -Recurse -Include *.cs -File |
    Where-Object {
      $p = $_.FullName
      ($p -notlike "*\.Designer.cs") -and
      ($p -notlike "*\.g.cs") -and
      ($p -notlike "*\.g.i.cs") -and
      ($p -notlike "*\bin\*") -and
      ($p -notlike "*\obj\*")
    }
)

if (-not $files -or $files.Count -eq 0) { Warn "No .cs files found in Forms"; exit 0 }
Info ("Files to scan: {0}" -f $files.Count)

# Регексы (явные конструкторы, чтобы не получить массивы)
$RegexOptions = [System.Text.RegularExpressions.RegexOptions]
$rxHasUsingUtils = [System.Text.RegularExpressions.Regex]::new('^using\s+AutoService\.App\.Utils\s*;\s*$', $RegexOptions::Multiline)
$rxAllUsings     = [System.Text.RegularExpressions.Regex]::new('^(?:using\s+[^\r\n;]+;\s*\r?\n)+', $RegexOptions::Multiline)
$rxAsyncClick    = [System.Text.RegularExpressions.Regex]::new('\.Click\s*\+\=\s*async\s*\(([^)]*)\)\s*=>\s*\{(?<body>.*?)\}\s*;', $RegexOptions::Singleline -bor $RegexOptions::IgnoreCase)

function ContainsRunUiSafe([string]$s) { return $s -match 'ErrorHandler\s*\.\s*RunUiSafe' }
function ContainsTryCatch([string]$s)  { return ($s -match '\btry\b') -and ($s -match '\bcatch\s*\(') }

$totalChanged = 0
$changedFiles = @()

foreach ($f in $files) {
  $orig = Get-Content $f.FullName -Raw -Encoding UTF8
  $text = $orig
  $changedHere = $false

  # 1) Добавить using AutoService.App.Utils;
  if (-not $rxHasUsingUtils.IsMatch($text)) {
    $m = $rxAllUsings.Match($text)
    if ($m.Success) {
      $insert = $m.Value + "using AutoService.App.Utils;" + [Environment]::NewLine
      $text = $rxAllUsings.Replace($text, { param($mm) $insert }, 1)
      if ($VerboseLog) { Write-Host ("  + using AutoService.App.Utils; in {0}" -f $f.Name) -ForegroundColor Gray }
      $changedHere = $true
    } else {
      $text = "using AutoService.App.Utils;" + [Environment]::NewLine + $text
      if ($VerboseLog) { Write-Host ("  + using (top) in {0}" -f $f.Name) -ForegroundColor Gray }
      $changedHere = $true
    }
  }

  # 2) Обернуть обработчики Click += async (...) => { ... };
  $text = $rxAsyncClick.Replace($text, {
    param($m)
    $whole = $m.Value
    $args  = $m.Groups[1].Value
    $body  = $m.Groups['body'].Value

    if (ContainsRunUiSafe $whole) {
      if ($VerboseLog) { Write-Host ("  ~ Skip (already wrapped) in {0}" -f $f.Name) -ForegroundColor DarkGray }
      return $whole
    }
    if (ContainsTryCatch $body) {
      if ($VerboseLog) { Write-Host ("  ~ Skip (try/catch inside) in {0}" -f $f.Name) -ForegroundColor DarkGray }
      return $whole
    }

    $wrapped =
      ".Click += async (" + $args + ") => await AutoService.App.Utils.ErrorHandler.RunUiSafe(" +
      "async () => { " + $body + " }, this.Text, this);"

    if ($VerboseLog) { Write-Host ("  * Wrap async Click in {0}" -f $f.Name) -ForegroundColor Gray }
    $script:changedHere = $true
    return $wrapped
  })

  if ($changedHere -and $Apply) {
    if ($Backup) {
      $bak = "$($f.FullName).bak"
      if (-not (Test-Path $bak)) { Set-Content -Path $bak -Value $orig -Encoding UTF8 }
    }
    Set-Content -Path $f.FullName -Value $text -Encoding UTF8
    $totalChanged++
    $changedFiles += $f.FullName
  } elseif ($changedHere) {
    $totalChanged++
    $changedFiles += $f.FullName
  }
}

if ($totalChanged -eq 0) {
  Ok "No changes needed."
} else {
  Info ("Planned/Applied changes in {0} files." -f $changedFiles.Count)
  if ($VerboseLog) { $changedFiles | ForEach-Object { Write-Host ("  - {0}" -f $_) -ForegroundColor Gray } }
  if ($Apply) { Ok "Changes applied." } else { Warn "Dry-run: re-run with -Apply (add -Backup for .bak files)." }
}
