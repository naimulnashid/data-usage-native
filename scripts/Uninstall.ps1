<#
.SYNOPSIS
  Removes Data Usage installed by Install.ps1.

.DESCRIPTION
  Closes the installed copy (by the path it runs from, never by name), then
  removes the program folder, the Start menu shortcut, the start-at-login
  entry and the Installed apps entry, and - behind one UAC prompt - the two
  scheduled tasks and the snapshot folder (DataUsageNative-snapshot on the
  data drive, or %ProgramData%\Data Usage Native).

  THE HISTORY IS NEVER TOUCHED. The data folder (the database, its backup,
  logos, settings) is the thing this app exists to keep; delete it by hand if
  you mean to. -RemoveData removes only %LOCALAPPDATA%\Data Usage Native
  (preferences, logs) and scratch, which every run empties anyway.

  Install.ps1 copies this script into the program folder and registers it as
  the uninstall command, so Installed apps can remove the app without the
  source repo. Run from there, it first copies itself to %TEMP% and hands
  over, because it is about to delete the folder it lives in.
#>
param(
  [switch]$RemoveData,
  # No final pause - for Install.ps1 -Uninstall and scripted use.
  [switch]$Quiet
)
$ErrorActionPreference = 'Stop'

$target = Join-Path $env:LOCALAPPDATA 'Programs\Data Usage'
$exe = Join-Path $target 'DataUsage.exe'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Data Usage.lnk'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\DataUsageNative'
$localDir = Join-Path $env:LOCALAPPDATA 'Data Usage Native'

# Running from inside the folder about to be deleted: continue from a copy.
if ($PSCommandPath -and $PSCommandPath.StartsWith($target, [StringComparison]::OrdinalIgnoreCase)) {
  $copy = Join-Path $env:TEMP "DataUsage-Uninstall-$PID.ps1"
  Copy-Item $PSCommandPath $copy -Force
  $forward = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$copy`"")
  if ($RemoveData) { $forward += '-RemoveData' }
  if ($Quiet) { $forward += '-Quiet' }
  Set-Location $env:TEMP
  $p = Start-Process powershell.exe -ArgumentList $forward -Wait -PassThru
  Remove-Item $copy -Force -ErrorAction SilentlyContinue
  exit $p.ExitCode
}

try {
  Get-Process DataUsage -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and ($_.Path -ieq $exe) } |
    ForEach-Object {
      Write-Host "Closing the running copy (PID $($_.Id))"
      Stop-Process -Id $_.Id -Force
      $_.WaitForExit(5000) | Out-Null
    }

  # The tasks and the snapshot folder, elevated. The step is given whole here,
  # never as a script file: a file in the user's folders could be changed
  # before the prompt. The folder is the one the snapshot task writes under
  # (its working directory, less "work"), or the default. Only a folder
  # Administrators or SYSTEM own is removed, never a drive's root, with rd,
  # which removes a junction instead of following it. No double quotes inside,
  # and no Get-Acl: its module does not load when PowerShell 7 started this.
  $collectorTask = 'Data Usage Native Collector'
  $snapshotTask = 'Data Usage Native Snapshot'
  $tasks = @($collectorTask, $snapshotTask | Where-Object { Get-ScheduledTask -TaskName $_ -ErrorAction SilentlyContinue })
  if ($tasks.Count -gt 0 -or (Test-Path (Join-Path $env:ProgramData 'Data Usage Native'))) {
    $remove = @(
      "`$ErrorActionPreference = 'Stop';",
      "`$dirs = @(Join-Path `$env:ProgramData 'Data Usage Native');",
      "`$task = Get-ScheduledTask -TaskName '$snapshotTask' -ErrorAction SilentlyContinue;",
      "if (`$task) { `$work = [string]@(`$task.Actions)[0].WorkingDirectory; if (`$work -and (Split-Path `$work -Leaf) -eq 'work') { `$dirs += Split-Path `$work -Parent } };",
      "foreach (`$name in '$collectorTask', '$snapshotTask') {",
      "  if (Get-ScheduledTask -TaskName `$name -ErrorAction SilentlyContinue) { Unregister-ScheduledTask -TaskName `$name -Confirm:`$false }",
      "};",
      "foreach (`$dir in `$dirs) {",
      "  if (-not (Test-Path -LiteralPath `$dir) -or -not (Split-Path `$dir -Parent)) { continue };",
      "  if ([IO.Directory]::GetAccessControl(`$dir).GetOwner([Security.Principal.SecurityIdentifier]).Value -notin 'S-1-5-32-544', 'S-1-5-18') { continue };",
      "  & cmd.exe /d /c rd /s /q `$dir;",
      "  if (Test-Path -LiteralPath `$dir) { exit 1 }",
      "};",
      "exit 0"
    ) -join ' '
    Write-Host 'Removing the scheduled tasks (Windows will ask for administrator approval)...'
    $p = Start-Process powershell.exe -Verb RunAs -Wait -PassThru -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', "`"$remove`"")
    if ($p.ExitCode -ne 0) { throw "Removing the scheduled tasks failed (exit $($p.ExitCode)). Remove '$collectorTask' and '$snapshotTask' in Task Scheduler." }
  }

  if (Test-Path $shortcut) { Remove-Item $shortcut -Force }
  $run = Get-ItemProperty -Path $runKey -Name 'Data Usage' -ErrorAction SilentlyContinue
  if ($run -and $run.'Data Usage' -like "*$exe*") { Remove-ItemProperty -Path $runKey -Name 'Data Usage' }
  if (Test-Path $uninstallKey) { Remove-Item $uninstallKey -Recurse -Force }
  # .new and .old are what an update that was cut off leaves beside it.
  foreach ($folder in $target, "$target.new", "$target.old") { if (Test-Path $folder) { Remove-Item $folder -Recurse -Force } }

  $dataDir = $null
  $location = Join-Path $localDir 'location.json'
  if (Test-Path $location) { $dataDir = (Get-Content $location -Raw | ConvertFrom-Json).dataDir }
  if ($RemoveData -and (Test-Path $localDir)) {
    Remove-Item $localDir -Recurse -Force
    Write-Host "Removed $localDir"
  }
  # AppPaths.ScratchDir: at the data drive's root unless that is the system drive.
  $scratch = if ($dataDir) { Join-Path ([IO.Path]::GetPathRoot($dataDir)) 'DataUsageNative-scratch' } else { $null }
  if ($RemoveData -and $scratch -and (Test-Path -LiteralPath (Join-Path $scratch '.data-usage-scratch'))) {
    Remove-Item -LiteralPath $scratch -Recurse -Force
    Write-Host "Removed $scratch"
  }
  Write-Host 'Data Usage is uninstalled.' -ForegroundColor Green
  if ($dataDir) { Write-Host "Your history in $dataDir was kept. Reinstalling and pointing at it brings it all back." }
  $code = 0
}
catch {
  Write-Host "Uninstall failed: $($_.Exception.Message)" -ForegroundColor Red
  $code = 1
}

# Launched from Installed apps, this is a console window of its own: leave the
# result on screen long enough to read.
if (-not $Quiet) { Start-Sleep -Seconds 5 }
exit $code
