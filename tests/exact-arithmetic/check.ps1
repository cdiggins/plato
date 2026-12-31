# Compile a fresh cpu64 foundation with the independent arithmetic oracle.
$ErrorActionPreference = 'Stop'
$previousTiering = $env:DOTNET_TieredCompilation
Push-Location (Join-Path $PSScriptRoot '../..')
try {
    $dir = ".temp/exact-$([Guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory -Path $dir | Out-Null
    $log = "$dir/generate.log"
    dotnet run --project src/Plato.CLI -c Release -- stdlib/foundation "--out=$dir" --profile=cpu64 *> $log
    if ($LASTEXITCODE -ne 0 -or (Select-String -Path $log -Pattern 'DEGRADED bodies')) {
        throw "Foundation generation failed. See $log"
    }

    # Preserve the generated project's relative runtime import and package versions.
    $project = Get-Content generated/Plato.Generated.Foundation.Unoptimized/*.csproj -Raw
    $project.Replace('<TargetFramework>', '<OutputType>Exe</OutputType><TargetFramework>') |
        Set-Content "$dir/Exact.csproj"
    Copy-Item "$PSScriptRoot/Program.cs" $dir
    ./tools/dotnet-build-record.ps1 -Project "$dir/Exact.csproj" -TargetName ExactArithmetic
    if ($LASTEXITCODE -ne 0) { throw 'Arithmetic harness build failed' }
    $env:DOTNET_TieredCompilation = '0'
    dotnet "$dir/bin/Release/net8.0/Exact.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Arithmetic checks failed' }
}
finally {
    $env:DOTNET_TieredCompilation = $previousTiering
    Pop-Location
}
