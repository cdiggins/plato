# Array-backed Reduce

The production path is ArrayIntrinsics.Reduce. The benchmark compares that
public method with the prior implementation through identical delegates. The
Number inputs, accumulator, callback and callback dispatch are the same in
both arms. The shifted sum of squares uses dyadic inputs to keep exact results.
Array.AsReadOnly supplies a control exercising the fallback. All timed samples
check their checksum against an independent scalar loop. Setup and delegate
construction are outside the clock. Assembly or workload gains for generated
loops that have already removed Reduce are outside this benchmark's scope.

From the repository root:

    powershell tools/dotnet-build-record.ps1 -Project tools/benchmarks/reduce/Reduce.csproj -TargetName reduce
    $env:DOTNET_TieredCompilation='0'
    dotnet tools/benchmarks/reduce/bin/Release/net8.0/Reduce.dll > tools/benchmarks/reduce/serial.csv
    python -B tools/benchmarks/reduce/summarize.py tools/benchmarks/reduce/serial.csv

The output columns are storage, length, original and public median nanoseconds
per fold, and original divided by public. Each size and storage uses two
warmups followed by twelve alternating pairs. The summary additionally checks
per-thread allocation and common checksums across variants. Default JIT
tiering can be checked in a separate process with DOTNET_TieredCompilation=1.
The regular 96-byte capturing-delegate allocation does not occur inside the
measurement because the probe isolates traversal. No performance conclusion
about the wrapper case follows from a single run.
