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

[The score](plato/topology.plato) implements the sequencer, grid edits,
shuffle, pitch, timing and envelopes. [The surface](plato/surface.plato)
builds and projects the mesh, sorts faces by depth, styles each face and
marker, and picks notes. Both compile against Plato's foundation tier.
JavaScript binds the DOM, submits Canvas and Web Audio commands, and provides
timers. Timing may drift under load.

Run the interpreter laws from the repository root with

```
dotnet run --project src/Plato.CLI -c Release -- run stdlib/foundation demos/musical-topology/plato demos/musical-topology/laws --laws --filter=Law_Topology
```

Run `node --test test.cjs` in this directory. To rebuild topology.g.js, set
up the [compiler](../../README.md), install the existing toolchain with
`npm ci --prefix ../typescript/geometry-samples`, then run `node generate.mjs`.
Pass a prebuilt Plato.CLI.dll path as the optional first argument.
