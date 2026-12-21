# Chladni’s Playground

Open [index.html](index.html) directly. Choose a mode pair and press **Play tone**.
Drag the cyan driver or focus the plate and use the arrow keys. **Show field**
colors regions of opposite displacement. **Scatter sand** reruns the settling
experiment. Lower the volume before moving to higher frequencies.

[Plate](plato/plate.plato) computes the modal displacement and resonant
frequency of an ideal simply supported square. The two sine products have
the same frequency with their mode numbers swapped. A point driver weights
each product according to its amplitude at the driver location. At a common
node, the mode is silent.

The material presets use illustrative coefficients for thin sheets. Frequency
scales as the sum of the squared mode numbers divided by the squared edge
length in meters. Plato advances each grain with seeded hops biased toward
lower vibration. Plato also selects driver positions, colors the field,
produces drawing commands and calculates gain and pitch. JavaScript
forwards input, draws the output and plays a sine tone. The approximation omits
grain collisions, plate damping and additional modes at the same frequency.

## Development

Run `node --test test.cjs` here. From the repository root run the
[Plato laws](laws/plate-laws.plato) against the shipping foundation with
`dotnet run --project src/Plato.CLI -c Release -- run stdlib/foundation demos/chladni/plato demos/chladni/laws --laws --filter=Law_Chladni`.

To regenerate the checked-in browser bundle from this directory,
set up the [compiler](../../README.md), install the shared demo toolchain
with `npm ci --prefix ../typescript/geometry-samples`, then run
`node generate.mjs`. The optional first argument selects a prebuilt
Plato.CLI.dll.
