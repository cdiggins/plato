import { build } from '../webgl/node_modules/esbuild/lib/main.js';
import { writeFileSync } from 'node:fs';

await build({entryPoints:['test.js'],bundle:true,platform:'node',format:'esm',outfile:'../../.temp/pulse/test.mjs'});
await import('../../.temp/pulse/test.mjs');

const result = await build({entryPoints:['main.js'],bundle:true,write:false,minify:true,
    format:'iife',banner:{js:'"use strict";'}});
writeFileSync('index.html',`<!doctype html>
<html lang="en"><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>Pulse · Plato UI</title>
<style>
body{margin:0;background:#0e101a;display:grid;place-items:center;min-height:100dvh}
canvas{width:min(100vw,162.16dvh,1500px);aspect-ratio:1200/740;touch-action:none}
</style>
<canvas aria-label="Pulse. Nine interactive Plato component and motion studies."></canvas>
<script>${result.outputFiles[0].text}</script></html>`);
