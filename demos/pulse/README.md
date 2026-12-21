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
- **Parts** — try Lift, Brighten and Charge. Switch Dusk to Reef and back.
  The battery and its button keep their own Reef palette.

All tabs share the controls. Reset restores the pattern, parameters and clock while
keeping your palette. The design targets desktop pointers and scales uniformly.
Keyboard navigation and a per-control accessibility tree remain open work.

## Compose in Plato

[Gratify](https://github.com/ara3d/gratify) inspired the pure view, stable keys and
animated channels. In [the composition lab](plato/lab.plato), one button combines
a local theme, a badge, a toggle and a second state change. The pieces meet at
the call site. For example, pass a scope with two slots to this function.

```plato
ChargeButton(s: PanelState, r: Region, scope: LocalScope): Layer
{
    var t = s.ThemeUI;
    var key = scope.LocalKey(0);
    var meter = scope.LocalKey(1);
    var charge = meter.ChangeUI(v => v > 0.99 ? 0.0 : v + 0.2);
    var click = key.FlipUI.ThenUI(charge);
    var style = t.LocalThemeUI(PaletteUI(1.0))
        .ThenStyleUI(t.AccentUI)
        .ThenStyleUI(t.BadgeUI)
        .ThenStyleUI(click.ClickingUI);
    return s.PartUI(r, key, "Charge").DressUI(style).RenderUI;
}
```

### Composition laws

| Value | Combine left to right | Identity | What order means |
| --- | --- | --- | --- |
| Layer | `a.Over(b)` | `r.EmptyUI` | Later marks paint on top and win overlapping hits. |
| Modifier | `a.ThenStyleUI(b)` | `t.PlainUI` | Each function receives the part returned by its predecessor. |
| BehaviorUI | `a.ThenUI(b)` | `key.NoActionUI` | Each function sees the preceding event and updated targets. |

Regrouping preserves the result. Reordering can change it. Setting the radius twice
uses the last radius. Adding a value and then flipping it can differ from flipping
first. The [tests](test.js) compare rendered commands and state after composition.

### Extend a part

- [Parts](plato/parts.plato) pair a painter with an input region. Use `PaintWithUI`
  to replace the face. Add `AdornUI` above it or `BehindUI` below it. Painters
  receive the final look, including any local theme. A pure layer transformation
  can be lifted into a modifier with `EffectUI`. Keep decorative marks inert.
- Use `MotionUI(l => l.Local.Hover * -4.0)` on a theme to sample vertical motion.
  Multiple offsets add. The original hit region stays still as the picture moves.
  [Switches and faders](plato/ui.plato) accept the same modifiers as buttons.
- [Behaviors](plato/actions.plato) attach with `OnClickUI` and `OnDragUI`.
  Drag runs on capture and pointer changes. Release over the captured control
  invokes click. Cancellation keeps earlier drag changes and suppresses click.
- [Stacks](plato/layout.plato) measure explicit child sizes and gaps. Nest them by
  passing a child stack's size to its parent. Use `AlignUI`, `InsetUI` and
  `ChildUI` to place children. Text measurement stays in the painter.

### State ownership

Allocate extra numeric channels with `OpenWithUI(1, 4)`. Give sibling instances
`s.ExtrasUI.SubscopeUI(0, 2)` and `s.ExtrasUI.SubscopeUI(2, 2)`. Keep those
ranges stable when rearranging the layout. Scopes are explicit slices. Overlap
shares state. Invalid local indices yield the inert key zero. Assign one unique
positive key to each live hit region. Read `s.Slots[key].Target` for the requested
value and `Level` for its animated value. Hover and press animate independently.

Outside the gallery, `PartFromUI` takes a region, key, caption, theme, channel and
clock. [RouteUI](plato/model.plato) operates on an interaction frame supplied by
the caller. The gallery's `StepUI` provides the clock speed and global palette.
Custom behaviors must preserve the size of the target array.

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

The build omits the unused decimal formatter when present. The TypeScript writer
currently joins an assignment and a declaration in its output, which prevents the
browser bundle from parsing. See [compiler-597](../../tracker/issues/compiler-597.md).
