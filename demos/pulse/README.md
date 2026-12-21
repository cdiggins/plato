# Pulse

Open [the standalone gallery](index.html) in a desktop browser. The tab title identifies
the active renderer. WebGPU draws a single batch of instanced shapes and text on one
canvas. A Canvas 2D fallback uses the same display list if WebGPU initialization fails.

- **Waves** — pause a ribbon and vary phase to separate the curves.
- **Sequencer** — toggle individual pads, adjust each row and change the tempo with
  the stepper. This is a visual rhythm study, with no audio output.
- **Levels** — move the baseline and compare the two ends of each meter.
- **Orbits** — shorten the trails to see the moving heads.
- **Ripple** — change skew to move the center of the pattern.
- **Pendulums** — increase frequency to watch the pendulums drift out of sync.

All tabs share the controls. Reset restores the default pattern, parameters and clock.
The design targets desktop pointer input and scales uniformly. There is no keyboard
navigation or per-control accessibility tree yet.

## Compose in Plato

[Gratify](https://github.com/ara3d/gratify) inspired the pure view, stable keys and
animated channels. [Parts](plato/ui.plato) return layers. Use `Over` for paint order,
`StackUI` to flatten repeated children and `Cell` or `RowAt` to divide available space.
For example, the following pair reuses the gallery's pause and reset actions.

```plato
Transport(s: PanelState, r: Region): Layer
    => s.Choice(r.Cell(0, 2, 10.0), 7, s.Slots[7].Target > 0.5 ? "Play" : "Pause", true)
        .Over(s.Choice(r.Cell(1, 2, 10.0), 8, "Reset", false));
```

[The model](plato/model.plato) reserves key zero for decoration. Give each active
hit region a unique positive slot. The last matching region wins. Pointer capture
keeps the original fader active outside its bounds. Each frame, hover, press and
value approach their targets independently. To add a new action, allocate a slot
in the model and handle it in `AdvanceUI`. [Gallery](plato/gallery.plato) assembles
the controls and [scenes](plato/scenes.plato) reads the animated values.

[The browser adapter](main.js) initializes with `OpenUI`, forwards position, phase
and elapsed seconds to `StepUI`, and hands `ViewUI().Items` to [the painter](paint.js).
The painter knows boxes, lines, labels and numbers. Browser font rasterization
supplies a cached texture atlas. Adding widgets needs no new JavaScript.

## Rebuild from the repository root

Use the [Plato setup](../../README.md#run-your-first-law) and Node.js. The build
uses the existing WebGL demo's locked esbuild installation.

```powershell
npm ci --prefix demos/webgl
./demos/pulse/build.ps1
python -m http.server 8747 --bind 127.0.0.1 --directory demos/pulse
```

Open [localhost](http://127.0.0.1:8747/). The build generates TypeScript under
`.temp/pulse`, runs [the input and geometry checks](test.js) against the generated
code and writes the self-contained HTML. Use `-NoBuild` with an up-to-date Release CLI.
