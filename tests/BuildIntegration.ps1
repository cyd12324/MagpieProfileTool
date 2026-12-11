$ErrorActionPreference = 'Stop'
$toolRoot = Split-Path $PSScriptRoot -Parent
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath $framework)) { $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$compiler = Join-Path $framework 'csc.exe'
$fixture = Join-Path $PSScriptRoot 'isolated-runtime'
New-Item -ItemType Directory -Path (Join-Path $fixture 'config') -Force | Out-Null
& $compiler /nologo /target:winexe /platform:anycpu ('/out:' + (Join-Path $fixture 'Magpie.exe')) (Join-Path $PSScriptRoot 'MockMagpie.cs')
if ($LASTEXITCODE -ne 0) { throw 'Mock build failed.' }
$sources = @('Core.cs','State.cs','ProcessControl.cs') | ForEach-Object { Join-Path $toolRoot ('src\' + $_) }
& $compiler /nologo /target:exe /platform:anycpu ('/out:' + (Join-Path $PSScriptRoot 'Integration.exe')) ('/r:' + (Join-Path $framework 'System.Web.Extensions.dll')) @sources (Join-Path $PSScriptRoot 'Integration.cs')
if ($LASTEXITCODE -ne 0) { throw 'Integration build failed.' }
$profiles = @(@{scalingMode=0})
for ($i=1; $i -le 9; $i++) { $profiles += @{name=('Application ' + $i);packaged=$false;pathRule=('D:\Test\App' + $i + '.exe');classNameRule='Window';scalingMode=3} }
$json = @{profiles=$profiles;language=0} | ConvertTo-Json -Depth 10 -Compress
[IO.File]::WriteAllText((Join-Path $fixture 'config\config.json'), $json, [Text.UTF8Encoding]::new($false))
Write-Output $fixture
