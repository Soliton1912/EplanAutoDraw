param(
    [string]$Output = "D:\EplanAutoDraw\src\EplanAutoDraw.Bridge\bin-new\EplanAutoDraw.Bridge.exe"
)

$ErrorActionPreference = 'Stop'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$frameworkDir = Split-Path -Parent $csc
$apiBin = $env:EPLAN_BIN_DIR
if ([string]::IsNullOrWhiteSpace($apiBin)) {
    $apiBin = 'D:\Eplan\Program Files\EPLAN\Platform\2.9.4\Bin'
}
$source = Join-Path $PSScriptRoot 'Program.cs'

$references = @(
    (Join-Path $frameworkDir 'System.dll'),
    (Join-Path $frameworkDir 'System.Core.dll'),
    (Join-Path $frameworkDir 'System.Web.Extensions.dll'),
    (Join-Path $apiBin 'Eplan.EplApi.Baseu.dll'),
    (Join-Path $apiBin 'Eplan.EplApi.DataModelu.dll'),
    (Join-Path $apiBin 'Eplan.EplApi.HEServicesu.dll'),
    (Join-Path $apiBin 'Eplan.EplApi.MasterDatau.dll'),
    (Join-Path $apiBin 'Eplan.EplApi.Systemu.dll')
) | ForEach-Object { '/reference:' + $_ }

$outputDir = Split-Path -Parent $Output
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null

& $csc /nologo /target:exe /platform:x64 /out:$Output $references $source
if ($LASTEXITCODE -ne 0) {
    throw "csc failed with exit code $LASTEXITCODE"
}
