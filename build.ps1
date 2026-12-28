$ErrorActionPreference = 'Stop'
$builder = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe'
if (-not (Test-Path -LiteralPath $builder)) {
    $builder = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\MSBuild.exe'
}
& $builder (Join-Path $PSScriptRoot 'UniLoad.csproj') /t:Rebuild /p:Configuration=Release /nologo /verbosity:minimal
if ($LASTEXITCODE -ne 0) { throw 'Derleme basarisiz.' }
Write-Output (Join-Path $PSScriptRoot 'bin\UniLoad.exe')
