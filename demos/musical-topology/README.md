# Musical Topology

Open [index.html](index.html) directly in a browser. Select a surface and
press **Play loop**. Tap the surface to audition a pitch, drag to rotate,
or edit the 16 eighth notes in the grid. **View Plato** shows the source.

- **Möbius strip** mirrors the seven pitch lanes on alternate laps.
  This models the reversal of the transverse coordinate at the seam.
- **Torus** pairs a 16-step loop with a bass pulse every six steps.
  The pulse returns to the first step every three laps.
- **Trefoil** uses the three lobes as inspiration for a three-voice canon.
  The second and third parts trail by four and eight steps and play in
  different octaves. The tube is a circular sweep in the radial-height plane.

[Plato](plato/topology.plato) computes the surface coordinates and pitch
inversion. The JavaScript host handles projection, mesh drawing, timing and
Web Audio. Timing uses the browser clock and may drift under load.

Run `node --test test.cjs` in this directory. To rebuild topology.g.js, set
up the [compiler](../../README.md), install the existing toolchain with
`npm ci --prefix ../typescript/geometry-samples`, then run `node generate.mjs`.
Pass a prebuilt Plato.CLI.dll path as the optional first argument.
