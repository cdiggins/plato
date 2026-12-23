"""Compare generated forward libraries against two array runtimes and the complete optimizer."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE.parent))
from kernels.run import RECIPES, ROOT, execute, report, sha

NAMES = ("no-loops", "candidate", "optimized")


def measure(work, repeats, rounds, scale):
    expected = {}
    samples = []
    os.environ["DOTNET_TieredCompilation"] = "0"
    for repeat in range(repeats):
        for name in (NAMES if repeat % 2 == 0 else NAMES[::-1]):
            folder = work / name
            path = folder / f"samples-{repeat}.jsonl"
            execute(["dotnet", folder / "bin/Release/net8.0/Kernel.dll", str(rounds), str(scale)], path)
            seen = set()
            for line in path.read_text().splitlines():
                r = json.loads(line)
                key = r["name"], r["size"]
                row = key + (r["round"],)
                reference = r["calls"], r["reference"]
                if row in seen or expected.setdefault(key, reference) != reference:
                    raise ValueError(f"Duplicate or inconsistent sample in {path}: {row}")
                seen.add(row)
                samples.append(dict(recipe=name, process=repeat, **r))
            if len(expected) != 16 or seen != {k + (i,) for k in expected for i in range(rounds)}:
                raise ValueError(f"Incomplete cases in {path}")
    report(work, samples, NAMES)
    print(work / "summary.csv", flush=True)


def prepare(work, cli, baseline):
    for d in ("docs", "tools", "graphics", "old", "new", *NAMES):
        (work / d).mkdir()
    for tool in ("dotnet-build-record.ps1", "gate-timing.ps1", "record-csharp-build-errors.py", "gen-status-report.py"):
        shutil.copy(ROOT / "tools" / tool, work / "tools")
    for path in (ROOT / "stdlib/graphics").glob("color-spaces*.plato"):
        shutil.copy(path, work / "graphics")

    # Compare a single runtime file. Both baseline builds use the same old implementation.
    for file in (ROOT / "src/Plato.Intrinsics").iterdir():
        if file.suffix in {".cs", ".projitems"}:
            shutil.copy(file, work / "new")
            shutil.copy(file, work / "old")
    source = "src/Plato.Intrinsics/ArrayIntrinsics.cs"
    old = subprocess.check_output(["git", "show", f"{baseline}:{source}"], cwd=ROOT)
    (work / "old/ArrayIntrinsics.cs").write_bytes(old)

    manifest = dict(baseline=baseline, sdk=subprocess.check_output(["dotnet", "--version"], text=True).strip(),
                    compiler={p.name: sha(p) for p in cli.parent.glob("*.dll")},
                    worker=sha(HERE / "Program.cs"), recipes={})
    for name, recipe in (("no-loops", "no-loops"), ("optimized", "full")):
        flags = ["--profile=cpu64i32", "--csharp-style=extensions", *RECIPES[recipe]]
        log = work / f"{name}.log"
        execute(["dotnet", cli, ROOT / "stdlib/foundation", ROOT / "stdlib/geometry",
                 work / "graphics", f"--out={work / name}", *flags], log)
        if "DEGRADED bodies" in log.read_text(errors="replace"):
            raise RuntimeError(f"Degraded generation, see {log}")
        manifest["recipes"][name] = dict(flags=flags)
    for file in (work / "no-loops").glob("*.g.cs"):
        shutil.copy(file, work / "candidate")
    manifest["recipes"]["candidate"] = dict(manifest["recipes"]["no-loops"])
    for source, marker in (("Extensions", "values.Reduce("), ("SolidsCsg", "planes.Reduce(")):
        if marker not in (work / f"no-loops/{source}.g.cs").read_text(encoding="utf-8"):
            raise RuntimeError(f"Recheck runtime coverage in {source}.g.cs. Missing {marker}")

    template = (HERE.parent / "kernels/Kernel.csproj.in").read_text()
    for name in NAMES:
        runtime = "new" if name == "candidate" else "old"
        folder = work / name
        shutil.copy(HERE / "Program.cs", folder)
        project = template.replace("../../../src/Plato.Intrinsics/", f"../{runtime}/")
        if project == template:
            raise RuntimeError("Update the runtime import for the new project template")
        (folder / "Kernel.csproj").write_text(project)
        print("Building", name, flush=True)
        execute(["powershell", "-ExecutionPolicy", "Bypass", "-File", work / "tools/dotnet-build-record.ps1",
                 "-Project", f"{name}/Kernel.csproj", "-TargetName", name], work / f"{name}-build.log")
        manifest["recipes"][name].update(runtime=sha(work / runtime / "ArrayIntrinsics.cs"),
                                         dll=sha(folder / "bin/Release/net8.0/Kernel.dll"))
    return manifest


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--baseline", default="9c0a413d", help="Git revision providing ArrayIntrinsics.cs")
    parser.add_argument("--cli", type=Path, default=ROOT / "src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll")
    parser.add_argument("--quick", action="store_true")
    args = parser.parse_args()
    if not args.cli.is_file():
        parser.error("Build the Release CLI or specify --cli")
    root = ROOT / ".temp/libraries"
    root.mkdir(parents=True, exist_ok=True)
    work = Path(tempfile.mkdtemp(dir=root))
    print(work, flush=True)
    manifest = prepare(work, args.cli.resolve(), args.baseline)
    settings = (1, 3, 1) if args.quick else (4, 9, 4)
    manifest.update(repeats=settings[0], rounds=settings[1], scale=settings[2], tiered=False)
    (work / "manifest.json").write_text(json.dumps(manifest, indent=2))
    measure(work, *settings)


if __name__ == "__main__":
    main()
