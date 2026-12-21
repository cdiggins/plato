param([switch]$NoBuild)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    New-Item -ItemType Directory -Force ../../.temp/pulse | Out-Null
    $argsForCli = @('run', '--project', '../../src/Plato.CLI', '-c', 'Release')
    if ($NoBuild) { $argsForCli += '--no-build' }
    dotnet @argsForCli -- ../../stdlib/foundation ./plato --out=../../.temp/pulse --typescript
    if ($LASTEXITCODE) { throw 'Plato generation failed' }
    node build.mjs
    if ($LASTEXITCODE) { throw 'Pulse checks or bundle failed' }
} finally {
    Pop-Location
}
