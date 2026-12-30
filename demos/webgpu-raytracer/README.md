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
| Denoiser | [denoiser.plato](plato/denoiser.plato) | WGSL, and TypeScript for the check |
| What the denoiser is told about this scene | [triangle-guides.plato](plato/triangle-guides.plato) | WGSL, and TypeScript for the check |
| Buffer bindings and entry points | [shell.wgsl](shell.wgsl), [picture.wgsl](picture.wgsl), [denoiser.wgsl](denoiser.wgsl) | WGSL, by hand |
| Page, controls, choice of shapes, GPU calls | the `.ts` files | TypeScript, by hand |

The tree is a bounding volume hierarchy split by the surface area heuristic. A GPU has no recursion and Plato has no mutable array to keep a stack in, so each node names the node to skip to when the ray misses its box. The tree is stored eight times, once for each combination of ray direction signs, so that every ray meets the nearer box first.

## Glass and ceramic

- **Glass** is solid. A round piece of it is a strong lens, so what lies behind a ball or the knot appears flipped and squeezed.
- **Hollow glass** is a thin wall with air on both sides. A ray goes straight through or is reflected, so things behind it show in their places, and each wall adds its colour. The sun shines through it too, which gives light, coloured shadows. Solid glass focuses the sun instead, and only paths that happen to reach the sun find that light, so it takes more samples.
- **Ceramic** is matte under a clear glaze, which reflects about 4% of the light seen straight on and more at a slant. Its bumps are smooth noise in space. They turn the direction the surface faces and deepen the colour in the hollows, but do not move the surface: the outline stays round. The *Bumps* slider sets their depth and *Bump size* their width, taking a small ball as 84 mm across. Bumps narrower than a pixel cannot be seen one by one, and give a satin sheen. At such sizes 32-bit and 64-bit arithmetic place a point on different parts of a bump, so `compare()` finds many different pixels (1,086 of 14,400 at 0.025 mm) but the same mean brightness.

## The denoiser

![One sample, the same with the denoiser at the end of a turn, and the finished picture](denoised.jpg)

*Left: one sample per pixel. Middle: one new sample per pixel at the end of a turn of 24 frames, denoised. Right: 1,500 samples.*

It works in two steps, and *Remove noise* in the panel turns both off:

- **Keep old samples.** When the camera moves, each pixel looks up where the previous picture showed its surface, and starts from the samples there. Matte surfaces keep up to 32. Reflections move with the camera, so metal, glass and ceramic keep fewer the further the view turned. A change of light, lens, focus or material starts afresh.
- **Average over neighbours.** Five passes average 3 × 3 pixels that lie 1, 2, 4, 8 and 16 apart, on the same object. A neighbour counts less if its surface faces elsewhere, or if its brightness differs by more than the noise explains. As samples add up the noise falls, and so does the averaging.

Textures stay sharp because light and surface colour are averaged apart, and the colour only as far as the lens blurs it. What glass shows is averaged as far as the light is.

The table gives the error against the finished picture: the root mean square difference of the colours shown, on a scale of 0 to 255, at 640 × 360.

| Samples per pixel | Without | Denoised |
|---|---|---|
| 1 | 24.0 | 7.3 |
| 4 | 10.9 | 4.8 |
| 16 | 5.7 | 3.2 |
| 64 | 3.1 | 2.1 |
| 256 | 1.7 | 1.5 |
| 1, at the end of a turn | 24.0 | 6.7 |

At 1920 × 1080 on the RTX 4070 Laptop it adds 8.5 ms to a frame, and 2.3 ms more when the camera moves, beside 15 ms for a sample. On the Intel GPU the three take about 34 to 42, 8 to 10 and 36 to 45 ms. Both were measured on a busy machine.

What remains is mostly in glass and at the outlines of objects, where one pixel shows several surfaces. Turning fast leaves the texture a little soft.

### In another ray tracer

The denoiser knows nothing of triangles or materials, so another scene can use it as it is. It is `plato/denoiser.plato`, `denoiser.ts`, `denoiser.wgsl`, `picture.wgsl` and `gpu.ts`; from this demo it also needs `core.plato`, and the `Camera`, `Sight` and `ShownColor` of `tracer.plato`. [tracer.ts](tracer.ts) and [shell.wgsl](shell.wgsl) are an example of its use:

1. Compile the Plato files together with your own, and pass the WGSL and the layout file to `Denoiser.create`.
2. Put `picture.wgsl` between the library and your shader. It takes bind group 1 and leaves group 0 to you. It declares `camera`, so your shader must not.
3. To start a picture, call `begin`, then run a pass that calls `startPixel` for every pixel, with `toStart` in group 1. It takes a `Guide`, which says what surface is behind the pixel, and the surface's reach, which says how fast its reflections go stale (`Unmoving` for a matte one).
4. To add a sample, run a pass that calls `addSight` for every pixel, with `toAdd` in group 1. A pass that needs only `camera` takes `toSee`.
5. Call `denoise` in a compute pass, and `show`.

## Checks and timings

`npm run check-tree` checks that a ray finds triangles that lie on top of each other. The other checks run in the browser's console:

```js
await rayTracer.compare()            // the same samples on both processors, and insideOut, the triangles that face inward: should be 0
await rayTracer.time(1920, 1080)     // median GPU milliseconds of a sample, the denoiser, and a move of the camera
await rayTracer.quality()            // the error with and without the denoiser
```

Measured on 2026-12-28 in Chrome 156, before the denoiser, whose bookkeeping makes a sample about 8% slower, on a scene of 179,762 triangles, with about 3.2 rays per sample:

| GPU | One sample per pixel at 1920 × 1080 | Rays per second |
|---|---|---|
| NVIDIA RTX 4070 Laptop | 10 ms | 660 million |
| Intel integrated (Xe LPG) | 37 to 51 ms | 130 to 180 million |

The two processors gave colours within 1% of each other for all but 11 of 14,400 pixels on the Intel GPU and 7 on the NVIDIA one, with the fixed light the demo had then. With its adjustable light the Intel GPU differs on 7, and on 16 after denoising. The rest are paths that 32-bit and 64-bit arithmetic send different ways.

## Tried: a wavefront

A wavefront traces every path for one bounce, packs the living ones together, and goes on, so that no thread waits for a path that has ended. It was built three ways on 2026-12-28, each giving the same picture bit for bit, and none was faster. Milliseconds for one sample per pixel at 1920 × 1080, taken in turns on a busy machine:

| Way | Intel integrated | RTX 4070 Laptop |
|---|---|---|
| Whole paths, as here | 33 | 13.9 |
| Two bounces, one packing, then the rest | 41 | 14.2 |
| One pass for each bounce | 53 | 15.8 |
| Separate passes to trace, shade and trace shadows | 62 | 19.4 |

Of all paths, 88% are alive after one bounce and 23% after two, so packing comes when little work is left, and does not pay for carrying each path through memory. With every object made of glass the order was the same on the RTX 4070, but that was measured while a fault made the glass knot reflect like a mirror. Longer paths or costlier materials could change this.

## Limits

The brightness of a sample is capped at 8, which removes bright specks and loses some of the light focused by glass. The tree cannot be updated, so the objects stay where they are.
