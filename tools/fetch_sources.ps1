# Downloads the dictionary sources into tools/sources/ for build_dictionaries.py.
$ErrorActionPreference = 'Stop'
$dir = Join-Path $PSScriptRoot 'sources'
New-Item -ItemType Directory -Force $dir | Out-Null
$base = 'https://raw.githubusercontent.com/wooorm/dictionaries/main/dictionaries'
$files = @{
    'en-US.dic'  = "$base/en/index.dic"
    'en-US.aff'  = "$base/en/index.aff"
    'en-GB.dic'  = "$base/en-GB/index.dic"
    'en-GB.aff'  = "$base/en-GB/index.aff"
    'en_50k.txt' = 'https://raw.githubusercontent.com/hermitdave/FrequencyWords/master/content/2018/en/en_50k.txt'
}
foreach ($f in $files.GetEnumerator()) {
    Invoke-WebRequest $f.Value -OutFile (Join-Path $dir $f.Key) -UseBasicParsing
    Write-Host "downloaded $($f.Key)"
}
