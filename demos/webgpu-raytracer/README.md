# WebGPU ray tracer

A path tracer written in Plato. The same source becomes WGSL, which traces the picture on the GPU, and TypeScript, which builds the scene on the CPU and checks the GPU's result.

![The finished picture](picture.jpg)

The picture refines for as long as nothing changes. To change it:

- **Camera**: drag to turn, right-drag or Shift-drag to move, scroll or pinch to zoom. The arrow keys, plus and minus do the same.
- **Objects**: click one to focus on it, then set its material, colour and roughness in the panel.
- **Light and lens**: the panel moves the sun, which reddens near the horizon, and sets its size, the blur and the field of view.

While something changes, a slower GPU draws fewer pixels, to keep up. *Save picture* saves what is shown, and *Reset* puts everything back.

```bat
dotnet build ..\..\src\Plato.CLI -c Release
npm install
npm run generate
npm start
```

Then open http://localhost:5176. `generated/` is committed, so the first and third commands are needed only after a change to `plato/`. `npm run one-file` packs the page into `dist/plato-ray-tracer.html`, which opens without a server.

## What runs where

| Part | Source | Runs as |
|---|---|---|
| Shapes, triangles, and the tree that finds them | [scene.plato](plato/scene.plato) | TypeScript |
| Camera, sun and sky, random numbers, intersection, materials | [tracer.plato](plato/tracer.plato) | WGSL, and TypeScript for the check and to find what was clicked |
| Buffer bindings and entry points | [shell.wgsl](shell.wgsl) | WGSL, by hand |
| Page, controls, choice of shapes, GPU calls | the `.ts` files | TypeScript, by hand |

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

The two processors gave colours within 1% of each other for all but 11 of 14,400 pixels on the Intel GPU and 7 on the NVIDIA one, with the fixed light the demo had then. With its adjustable light the Intel GPU differs on 7. The rest are paths that 32-bit and 64-bit arithmetic send different ways.

## Tried: a wavefront

A wavefront traces every path for one bounce, packs the living ones together, and goes on, so that no thread waits for a path that has ended. It was built three ways on 2026-12-28, each giving the same picture bit for bit, and none was faster. Milliseconds for one sample per pixel at 1920 × 1080, taken in turns on a busy machine:

| Way | Intel integrated | RTX 4070 Laptop |
|---|---|---|
| Whole paths, as here | 33 | 13.9 |
| Two bounces, one packing, then the rest | 41 | 14.2 |
| One pass for each bounce | 53 | 15.8 |
| Separate passes to trace, shade and trace shadows | 62 | 19.4 |

Of all paths, 88% are alive after one bounce and 23% after two, so packing comes when little work is left, and does not pay for carrying each path through memory. With every object made of glass the order was the same on the RTX 4070. Longer paths or costlier materials could change this.

## Limits

The brightness of a sample is capped at 8, which removes bright specks and loses some of the light focused by glass. The tree cannot be updated, so the objects stay where they are.
