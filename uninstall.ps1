<#
.SYNOPSIS
  Removes Word Predictor for the current user.
.PARAMETER KeepData
  Keep settings and learned word counts in %APPDATA%\WordPredictor.
#>
param([switch]$KeepData)

$dir = Join-Path $env:LOCALAPPDATA 'Programs\WordPredictor'
Get-Process WordPredictor -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'WordPredictor' -ErrorAction SilentlyContinue
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\WordPredictor' -Recurse -ErrorAction SilentlyContinue
Remove-Item (Join-Path ([Environment]::GetFolderPath('Programs')) 'Word Predictor.lnk') -ErrorAction SilentlyContinue
if (-not $KeepData) { Remove-Item (Join-Path $env:APPDATA 'WordPredictor') -Recurse -Force -ErrorAction SilentlyContinue }

# The script may be running from inside the folder it deletes; remove it after exit.
Start-Process cmd.exe -ArgumentList "/c timeout /t 2 >nul & rmdir /s /q `"$dir`"" -WindowStyle Hidden
Write-Host 'Word Predictor removed.'
