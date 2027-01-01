<#
.SYNOPSIS
  Photographs several views of the app, one launch each.

.DESCRIPTION
  Each entry is "name=page[,appKey],scroll" (see DATAUSAGE_DEBUG_VIEW in
  MainWindow), optionally "@x:y" to hover at a point before the capture.
  Runs against -DataDir with its own DATAUSAGE_DATA_DIR and a separate local
  folder, so neither the real history nor your preferences are touched.
  Defaults to .\demo-data (make it with `datausage demo-data demo-data`).
  Screenshots land in screenshots\ (gitignored).
#>
param(
  [string[]]$Views = @('overview=overview,0'),
  [string]$DataDir,
  [string]$Configuration = 'Debug',
  [int]$Width = 2160,
  [int]$Height = 1500,
  [int]$WaitSeconds = 7,
  # Capture each page top to bottom at this width (in DIPs): the app grows its
  # window to the page's full height (DATAUSAGE_DEBUG_FULLPAGE). 0 = one screen.
  [int]$FullPage = 0,
  # Show the windows on the real screen: a view with "@x:y" needs it, because it
  # moves the real pointer. Ask whoever is at the PC first.
  [switch]$Foreground
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $DataDir) { $DataDir = Join-Path $root 'demo-data' }
$exe = Join-Path $root "src\DataUsage.App\bin\x64\$Configuration\net10.0-windows10.0.26100.0\win-x64\DataUsage.exe"
$env:DATAUSAGE_DATA_DIR = $DataDir
$env:DATAUSAGE_LOCAL_DIR = Join-Path $DataDir 'local'
$env:DATAUSAGE_DEBUG_FULLPAGE = if ($FullPage -gt 0) { "$FullPage" } else { $null }
# @(...) around the if: a one-item result would otherwise unroll to a string,
# which cannot be splatted.
$sizing = @(if ($FullPage -gt 0) { '-AppSized' } else { '-Width', $Width, '-Height', $Height })
$screen = @(if ($Foreground) { '-Foreground' })

foreach ($view in $Views) {
  $name, $spec = $view -split '=', 2
  $hoverX = -1; $hoverY = -1; $click = $false
  # "@x:y" hovers there; "@x:y!" also clicks, and captures what that opens.
  if ($spec -match '^(.*)@(\d+):(\d+)(!?)$') { $spec = $Matches[1]; $hoverX = [int]$Matches[2]; $hoverY = [int]$Matches[3]; $click = $Matches[4] -eq '!' }
  $clickArg = @(if ($click) { '-Click' })
  $env:DATAUSAGE_DEBUG_VIEW = $spec
  # Windows PowerShell 5.1, which has System.Drawing built in.
  powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Capture-Window.ps1') -Exe $exe -Arguments '--dashboard' -Out (Join-Path $root "screenshots\$name.png") @sizing -WaitSeconds $WaitSeconds -HoverX $hoverX -HoverY $hoverY @clickArg @screen -Close
  # Or the run would go on, and an older picture would pass for this one.
  if ($LASTEXITCODE -ne 0) { throw "No capture of $name." }
  Start-Sleep -Milliseconds 800
}
