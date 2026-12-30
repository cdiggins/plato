# WebGPU ray marcher

A ray marcher written in Plato: the solids, the loop that follows each ray, the shadows, the reflections and the light. The same source becomes WGSL, which draws the picture on the GPU, and TypeScript, which checks it on the CPU.

![Three drops above a stone, a twisted tower and two linked rings](picture.jpg)

Drag to turn, and scroll or pinch to zoom. The arrow keys, plus and minus do the same. The panel melts the drops into the stone and into one another, twists the tower, polishes the floor and moves the sun. While something moves, the page draws as many pixels as the GPU has time for. When everything is still, it draws them all, and with four samples each if it can.

```bat
dotnet build ..\..\src\Plato.CLI -c Release
npm install
npm run generate
npm start
```

Then open http://localhost:5178. `generated/` is committed, so the first and third commands are needed only after a change to `plato/` or to the ray tracer's `core.plato`.

## How it works

A solid is a function that gives the distance from any point to its surface, negative inside. Nothing is closer than that distance, so a ray can step that far without passing through anything, and steps until the distance is nearly zero. This is sphere tracing, of Hart (1996).

| Part | Source | Runs as |
|---|---|---|
| Solids, their colors, and how they combine | [scene.plato](plato/scene.plato) | WGSL, and TypeScript for the check |
| Rays, shadows, normals, reflections, sky and light | [marcher.plato](plato/marcher.plato) | WGSL, and TypeScript for the check |
| Numbers and vectors | the ray tracer's [core.plato](../webgpu-raytracer/plato/core.plato) | Both |
| Bindings and entry points | [shell.wgsl](shell.wgsl) | WGSL, by hand |
| Page, camera and GPU calls | [main.ts](main.ts), [camera.ts](camera.ts), [marcher.ts](marcher.ts) | TypeScript, by hand |

The marcher asks the scene one question, `SurfaceAt`: how far the nearest surface is from a point, and what it is made of. To draw something else, change that function in `scene.plato`, and keep the fields of `Scene` that hold the camera and the sun. Two things to know when you do:

- **A distance may be too small, but never too large.** Too small costs steps, and too large lets rays through the surface. Twisting a solid stretches space, so `ToTower` divides by how much. `npm run check` tests this over many random points.
- **`SurfaceAt` runs up to hundreds of times for each pixel.** Work that is the same for the whole picture, such as where the drops are, belongs in the `Scene` record, which the page fills once for a frame.

## Checks

- `npm run check` runs the generated TypeScript in Node. It tests that the distances are safe to step by, that rays pass through nothing, and that shadows and corners are dark where they should be.
- `npm run typecheck` checks the handwritten TypeScript.
- `await rayMarcher.compare()` in the browser's console draws a small picture with both the WGSL and the TypeScript, and counts the pixels that differ by more than 2 of 255. A few may, at the edges of solids, because the GPU has 32-bit numbers and TypeScript 64-bit ones.

## Compared with the path tracer

The [path tracer](../webgpu-raytracer/README.md) follows many random rays through triangles, and its picture starts noisy and becomes exact. The marcher follows one ray for each sample, and its picture has no noise, but soft shadows, dark corners and the light of the sky are approximations. Shapes that melt or twist are a line of arithmetic here, where triangles would have to be rebuilt for each frame.
