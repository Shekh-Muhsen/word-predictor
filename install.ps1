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

# Fonts: any .ttf / .otf in a "fonts" folder next to this script (e.g. your licensed SutonnyMJ.ttf)
# is installed for the current user, the same way Windows does it when you click "Install".
$fontSource = Join-Path $here 'fonts'
if (Test-Path $fontSource) {
    Add-Type -AssemblyName System.Drawing
    Add-Type -Namespace WordPredictorSetup -Name FontApi -MemberDefinition @'
[DllImport("gdi32.dll", CharSet = CharSet.Unicode)] public static extern int AddFontResource(string file);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
'@
    $userFonts = Join-Path $env:LOCALAPPDATA 'Microsoft\Windows\Fonts'
    $fontKey = 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\Fonts'
    New-Item -ItemType Directory -Force $userFonts | Out-Null
    if (-not (Test-Path $fontKey)) { New-Item -Path $fontKey -Force | Out-Null }
    $installed = @()
    foreach ($font in Get-ChildItem $fontSource -File | Where-Object { $_.Extension -in '.ttf', '.otf' }) {
        $collection = New-Object System.Drawing.Text.PrivateFontCollection
        try { $collection.AddFontFile($font.FullName); $family = $collection.Families[0].Name } catch { $family = $font.BaseName } finally { $collection.Dispose() }
        $style = [IO.Path]::GetFileNameWithoutExtension($font.Name)
        $kind = if ($font.Extension -eq '.otf') { 'OpenType' } else { 'TrueType' }
        $regName = if ($style -match '-(\w+)$' -and $Matches[1] -ne 'Regular') { "$family $($Matches[1]) ($kind)" } else { "$family ($kind)" }
        # Already installed (for this user or for everyone): leave it alone, it may be in use.
        if ((Get-ItemProperty -Path $fontKey -Name $regName -ErrorAction SilentlyContinue) -or
            (Get-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts' -Name $regName -ErrorAction SilentlyContinue)) { continue }
        $dest = Join-Path $userFonts $font.Name
        try { Copy-Item $font.FullName $dest -Force -ErrorAction Stop } catch { Write-Warning "Skipped $($font.Name): $($_.Exception.Message)"; continue }
        New-ItemProperty -Path $fontKey -Name $regName -Value $dest -PropertyType String -Force | Out-Null
        [void][WordPredictorSetup.FontApi]::AddFontResource($dest)
        $installed += $family
    }
    if ($installed.Count -gt 0) {
        $r = [IntPtr]::Zero
        [void][WordPredictorSetup.FontApi]::SendMessageTimeout([IntPtr]0xffff, 0x001D, [IntPtr]::Zero, [IntPtr]::Zero, 2, 1000, [ref]$r) # WM_FONTCHANGE
        Write-Host "Installed fonts: $($installed -join ', ') (restart Word to see them)."
    }
}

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
