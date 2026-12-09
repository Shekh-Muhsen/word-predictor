<#
.SYNOPSIS
  Installs Word Predictor for the current user (no admin rights needed).
.DESCRIPTION
  Copies WordPredictor.exe to %LOCALAPPDATA%\Programs\WordPredictor, adds a Start Menu shortcut,
  an entry in Settings > Apps (with uninstall), and starts it. "Start with Windows" is controlled
  from the app's Settings window.
.PARAMETER Source
  Path to WordPredictor.exe. Defaults to the exe next to this script, or the local publish folder.
#>
param([string]$Source)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $Source) {
    $candidates = @(
        (Join-Path $here 'WordPredictor.exe'),
        (Join-Path $here 'publish\WordPredictor.exe')
    )
    $Source = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Source -or -not (Test-Path $Source)) { throw "WordPredictor.exe not found. Pass -Source <path>." }

$dir = Join-Path $env:LOCALAPPDATA 'Programs\WordPredictor'
$exe = Join-Path $dir 'WordPredictor.exe'

Get-Process WordPredictor -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
New-Item -ItemType Directory -Force $dir | Out-Null
Copy-Item $Source $exe -Force
$uninstaller = Join-Path $here 'uninstall.ps1'
if (Test-Path $uninstaller) { Copy-Item $uninstaller (Join-Path $dir 'uninstall.ps1') -Force }

# Start Menu shortcut
$programs = [Environment]::GetFolderPath('Programs')
$shell = New-Object -ComObject WScript.Shell
$lnk = $shell.CreateShortcut((Join-Path $programs 'Word Predictor.lnk'))
$lnk.TargetPath = $exe
$lnk.WorkingDirectory = $dir
$lnk.Description = 'Word suggestions beside your text cursor'
$lnk.Save()

# Settings > Apps entry
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\WordPredictor'
New-Item -Path $key -Force | Out-Null
$version = (Get-Item $exe).VersionInfo.ProductVersion
$props = @{
    DisplayName     = 'Word Predictor'
    DisplayVersion  = "$version"
    Publisher       = 'Word Predictor'
    DisplayIcon     = $exe
    InstallLocation = $dir
    UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$dir\uninstall.ps1`""
    NoModify        = 1
    NoRepair        = 1
}
foreach ($p in $props.GetEnumerator()) {
    $type = if ($p.Value -is [int]) { 'DWord' } else { 'String' }
    New-ItemProperty -Path $key -Name $p.Key -Value $p.Value -PropertyType $type -Force | Out-Null
}

Start-Process $exe
Write-Host "Installed to $dir and started. Look for the icon in the system tray."
