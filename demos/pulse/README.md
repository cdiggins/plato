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
- **Effects** — switch between a button, switch and slider. Toggle the effects
  and move Tint below Badge. Tint only recolors marks painted before it. Enable
  Spring and Tooltip, hover over the preview, then drag the slider and release.
- **Tracks** — hold the plus button, disable a track and move it. The count and
  toggle stay with the track. Removing it discards its state. Add a track to
  create a fresh instance. These are visual controls with no audio output.

The motion studies share parameters. Tracks has its own summary. Reset restores the pattern, parameters and clock while
keeping your palette. The design targets desktop pointers and scales uniformly.
Keyboard navigation and a per-control accessibility tree remain open work.

Read [Pulse, a composable UI in Plato](../../docs/reference/pulse.md) for the design choices, composition laws and worked examples behind the gallery.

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

### Numeric state ownership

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

### Components with private typed state

A [component](plato/typed.plato) has an initial value of type `T`, an update
function of the state and input, and a painter of the state and drawing context.
A [track](plato/tracks.plato) pairs a label with a counter. Each child sees the
same event. Only the child whose key matches the event updates its value.

```plato
var counter = (key + 1).TypedCounterUI
    .DecoratedUI(FlashOnUI(key + 1, key + 2))
    .BindLensUI(initial.TapLensUI, initial);
```

Here `initial` is a `TapStateUI`. The counter owns an integer. The flash effect
owns a number that decays over time. `DecoratedUI` pairs them. `BindLensUI`
adapts that pair to the application's record without teaching the counter or
the flash about the record. `ThenLensUI` composes nested projections and
`EditLensUI` replaces the focused value while preserving its siblings.
`ProductUI` combines the result with a label that owns a Boolean and string.
`PlaceUI` assigns each child a drawing region.

[Keyed collections](plato/keyed.plato) store an ID alongside a typed value.
An insert requires a fresh ID. A move changes positions and preserves the
entries. A removal releases the state. Invalid edits leave the list unchanged.
`MapStateUI` materializes updated entries at the frame boundary so lazy views
do not retain previous frames. The Tracks demo reserves five visible rows.
The collection itself has no fixed capacity. A list has a single element type,
which can itself be a product.

### Motion and input

[Motion](plato/motion.plato) adds a spring with retained velocity, hover dwell,
hold repeat and inertial drag. `SpringUI` and `GrowUI` modify the painted bounds.
`TooltipUI` draws a delayed hint. `RepeatUI` opts into one activation per repeat
interval, capped at one per frame. Releasing after repeat adds no extra click.
Try holding a tempo button in Sequencer or a counter button in Tracks.
`MomentumUI` coasts a normalized slider after release. Cancellation suppresses
coasting. The gallery pause freezes the scene clock while input stays live.

The [playground](plato/playground.plato) rebuilds a stack of modifiers in the
[chosen order](plato/order.plato). The order and enable flags are separate.
Each preview control retains its own target. The same stack can style all
of them. A lifted tooltip still uses the original hit region.

### Verification

The build runs the Plato interpreter over the [composition laws](plato/laws.plato),
the typed laws and keyed list law, then runs the generated TypeScript under Node.
The checks cover [lens and product behavior](typed-test.js), [motion](motion-test.js),
[ordering](playground-test.js) and [editing rows](tracks-test.js).
The typed example uses a named [Count projection](../../tracker/issues/compiler-602.md)
and a [local divisor](../../tracker/issues/compiler-603.md) to avoid two compiler
ambiguities. The tests check both counters and displayed digits.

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
