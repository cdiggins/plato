// Compiles plato/ to WGSL and TypeScript, with the numbers and vectors of the ray tracer. Build the command line tool first:
//   dotnet build ../../src/Plato.CLI -c Release
import { execFileSync } from 'node:child_process';
import { copyFileSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const path = p => fileURLToPath(new URL(p, import.meta.url));
// The tool takes folders, and the ray tracer's has more than its core.
const sources = path('.work');
rmSync(sources, { recursive: true, force: true });
mkdirSync(sources);
copyFileSync(path('../webgpu-raytracer/plato/core.plato'), path('.work/core.plato'));
for (const file of readdirSync(path('plato'))) copyFileSync(path(`plato/${file}`), path(`.work/${file}`));
for (const target of ['--wgsl', '--typescript'])
    execFileSync('dotnet', [path('../../src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll'), sources, `--out=${path('generated')}`, target],
        { stdio: ['ignore', 'ignore', 'inherit'] });

// The writer lists what it could not write at the end of the file, without failing.
const notEmitted = readFileSync(path('generated/plato.wgsl'), 'utf8').split('// Not emitted:')[1]?.trim();
if (notEmitted) throw new Error(`These have no WGSL:\n${notEmitted}`);

// The writer leaves the element types of arrays open, which TypeScript rejects.
const library = path('generated/plato.g.ts');
writeFileSync(library, '// @ts-nocheck\n' + readFileSync(library, 'utf8'));
