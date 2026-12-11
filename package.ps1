$ErrorActionPreference = 'Stop'
$dist = Join-Path $PSScriptRoot 'dist'
$stage = Join-Path $dist ('stage-' + [Guid]::NewGuid().ToString('N'))
$portable = Join-Path $stage 'MagpieProfileToolV6'
New-Item -ItemType Directory -Path $portable | Out-Null
$files = @('MagpieProfileTool.exe','MagpieProfileTool.exe.config','README.md','README_EN.md','LICENSE','NOTICE.md','使用说明.txt','CHANGELOG.txt')
foreach ($name in $files) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $portable }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs') -Destination $portable -Recurse
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'examples') -Destination $portable -Recurse
$zip = Join-Path $dist 'MagpieProfileTool-V6.0-Portable.zip'
Compress-Archive -LiteralPath $portable -DestinationPath $zip -Force
Get-FileHash -LiteralPath $zip -Algorithm SHA256 | ForEach-Object { $_.Hash.ToLower() + '  ' + [IO.Path]::GetFileName($_.Path) } | Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Encoding ascii
Write-Output $zip
