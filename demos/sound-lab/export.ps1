param([string]$Cli)
$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '../..')
try {
    $output = '.temp/sound-lab/native'
    New-Item -ItemType Directory -Force $output | Out-Null
    [string[]]$argsForCli = if ($Cli) { @($Cli) } else { @('run','--project','src/Plato.CLI','-c','Release','--') }
    $inputs = @('stdlib/foundation','demos/sound-lab/signals','demos/sound-lab/native/plato',
        'demos/chladni/plato','demos/musical-topology/plato','demos/harmonic-universe/plato','demos/sculpting-sound/plato')
    $log = & dotnet @argsForCli @inputs "--out=$output" --csharp-style=extensions
    if ($LASTEXITCODE -or ($log -match 'DEGRADED bodies')) {
        $log | Write-Host
        throw 'Sound Lab C# generation failed'
    }
    & pwsh -NoProfile -File tools/dotnet-build-record.ps1 -Project demos/sound-lab/native/SoundLab.csproj -TargetName sound-lab
    if ($LASTEXITCODE) { throw 'See .temp/csharp-build-logs/sound-lab.log' }
    & dotnet demos/sound-lab/native/bin/Release/net8.0/SoundLab.dll .temp/sound-lab/export
    if ($LASTEXITCODE) { throw 'Native export failed' }
} finally {
    Pop-Location
}
