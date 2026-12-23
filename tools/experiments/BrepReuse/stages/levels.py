"""Hold the column optimization fixed and vary remaining CasteljauPair calls."""
import sys

from columns import build, root
from paired_columns import compare
from measure import benchmark
from report import main

trial = root / ".temp/levels"


def specialize(library):
    columns = library / "Generated/BsplinePatches.g.cs"
    text = columns.read_text()
    if text.count(" && ColumnTrial.Enabled") != 1:
        raise ValueError("Expected switch in ColumnPairs")
    columns.write_text(text.replace(" && ColumnTrial.Enabled", ""))
    source = library / "Generated/Extensions.g.cs"
    text = source.read_text()
    signature = "public static HomogeneousPair CasteljauPair(this IReadOnlyList<HomogeneousPoint3D> row, Number t){"
    if text.count(signature) != 1:
        raise ValueError("Unexpected CasteljauPair signature")
    fast = """
            if (ColumnTrial.Enabled && row is HomogeneousPoint3D[] points
                && points.Length >= 3 && points.Length <= 32)
            {
                System.Span<HomogeneousPoint3D> level = stackalloc HomogeneousPoint3D[points.Length];
                System.MemoryExtensions.AsSpan(points).CopyTo(level);
                for (int count = level.Length; count > 2; count--)
                    for (int j = 0; j < count - 1; j++)
                        level[j] = level[j].Lerp(level[j + 1], t);
                return new HomogeneousPair(level[0], level[1]);
            }
"""
    source.write_text(text.replace(signature, signature + fast))


def corpus(enabled):
    directory = trial if enabled else trial / "control"
    directory.mkdir(exist_ok=True)
    assembly = trial / "generated/Ara3D.StepBrep/bin/Release/net8.0/Ara3D.StepBrep.dll"
    benchmark(trial / "worker", directory, assembly, enabled=enabled)
    main(directory)


if __name__ == "__main__":
    if not (trial / "worker").exists():
        build(trial, specialize)
    if sys.argv[1:] == ["--control"]:
        corpus(False)
    elif len(sys.argv) > 1:
        for model in sys.argv[1:]:
            compare(int(model), trial)
    else:
        corpus(True)
