$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $framework 'WPF'
$project = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $project '双链路遥测.exe'
$stage = Join-Path $project 'Telemetry-build.exe'
$assemblies = @((Join-Path $wpf 'WindowsBase.dll'), (Join-Path $wpf 'PresentationCore.dll'), (Join-Path $wpf 'PresentationFramework.dll'), (Join-Path $framework 'System.Xaml.dll'), (Join-Path $framework 'Microsoft.VisualBasic.dll'))
$sources = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | Select-Object -ExpandProperty FullName
$options = @('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001',"/out:$stage",("/resource:" + (Join-Path $PSScriptRoot 'Theme.xaml') + ',Telemetry.Theme.xaml'))
$options += $assemblies | ForEach-Object {"/reference:$_"}
& (Join-Path $framework 'csc.exe') @options @sources
if ($LASTEXITCODE -ne 0) { throw ('C# compiler failed with exit code ' + $LASTEXITCODE) }
if (Test-Path -LiteralPath $exe) {
    [IO.File]::Replace($stage, $exe, [NullString]::Value)
} else {
    Move-Item -LiteralPath $stage -Destination $exe
}
Get-Item -LiteralPath $exe
