# Sculpting Sound

Open [index.html](index.html) in a browser. Press **Play sound** and rotate
the sculpture by dragging it or focusing the canvas and pressing arrow keys.
Change shape, thickness and blend radius. Move the yellow scan line using
**Slice height**. A slice that misses the object produces silence.

[sculpt.plato](plato/sculpt.plato) defines distance fields for a sphere,
a ring and a rounded box, plus a smooth minimum for joining solids.
The same Plato source composes the fields, rotates coordinates, traces
orthographic rays and shades surfaces using finite-difference normals.

The same field determines solid depth at each horizontal position along
the yellow line. Plato removes the average, then converts this waveform
through [shared signal functions](../sound-lab/signals) to Fourier coefficients for Web Audio, limiting harmonics below Nyquist.
Playback pitch sets how often the scan repeats. This is geometric synthesis,
not a simulation of the object's acoustic resonance.

The browser bundle is generated from the demo, shared signals and the
shipping foundation tier. JavaScript handles input, timers, Canvas and
Web Audio. Run `node --test test.cjs` here. To check the Plato laws, run

```sh
dotnet run --project ../../src/Plato.CLI -c Release -- run ../../stdlib/foundation plato ../sound-lab/signals laws --laws --filter=Law_Sculpt
```

To regenerate, set up the [Plato CLI](../../README.md),
run `npm ci --prefix ../typescript/geometry-samples` for the existing esbuild
dependency, then `node generate.mjs`. A path to a built Plato.CLI.dll is an
optional argument.
