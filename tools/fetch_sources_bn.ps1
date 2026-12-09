# Downloads the Bangla dictionary sources into tools/sources/ (or the folder given).
param([string]$Dest = (Join-Path $PSScriptRoot 'sources'))
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Dest | Out-Null
$files = @{
    'bn_full.txt' = 'https://raw.githubusercontent.com/hermitdave/FrequencyWords/master/content/2018/bn/bn_full.txt'
    'bn_BD.dic'   = 'https://raw.githubusercontent.com/LibreOffice/dictionaries/master/bn_BD/bn_BD.dic'
    'bn_BD.aff'   = 'https://raw.githubusercontent.com/LibreOffice/dictionaries/master/bn_BD/bn_BD.aff'
}
foreach ($f in $files.Keys) {
    Write-Host "Downloading $f"
    Invoke-WebRequest -UseBasicParsing $files[$f] -OutFile (Join-Path $Dest $f)
}
