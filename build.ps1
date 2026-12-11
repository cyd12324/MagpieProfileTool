param([switch]$Tests,[switch]$UiPreview)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath $framework)) { $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$compiler = Join-Path $framework 'csc.exe'
$wpf = Join-Path $framework 'WPF'
$refs = @('System.dll','System.Core.dll','System.Web.Extensions.dll','System.Xaml.dll') | ForEach-Object { '/r:' + (Join-Path $framework $_) }
$refs += @('WindowsBase.dll','PresentationCore.dll','PresentationFramework.dll') | ForEach-Object { '/r:' + (Join-Path $wpf $_) }
$sources = @('Core.cs','State.cs','ProcessControl.cs','Dialogs.cs','MainWindow.cs','Applications.cs','Appearance.cs','SettingsWindow.cs','Program.cs') | ForEach-Object { Join-Path $PSScriptRoot ('src\' + $_) }
$arguments = @('/nologo','/target:winexe','/platform:anycpu','/optimize+','/warnaserror+','/main:MagpieProfileTool.Program',('/out:' + (Join-Path $PSScriptRoot 'MagpieProfileTool.exe')),('/win32manifest:' + (Join-Path $PSScriptRoot 'src\app.manifest')),('/resource:' + (Join-Path $PSScriptRoot 'src\Main.xaml') + ',Main.xaml'))
$arguments += ('/resource:' + (Join-Path $PSScriptRoot 'src\Theme.xaml') + ',Theme.xaml')
$icon = Join-Path $PSScriptRoot 'src\App.ico'
if (Test-Path -LiteralPath $icon) { $arguments += @(('/win32icon:' + $icon), ('/resource:' + $icon + ',App.ico')) }
& $compiler @arguments @refs @sources
if ($LASTEXITCODE -ne 0) { throw 'Application compilation failed.' }
if ($Tests) {
    & $compiler /nologo /target:winexe /platform:anycpu /warnaserror+ ('/out:' + (Join-Path $PSScriptRoot 'tests\LaunchProbe.exe')) (Join-Path $PSScriptRoot 'tests\LaunchProbe.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Launch probe compilation failed.' }
    $testSource = Join-Path $PSScriptRoot 'tests\Tests.cs'
    & $compiler /nologo /target:exe /platform:anycpu /optimize+ /warnaserror+ /main:MagpieProfileTool.Tests ('/out:' + (Join-Path $PSScriptRoot 'tests\TestRunner.exe')) ('/resource:' + (Join-Path $PSScriptRoot 'src\Main.xaml') + ',Main.xaml') ('/resource:' + $icon + ',App.ico') ('/resource:' + (Join-Path $PSScriptRoot 'src\Theme.xaml') + ',Theme.xaml') @refs @sources $testSource (Join-Path $PSScriptRoot 'tests\V3Tests.cs') (Join-Path $PSScriptRoot 'tests\V4Tests.cs') (Join-Path $PSScriptRoot 'tests\V5Tests.cs') (Join-Path $PSScriptRoot 'tests\V6Tests.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    if ($UiPreview) {
    $live = Join-Path $PSScriptRoot 'tests\live-ui'
    New-Item -ItemType Directory -Path $live -Force | Out-Null
    & $compiler /nologo /target:winexe /platform:anycpu /optimize+ /warnaserror+ /main:MagpieProfileTool.UiPreview ('/out:' + (Join-Path $live 'UiPreview.exe')) ('/win32manifest:' + (Join-Path $PSScriptRoot 'src\app.manifest')) ('/resource:' + (Join-Path $PSScriptRoot 'src\Main.xaml') + ',Main.xaml') ('/resource:' + (Join-Path $PSScriptRoot 'src\Theme.xaml') + ',Theme.xaml') ('/resource:' + $icon + ',App.ico') @refs @sources (Join-Path $PSScriptRoot 'tests\UiPreview.cs')
    if ($LASTEXITCODE -ne 0) { throw 'UI preview compilation failed.' }
    }
}
Write-Output 'Build succeeded.'
