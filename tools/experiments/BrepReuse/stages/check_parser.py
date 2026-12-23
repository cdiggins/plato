"""Compare startup-independent parser output on the corpus and syntax boundaries."""
from contextlib import ExitStack
import json
import os
from statistics import median
import shutil
import subprocess

from build import here
from measure import inputs, sha
from report import write
from separators import trial, assembly, original, workers

header = """ISO-10303-21;
HEADER;
FILE_DESCRIPTION(('a,b'),'1');
FILE_NAME('file','',(''),(''),'','','');
FILE_SCHEMA(('AP242'));
ENDSEC;
DATA;
"""


def fixtures(folder):
    for i, body in enumerate(("", ",", ",1", "1,", "1,,2", "1.,  \n 2.", "1,/*,*/2", "'a,b','c'',d'",
                              "((1,2),(),(3,4))", "LENGTH_MEASURE(2.),#1,$,*", "1,;", "1,(", "'truncated,")):
        path = folder / f"boundary-{i}.step"
        suffix = ");\nENDSEC;\nEND-ISO-10303-21;\n" if i < 11 else ""
        path.write_text(header + "#1=POINT(" + body + suffix, encoding="ascii")
        yield path


def check():
    folder = trial / "checker"
    folder.mkdir(exist_ok=True)
    shutil.copy(here / "CheckParser.cs", folder)
    template = (here / "Stages.csproj.in").read_text()
    start, end = template.index("<HostBin>"), template.index("</HostBin>")
    (folder / "Check.csproj").write_text(template[:start] +
        "<AllowUnsafeBlocks>true</AllowUnsafeBlocks>\n    <HostBin>../worker-control" + template[end:])
    subprocess.run(["powershell", "-ExecutionPolicy", "Bypass", "-File",
                    trial / "tools/dotnet-build-record.ps1", "-Project", "checker/Check.csproj",
                    "-TargetName", "parser-check"], check=True)
    corpus = [path for _, path, _ in inputs()]
    paths = corpus + list(fixtures(folder))
    reference = None
    for index, binary in enumerate((original, *workers())):
        destination = trial / f"compare-{index}"
        shutil.copytree(folder / "bin/Release/net8.0", destination, dirs_exist_ok=True)
        shutil.copy(binary / assembly, destination)
        if sha(destination / assembly) != sha(binary / assembly):
            raise ValueError("Parser identity changed")
        result = subprocess.run(["dotnet", destination / "Check.dll"], text=True, encoding="utf8",
                                input="".join(f"{p}\n" for p in paths), stdout=subprocess.PIPE, check=True)
        rows = result.stdout.splitlines()
        if len(rows) != len(paths) or any(int(row.split()[0]) == 0 for row in rows[:len(corpus)]):
            raise ValueError("Incomplete parse")
        if any(int(row.split()[0]) != 1 for row in rows[len(corpus):len(corpus) + 10]):
            raise ValueError("Expected complete list fixtures")
        if any(int(row.split()[1]) == 0 for row in rows[-3:]):
            raise ValueError("Expected diagnostics on incomplete fixtures")
        if reference is None:
            reference = rows
        elif reference != rows:
            raise ValueError(f"Different parser output at positions {[i for i, pair in enumerate(zip(reference, rows)) if pair[0] != pair[1]]}")
    print(f"Package and both builds agree on {len(corpus)} files and {len(paths) - len(corpus)} fixtures")
    return [int(row.split()[0]) for row in reference[:len(corpus)]]


def repeat(counts):
    env = dict(os.environ, DOTNET_PROCESSOR_COUNT="1", DOTNET_TieredCompilation="0")
    rows = []
    with ExitStack() as stack:
        processes = [stack.enter_context(subprocess.Popen(
            ["dotnet", trial / f"compare-{k}" / "Check.dll", "--time"],
            stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding="utf8", env=env))
            for k in (1, 2)]
        for index, (i, path, _) in enumerate(inputs()):
            first = 1 - index % 2
            for mode in (first, 1 - first):
                proc = processes[mode]
                proc.stdin.write(f"{path}\n")
                proc.stdin.flush()
                r = json.loads(proc.stdout.readline())
                if r["count"] != counts[index] or len(r["times"]) != 9 or min(r["times"]) <= 0:
                    raise ValueError(f"Invalid timing for {i}")
                rows.append(dict(id=i, first=first, mode=mode, medianMs=median(r["times"]),
                                 **{f"ms{k}": v for k, v in enumerate(r["times"])}))
    write("repeat.csv", rows, trial)
    for mode in (0, 1):
        print("Mode", mode, "sum of medians", sum(r["medianMs"] for r in rows if r["mode"] == mode))


if __name__ == "__main__":
    repeat(check())
