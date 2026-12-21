# Integration rehearsal after the geometry and CLI repairs

**20 December 2026.** The combined compiler and library passed both the shared law suite
and the additional tests from the newer branch. This supports reviewing the combined
sources for integration. The [STEP comparison](plato-brep-fresh-validation-2026-12-20.md)
tested the candidate compiler separately against the consumer's pinned compiler.

## What changed since the [preflight](plato-integration-preflight-2026-12-20.md)

The comparison used local main at `b5bf6813` and `cpp-opt` at `fda48a51`. It excluded
uncommitted edits and the separate optimizer snapshot. The [new-directory fix](../../tracker/issues/compiler-505.md)
merged into the newer CLI with exactly one line added to its generation command.
The [geometry repairs](../../tracker/issues/stdlib-581.md) and their tests applied cleanly.
No new conflict appeared in the source, guides, issue files or generated backlog.

Git 2.47.1 reported one conflict in `tracker/DONE.md`. Both histories had prepended
closures. Keeping the five December rows from main ahead of the full candidate log
preserved both histories. Rebuilding the backlog in an isolated export reproduced its
bytes exactly. The resolved tree fingerprint was
`e6ef74729cdb7e3ecbe9d1b4c5dba398833595ba`. Only temporary Git objects were used.
There is no merge commit. These results apply to the stated revisions.

## Checks run on the combined sources

| Check | Result | Seconds |
|---|---|---:|
| Recorded Release build of the merged CLI | Passed with 37 warnings and no errors | 14.7 |
| [CLI behavior check](../../tools/check-cli-behavior.py) | All 27 cases passed, including creating an absent directory and writing generated C# and documentation | 11.5 |
| All merged laws | 237 passed, zero interpreter/C# mismatches | 27.3 |
| Shared suite run separately | 191 passed, zero interpreter/C# mismatches | 40.8 |

The complete run included seven array filter laws and 39 byte manipulation laws.
The second run excluded only those two additional test files, retaining the combined
implementation. Both used the default compiler optimizations, `cpu64`, seed 42, up to
25 trials per law and a three-second per-law budget. No registered witnesses ran.
These are sampled checks on a shared machine. The elapsed times do not establish a
performance difference. Neither the C++ backend nor the STEP mesher ran in this exercise.

## Reproduce from the Plato root

Use PowerShell with Python 3.11+, Git, tar, the .NET 10.0.400 SDK and the .NET 8 runtime.
The local repositories must contain the revisions below. Adjust the SDK repository
path if needed. This example exports only the files needed for the gates. It resolves
the log in the exported files and leaves the real Git index and branches untouched.

```powershell
$scratch = Join-Path $PWD ('.temp/rehearsal-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch -Force | Out-Null
@'
import os, pathlib, subprocess as sp, sys, tempfile
work = pathlib.Path(sys.argv[1])
root = work / 'src/candidate'
root.mkdir(parents=True)
with tempfile.TemporaryDirectory(dir=work) as objects:
    env = dict(os.environ, GIT_OBJECT_DIRECTORY=objects,
               GIT_ALTERNATE_OBJECT_DIRECTORIES=str(pathlib.Path('.git/objects').resolve()))
    def git(*args):
        return sp.check_output(['git', *args], env=env)
    a, b = 'b5bf6813', 'fda48a51'
    r = sp.run(['git', 'merge-tree', '--write-tree', '--name-only', a, b],
               env=env, stdout=sp.PIPE, text=True)
    paths = r.stdout.split('\n\n')[0].splitlines()
    if r.returncode != 1 or paths[1:] != ['tracker/DONE.md']:
        raise SystemExit('Unexpected conflict set. Review the merge output.')
    tree = paths[0]
    git('archive', '--format=tar', '-o', str(work/'plato.tar'), tree, 'src', 'writers',
        'stdlib', 'tracker', 'tools', 'Directory.Build.props', 'docs/status-report-snapshot.json')
    sp.run(['tar', '-xf', work/'plato.tar', '-C', root], check=True)
    main = git('show', a + ':tracker/DONE.md')
    other = git('show', b + ':tracker/DONE.md')
    rows = b''.join(x for x in main.splitlines(True) if x.startswith(b'- 2026-12-20 '))
    if main.replace(rows, b'') != git('show', '7f13bad9:tracker/DONE.md'):
        raise SystemExit('Unexpected history in main')
    log = other.replace(b'- 2026-11-28 ', rows + b'- 2026-11-28 ', 1)
    if not rows or log.count(rows) != 1 or log.replace(rows, b'') != other:
        raise SystemExit('Could not preserve both logs')
    done = root/'tracker/DONE.md'
    if b'\r\n' in done.read_bytes():
        log = log.replace(b'\r\n', b'\n').replace(b'\n', b'\r\n')
    done.write_bytes(log)
    index = root/'tracker/BACKLOG.md'
    before = index.read_bytes()
    sp.run([sys.executable, 'tools/track.py', 'index'], cwd=root, check=True)
    if before != index.read_bytes():
        raise SystemExit('Merged backlog differs from the regenerated index')
    parser = git('rev-parse', tree + ':parakeet').decode().strip()
    (root/'parakeet').mkdir()
    for repo, dest, rev, paths in [
        ('parakeet', root/'parakeet', parser, []),
        ('../plato-brep/deps/ara3d-sdk', work, '98a90590',
         ['Directory.Build.props', 'src/Ara3D.Utils', 'src/Ara3D.Logging'])]:
        prefix = ['--prefix=ara3d-sdk/'] if dest == work else []
        sp.run(['git', '-C', repo, 'archive', '--format=tar', *prefix,
                '-o', str(work/'dependency.tar'), rev, *paths], check=True)
        sp.run(['tar', '-xf', work/'dependency.tar', '-C', dest], check=True)
'@ | python - $scratch
if ($LASTEXITCODE) { throw 'Source export failed' }
Push-Location "$scratch/src/candidate"
try {
    powershell -File tools/dotnet-build-record.ps1 -Project src/Plato.CLI/Plato.CLI.csproj -TargetName integration-cli
    if ($LASTEXITCODE) { throw 'Build failed' }
    python tools/check-cli-behavior.py
    if ($LASTEXITCODE) { throw 'CLI behavior changed' }
    $cli = 'src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll'
    $lawArgs = @('run','stdlib/foundation','stdlib/geometry','stdlib/graphics','stdlib/tests',
                 '--laws','--profile=cpu64','--differential','--seed=42','--trials=25','--budget=3')
    dotnet $cli @lawArgs
    if ($LASTEXITCODE) { throw 'Merged laws failed' }
    dotnet $cli @lawArgs --exclude=array-filter.laws.plato --exclude=bytes.laws.plato
    if ($LASTEXITCODE) { throw 'Shared laws failed' }
} finally {
    Pop-Location
}
```

Check the reported law counts and mismatch totals as well as the exit codes. The
recorder writes its build log under the exported tree's `.temp/csharp-build-logs/`.
The parser revision from the merged tree was `95b56ea4`. Its relative project references
require the SDK sources in the layout above. Plato itself consumed `Ara3D.SDK.Core` 1.6.1.
