<#
.SYNOPSIS
  Builds the app and installs it for the current user. One UAC prompt, for
  the scheduled tasks only.

.DESCRIPTION
  1. Publishes a self-contained Release build (it carries its own .NET and
     Windows App SDK) into %LOCALAPPDATA%\Programs\Data Usage. A running copy
     is closed first, by the path it runs from - never by name. From a
     release zip, which carries that build in app\ beside this script,
     nothing is built: the build is copied as it is. If the update fails, the
     version installed before stays, and is started again if it was running.
  2. Adds "Data Usage" to the Start menu.
  3. Registers it under Settings -> Apps -> Installed apps (and Control
     Panel's Programs and Features), per user, with Uninstall.ps1 copied into
     the program folder as its uninstall command - so it can be removed
     without this repo.
  4. Points the app at its data folder (-DataDir), unless one is already set.
  5. Starts scripts\Register-Tasks.ps1 elevated, which registers the collector
     (unelevated, every 15 minutes) and the snapshot task (the one elevated
     step). This is the UAC prompt. The snapshot task writes under
     -SnapshotRoot: by default DataUsageNative-snapshot at the root of the
     data folder's drive, or %ProgramData% when that is the system drive or
     not NTFS. The
     collector's scratch follows the same rule (AppPaths.ScratchDir), so the
     99 MB copies stay off C: and its System Restore shadow copies.

  Re-running updates the installed copy and re-registers the tasks. After a
  Windows reset, re-running it is the whole recovery: point -DataDir at the
  same folder and the history is back.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\Install.ps1
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\Install.ps1 -Uninstall
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\Install.ps1    # inside an extracted release zip
#>
param(
  [string]$DataDir = 'D:\PersistentData\data-usage-native',
  [string]$SnapshotRoot,
  [switch]$Uninstall,
  [switch]$RemoveData,
  [switch]$SkipTasks
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'InstallSwap.ps1')

$root = Split-Path $PSScriptRoot -Parent
$target = Join-Path $env:LOCALAPPDATA 'Programs\Data Usage'
$exe = Join-Path $target 'DataUsage.exe'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Data Usage.lnk'
$localDir = Join-Path $env:LOCALAPPDATA 'Data Usage Native'

if ($Uninstall) {
  # One implementation, shared with the Installed apps entry.
  & (Join-Path $PSScriptRoot 'Uninstall.ps1') -RemoveData:$RemoveData -Quiet
  return
}

# Says 'app' for each copy it closed but a collector run: its task starts the
# next one within 15 minutes.
function Stop-Installed {
  $collecting = @(Get-CimInstance Win32_Process -Filter "Name='DataUsage.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -like '*--collect*' } | ForEach-Object { $_.ProcessId })
  Get-Process DataUsage -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and ($_.Path -ieq $exe) } |
    ForEach-Object {
      Write-Host "Closing the running copy (PID $($_.Id))"
      Stop-Process -Id $_.Id -Force
      $_.WaitForExit(5000) | Out-Null
      if ($collecting -notcontains $_.Id) { 'app' }
    }
}

# ---- 1. Publish and copy ------------------------------------------------------
# A release zip is this script, InstallSwap.ps1, Uninstall.ps1 and
# Register-Tasks.ps1 beside app\, the published build. Anywhere else this is a clone, and it builds.
$packaged = Test-Path (Join-Path $PSScriptRoot 'app\DataUsage.exe')
if ($packaged) {
  $staging = Join-Path $PSScriptRoot 'app'
  Write-Host "Installing the build in $staging"
} else {
  $staging = Join-Path $root 'publish\DataUsage'
  if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
  Write-Host 'Publishing a Release build...'
  & dotnet publish (Join-Path $root 'src\DataUsage.App\DataUsage.App.csproj') -c Release -o $staging --nologo -v q
  if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
}
# Without its own resources.pri the app dies at startup (0xC000027B) - what a
# publish without EnableMsixTooling produced. Never install that.
if (-not (Test-Path (Join-Path $staging 'DataUsage.pri'))) {
  throw 'The published build has no DataUsage.pri, so it would crash at startup. Check EnableMsixTooling in DataUsage.App.csproj.'
}

# The collector's task can start a run at any moment. One Windows does not let
# this script see or close holds the folder until it ends, hence the wait.
Install-Folder -Folder $target -Fill {
  param($into)
  Copy-Item (Join-Path $staging '*') $into -Recurse -Force
  Copy-Item (Join-Path $PSScriptRoot 'Uninstall.ps1') (Join-Path $into 'Uninstall.ps1') -Force
  # Explorer marks every file it extracts from a downloaded zip as downloaded,
  # and SmartScreen then stops the app at each launch. Running this script is
  # the decision to install it, as it is for any installer: clear the mark on
  # the installed copy only.
  if ($packaged) { Get-ChildItem $into -Recurse -File | Unblock-File }
} -Stop { Stop-Installed } -Restart {
  Start-Process -FilePath $exe -ArgumentList '--tray' -WorkingDirectory $target
} -WaitSeconds 60

# ---- 2. Start menu -------------------------------------------------------------
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($shortcut)
$link.TargetPath = $exe
$link.WorkingDirectory = $target
$link.IconLocation = "$exe,0"
$link.Description = 'A permanent history of per-app network usage on this PC'
$link.Save()

# ---- 3. Installed apps -----------------------------------------------------------
$bytes = (Get-ChildItem $target -Recurse | Measure-Object Length -Sum).Sum
# From the exe, not Directory.Build.props: a release zip has no props file.
$version = ([version][Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion).ToString(3)
$uninstallCommand = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $target 'Uninstall.ps1')`""
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\DataUsageNative'
New-Item -Path $key -Force | Out-Null
$entry = @{
  DisplayName = 'Data Usage'
  DisplayVersion = [string]$version
  Publisher = 'Naimul Nashid'
  DisplayIcon = "$exe,0"
  InstallLocation = $target
  UninstallString = $uninstallCommand
  QuietUninstallString = "$uninstallCommand -Quiet"
  URLInfoAbout = 'https://github.com/naimulnashid/data-usage-native'
  InstallDate = (Get-Date -Format 'yyyyMMdd')
}
foreach ($name in $entry.Keys) { New-ItemProperty -Path $key -Name $name -Value $entry[$name] -PropertyType String -Force | Out-Null }
# No Modify or Repair buttons: re-running this script is the repair.
foreach ($name in 'NoModify', 'NoRepair') { New-ItemProperty -Path $key -Name $name -Value 1 -PropertyType DWord -Force | Out-Null }
New-ItemProperty -Path $key -Name 'EstimatedSize' -Value ([int]($bytes / 1KB)) -PropertyType DWord -Force | Out-Null

# ---- 4. The data folder -----------------------------------------------------------
$location = Join-Path $localDir 'location.json'
if (Test-Path $location) {
  Write-Host "Data folder already set: $((Get-Content $location -Raw | ConvertFrom-Json).dataDir)"
} elseif ($DataDir) {
  $systemRoot = [IO.Path]::GetPathRoot($env:SystemRoot)
  $dataRoot = [IO.Path]::GetPathRoot([IO.Path]::GetFullPath($DataDir))
  if ($dataRoot -ieq $systemRoot) {
    Write-Host "Not setting ${DataDir}: it is on the system drive, which a reset erases. The app will ask on first run." -ForegroundColor Yellow
  } elseif (-not (Test-Path -LiteralPath $dataRoot)) {
    # The default names D:, which not every PC has.
    Write-Host "Not setting ${DataDir}: there is no $dataRoot drive. The app will ask on first run, or re-run with -DataDir." -ForegroundColor Yellow
  } else {
    New-Item -ItemType Directory -Force $DataDir | Out-Null
    New-Item -ItemType Directory -Force $localDir | Out-Null
    $json = @{ dataDir = [IO.Path]::GetFullPath($DataDir); allowSystemDrive = $false } | ConvertTo-Json
    # BOM-less: Windows PowerShell's utf8 writes a BOM.
    [IO.File]::WriteAllText($location, $json, (New-Object Text.UTF8Encoding($false)))
    Write-Host "Data folder: $DataDir"
  }
}

# ---- 5. The scheduled tasks (the UAC prompt) ----------------------------------------
if (-not $SkipTasks) {
  $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
  # From beside this script, not a copy in the program folder: one less place
  # where what is about to run as administrator could be changed.
  $register = Join-Path $PSScriptRoot 'Register-Tasks.ps1'
  Write-Host 'Registering the scheduled tasks (Windows will ask for administrator approval)...'
  $elevated = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$register`"", '-Exe', "`"$exe`"", '-UserSid', $sid)
  # The exported definitions are a record kept in a clone; a release zip has
  # nowhere to keep them.
  if (-not $packaged) { $elevated += @('-ExportDir', "`"$(Join-Path $root 'scripts\task')`"") }
  if (-not $SnapshotRoot -and (Test-Path $location)) {
    # The data folder actually in use, which an earlier install or the setup
    # screen may have set to something other than -DataDir.
    $inUse = (Get-Content $location -Raw | ConvertFrom-Json).dataDir
    $driveRoot = if ($inUse) { [IO.Path]::GetPathRoot([IO.Path]::GetFullPath($inUse)) } else { $null }
    # NTFS only: Register-Tasks.ps1 locks the folder down with an ACL, which
    # exFAT and FAT drives cannot hold, and it would refuse the folder.
    if ($driveRoot -and $driveRoot -ine [IO.Path]::GetPathRoot($env:SystemRoot) -and (Test-Path -LiteralPath $driveRoot) -and
        ([IO.DriveInfo]::new($driveRoot)).DriveFormat -eq 'NTFS') {
      $SnapshotRoot = Join-Path $driveRoot 'DataUsageNative-snapshot'
    }
  }
  if ($SnapshotRoot) {
    $elevated += @('-SnapshotRoot', "`"$SnapshotRoot`"")
    Write-Host "Snapshot folder: $SnapshotRoot"
  }
  $p = Start-Process powershell.exe -Verb RunAs -ArgumentList $elevated -Wait -PassThru
  if ($p.ExitCode -ne 0) { throw "Registering the scheduled tasks failed (exit $($p.ExitCode)). Nothing will collect until it succeeds: re-run this script." }
  Write-Host 'Scheduled tasks registered.'
}

Write-Host ("Installed to {0} ({1:N0} MB) with a Start menu shortcut and an Installed apps entry." -f $target, ($bytes / 1MB)) -ForegroundColor Green
