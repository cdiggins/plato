// Compiles plato/ to WGSL and TypeScript. Build the command line tool first:
//   dotnet build ../../src/Plato.CLI -c Release
import { execFileSync } from 'node:child_process';
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const path = p => fileURLToPath(new URL(p, import.meta.url));
for (const target of ['--wgsl', '--typescript'])
    execFileSync('dotnet', [path('../../src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll'), path('plato'), `--out=${path('generated')}`, target],
        { stdio: ['ignore', 'ignore', 'inherit'] });

// The writer leaves the element types of arrays open, which TypeScript rejects.
const library = path('generated/plato.g.ts');
writeFileSync(library, '// @ts-nocheck\n' + readFileSync(library, 'utf8'));
