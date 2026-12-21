param([switch]$NoBuild)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
$stage = $null
try {
    New-Item -ItemType Directory -Force ../../.temp/pulse | Out-Null
    $foundation = '../../stdlib/foundation'
    # compiler-597: a missing statement separator in DecimalText prevents
    # parsing the whole TypeScript module. Pulse uses numeric paint commands.
    if (Test-Path "$foundation/decimal-text.library.plato") {
        $stage = New-Item -ItemType Directory -Path (Join-Path '../../.temp/pulse' ([guid]::NewGuid()))
        Get-ChildItem $foundation -File -Filter '*.plato' |
            Where-Object Name -ne 'decimal-text.library.plato' |
            Copy-Item -Destination $stage.FullName
        $foundation = $stage.FullName
    }
    $argsForCli = @('run', '--project', '../../src/Plato.CLI', '-c', 'Release')
    if ($NoBuild) { $argsForCli += '--no-build' }
    dotnet @argsForCli -- $foundation ./plato --out=../../.temp/pulse --typescript
    if ($LASTEXITCODE) { throw 'Plato generation failed' }
    dotnet run --project ../../src/Plato.CLI -c Release --no-build -- run ../../stdlib/foundation ./plato --laws
    if ($LASTEXITCODE) { throw 'Pulse interpreter laws failed' }
    node build.mjs
    if ($LASTEXITCODE) { throw 'Pulse checks or bundle failed' }
} finally {
    Pop-Location
    if ($stage) {
        Get-ChildItem -LiteralPath $stage.FullName -File -Filter '*.plato' | Remove-Item
        Remove-Item -LiteralPath $stage.FullName
    }
}
