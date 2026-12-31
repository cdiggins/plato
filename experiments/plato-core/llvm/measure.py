"""Time rebuilds after one edit: the bootstrapped compiler against the C# one, both through the same opt, llc and linker.
The bootstrapped one is also timed through its C++ and cl.

Run it in a C++17 developer shell. The program is generated: units of two functions with a record, a loop, a choice and
integer arithmetic, all of which both compilers take. Each round edits one constant. The paths take turns.

"Before LLVM" is Plato's own time. For the C# compiler it leaves out printing the IR, which its report counts with LLVM. The
C# compiler also reads core.plato and checks the full language, but compiles only the functions that an edit reaches.
The bootstrapped one compiles the whole program again as one module.
"""
import argparse
import json
import shutil
import statistics
import subprocess
import time
from pathlib import Path

from tools import compile_ir

ROOT = Path(__file__).resolve().parents[3]


def program(units, edit):
    """The edit changes one constant of the middle unit."""
    lines = ["type Pair { X: Integer; Y: Integer; }", "library Work", "{"]
    for i in range(units):
        k = i + 3 + (1000 + edit if i == units // 2 else 0)
        lines += [f"    Mix{i}(p: Pair): Integer => p.X * {k} + (p.X <= p.Y ? p.Y : p.X - {i});",
                  f"    Loop{i}(a: Integer, b: Integer): Integer", "    {", f"        var total = a + {i};", "        var j = 1;",
                  "        while (j <= b)", "        {", f"            total = total * 31 + Mix{i}(Pair(total, j));",
                  "            j = j + 1;", "        }", "        return total;", "    }"]
    return "\n".join([*lines, "}", ""])


class Bootstrapped:
    """Compiles, runs LLVM and links. A kept compiler answers requests, and otherwise each build starts one."""

    def __init__(self, exe, folder, units, kept, cpp=False):
        self.exe, self.folder, self.units, self.cpp = exe, folder, units, cpp
        folder.mkdir(parents=True)
        self.process = subprocess.Popen([exe, "--serve"], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True) if kept else None

    def build(self, text):
        source, output, obj = (self.folder / f"work{s}" for s in (".plato", ".cpp" if self.cpp else ".ll", ".obj"))
        start = time.perf_counter()
        source.write_text(text, encoding="utf8")
        if self.process:
            self.process.stdin.write(f"{source}\t{output}\n")
            self.process.stdin.flush()
            answer = self.process.stdout.readline()
            if not answer.startswith("ok "):
                raise RuntimeError(answer)
        else:
            subprocess.run([self.exe, source, output], check=True)
        plato = time.perf_counter()
        if self.cpp:
            self.run("cl", "/nologo", "/O2", "/EHsc", "/std:c++17", "/bigobj", "/LD", "work.cpp")
        else:
            compile_ir(output, obj)
            (self.folder / "link.rsp").write_text("\n".join(f"/export:CoreFn{i}" for i in range(2 * self.units)))
            self.run("link", "/nologo", "/dll", "/noentry", "/opt:ref", "/incremental:no", "/out:work.dll", "work.obj", "@link.rsp")
        end = time.perf_counter()
        return end - start, plato - start, end - plato

    def run(self, *command):
        subprocess.run(command, cwd=self.folder, check=True, stdout=subprocess.DEVNULL)

    def close(self):
        if self.process:
            self.process.stdin.close()
            self.process.wait(10)


class Managed:
    """The C# compiler of tools/benchmarks/native, with its function cache. A kept one watches the folder."""

    def __init__(self, dll, folder, units, kept):
        self.source = folder / "source"
        self.source.mkdir(parents=True)
        shutil.copy(ROOT / "tools/benchmarks/native/programs/core.plato", self.source)
        roots = ",".join(f"Mix{i},Loop{i}" for i in range(units))
        self.command = ["dotnet", dll, "build", self.source, "--roots=" + roots, f"--cache={folder / 'cache'}", "--json", "--passes=O2"]
        self.kept, self.process = kept, None

    def build(self, text):
        start = time.perf_counter()
        (self.source / "work.plato").write_text(text, encoding="utf8")
        if self.kept:
            if not self.process:
                self.process = subprocess.Popen([*self.command, "--watch"], stdout=subprocess.PIPE, text=True)
            line = self.process.stdout.readline()
        else:
            line = subprocess.run(self.command, check=True, capture_output=True, text=True).stdout
        end = time.perf_counter()
        report = json.loads(line)
        # A kept compiler has no start. What is left of the whole time is the wait of its folder watch for the files to be still.
        plato = sum(report[part] for part in ("Start", "Read", "Check", "Lower", "Keys"))
        return end - start, plato, report["Compile"] + report["Link"]

    def close(self):
        if self.process:
            self.process.kill()
            self.process.wait(10)


def measure(exe, dll, folder, units, rounds):
    paths = {"C#": Managed(dll, folder / "managed", units, False), "C#, kept": Managed(dll, folder / "managed-kept", units, True),
             "bootstrapped": Bootstrapped(exe, folder / "boot", units, False),
             "bootstrapped, kept": Bootstrapped(exe, folder / "boot-kept", units, True),
             "same, through C++": Bootstrapped(exe, folder / "boot-cpp", units, True, cpp=True)}
    times = {name: [] for name in paths}
    try:
        # The first build of each is clean, and starts the kept ones. It is not counted.
        for edit in range(rounds + 1):
            names = list(paths) if edit % 2 else list(reversed(paths))
            for name in names:
                result = paths[name].build(program(units, edit))
                if edit:
                    times[name].append(result)
    finally:
        for path in paths.values():
            path.close()
    for name, results in times.items():
        shown = [f"{statistics.median(v) * 1000:7.0f} ({min(v) * 1000:.0f} to {max(v) * 1000:.0f})" for v in zip(*results)]
        print(f"{2 * units:5} functions | {name:19} | all {shown[0]:24} | before LLVM {shown[1]:22} | LLVM and link {shown[2]}", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("compiler", type=Path, help="corellvm.exe, as build.py makes it")
    parser.add_argument("managed", type=Path, help="Plato.NativeBenchmarks.dll")
    parser.add_argument("work", type=Path, help="a new folder for the builds")
    parser.add_argument("--units", type=int, nargs="+", default=[5, 50, 200])
    parser.add_argument("--rounds", type=int, default=5)
    args = parser.parse_args()
    print("Milliseconds after one edit, median and range")
    for count in args.units:
        measure(args.compiler.resolve(), args.managed.resolve(), args.work.resolve() / str(count), count, args.rounds)
