# WebGPU ray tracer

A path tracer written in Plato. The same source becomes WGSL, which traces the picture on the GPU, and TypeScript, which builds the scene on the CPU and checks the GPU's result.

![The finished picture](picture.jpg)

Drag to turn, scroll to zoom. The picture refines while the camera is still.

```bat
dotnet build ..\..\src\Plato.CLI -c Release
npm install
npm run generate
npm start
```

Then open http://localhost:5176. `generated/` is committed, so the first and third commands are needed only after a change to `plato/`.

## What runs where

| Part | Source | Runs as |
|---|---|---|
| Shapes, triangles, and the tree that finds them | [scene.plato](plato/scene.plato) | TypeScript |
| Camera, random numbers, intersection, materials, light | [tracer.plato](plato/tracer.plato) | WGSL, and TypeScript for the check |
| Buffer bindings and entry points | [shell.wgsl](shell.wgsl) | WGSL, by hand |
| Page, choice of shapes, GPU calls | the `.ts` files | TypeScript, by hand |

The tree is a bounding volume hierarchy split by the surface area heuristic. A GPU has no recursion and Plato has no mutable array to keep a stack in, so each node names the node to skip to when the ray misses its box. The tree is stored eight times, once for each combination of ray direction signs, so that every ray meets the nearer box first.

## Checks and timings

In the browser's console:

```js
await rayTracer.compare()            // the same samples on both processors
await rayTracer.time(1920, 1080)     // median GPU milliseconds for one sample per pixel
```

Measured on 2026-12-28 in Chrome 156, on a scene of 179,762 triangles, with about 3.2 rays per sample:

| GPU | One sample per pixel at 1920 × 1080 | Rays per second |
|---|---|---|
| NVIDIA RTX 4070 Laptop | 10 ms | 660 million |
| Intel integrated (Xe LPG) | 37 to 51 ms | 130 to 180 million |

The two processors gave colours within 1% of each other for all but 11 of 14,400 pixels on the Intel GPU and 7 on the NVIDIA one. The rest are paths that 32-bit and 64-bit arithmetic send different ways.

## Limits

The brightness of a sample is capped at 8, which removes bright specks and loses some of the light focused by glass. The tree cannot be updated, so nothing in the scene moves.
