$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
& (Join-Path $project 'build.ps1')
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$binary = Join-Path $project 'bin\SmokeTests.exe'
& $compiler /nologo /target:exe "/out:$binary" "/reference:$(Join-Path $project 'bin\UniLoad.exe')" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll /reference:System.IO.Compression.dll (Join-Path $PSScriptRoot 'SmokeTests.cs') (Join-Path $PSScriptRoot 'LoadTestsChecks.cs') (Join-Path $PSScriptRoot 'ExportChecks.cs')
if ($LASTEXITCODE -ne 0) { throw 'Test derlemesi basarisiz.' }
& $binary (Join-Path $project 'preview')
if ($LASTEXITCODE -ne 0) { throw 'Testler basarisiz.' }
