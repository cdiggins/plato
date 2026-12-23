# Copying FlatMap rows

This compares the original indexed loop with the public C# runtime's
FlatMap. Both call the same function on the same 32 input values. Each
function returns one row per input. Only the inner traversal changes.
The benchmark covers three row producers.

* **array** returns a precomputed array, isolating traversal and output growth.
* **wrapper** returns the same values as an Array.AsReadOnly view to measure
  the fallback for arbitrary lists.
* **map** constructs a fresh row with a capturing MapRange lambda inside
  the timer, as a generated program might do.

The fast path reads array elements directly. It keeps List.Add so the
output type, capacity growth and append order agree with the original.
It finishes each row before invoking the next callback, which may reuse
that storage. Other inputs retain every original Count and indexer access.

## Reproduce

From the Plato root in PowerShell 7 with .NET 8 installed, run

    $dir = 'tools/benchmarks/flatmap'
    powershell tools/dotnet-build-record.ps1 -Project "$dir/FlatMap.csproj" -TargetName flatmap
    $env:DOTNET_TieredCompilation='0'
    dotnet "$dir/bin/Release/net8.0/FlatMap.dll" > .temp/flatmap-trials.csv
    python -B "$dir/summarize.py" .temp/flatmap-trials.csv

The worker checks every element and the output length before timing.
Two warmup pairs precede twelve measured pairs in alternating order.
Each batch consumes and checks the final element of each nonempty output.
The [summary](summary.csv) reports median nanoseconds and managed bytes per
call from the [samples](samples.csv). A speedup above one favors the new
runtime. The driver disables tiered compilation. This benchmark only
applies to generated calls that still reach ArrayIntrinsics.FlatMap.
