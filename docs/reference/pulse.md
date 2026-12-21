# Pulse, a composable UI in Plato

Open the [gallery](../../demos/pulse/index.html) and choose **Parts**. Click
**Charge**. The badge changes and the battery fills a little. Now change the
page palette. The button and battery keep their Reef colors. Each of those
decisions lives in a different piece of Plato code. The button face knows
nothing about batteries, the battery knows nothing about clicks, and the
palette knows nothing about either control.

That separation is the design goal. **A useful test of a UI abstraction is
what you have to edit to reuse it.** Can a slider borrow a button’s spring?
Can a counter acquire a flash without changing its model? Can a row move
without restarting the flash? This guide follows those questions through
the running gallery. The section on mounted components describes a proposal.

**Reading paths**

- For a first control, start with [Charge](#building-charge-out-of-independent-decisions) and [how a frame works](#one-input-from-the-canvas-to-the-next-picture).
- For reusable effects, read [the algebra](#what-algebra-means-here) and [space, time and identity](#space-time-and-identity).
- For application architecture, follow [typed state](#typed-state-from-a-counter-to-a-list-of-tracks) into [mixed collections](#where-the-algebra-could-go-next) and [memory ownership](#what-must-survive-a-frame).

## What Pulse takes from Gratify

[Gratify](https://github.com/ara3d/gratify) treats the whole canvas as a
function of state. Its channels give visual responses a life between input
events. Pulse carries those ideas into Plato, a pure language where a
function can describe what changes by returning a new value.

- **Keep the view reproducible.** Time, pointer state, layout bounds and
  theme are inputs. Drawing the same state again should never advance a
  spring, increment a counter or consume a click.
- **Give each decision an owner.** A painter describes appearance. A
  binding describes input. The application chooses which state to keep.
  The place that assembles the control supplies their shared keys.
- **Let small operations return something that can be used again.** A
  decorated part is still a part. A group of marks is still a layer. An
  effect with its own state can produce another typed component.
- **Make order visible.** The caller can read the expression to see what
  paints on top, which edit runs first and which theme a painter receives.
- **Keep platform work at the edge.** Plato owns interaction and visual
  policy. JavaScript supplies the clock, pointer samples, font rasterization
  and drawing. A new widget assembled from existing marks needs no change
  to the browser adapter.

Pulse targets interactive graphics, dashboards and editors. A canvas gives
precise control over paint order and motion, but it also makes the library
responsible for interaction semantics that ordinary browser controls provide.
The gallery currently supports a primary pointer. Keyboard focus, a semantic
accessibility tree and text editing would need explicit designs.

## One input, from the canvas to the next picture

The [browser adapter](../../demos/pulse/main.js) starts with `OpenUI` and
keeps the current model and view. Its essential JavaScript is small.

```js
let state = (1).OpenUI(), view = state.ViewUI();

function step(phase, dt) {
    state = state.StepUI(view, x, y, phase, dt);
    view = state.ViewUI();
}
```

Why give `StepUI` the previous view? That view contains the bounds and
bindings used to construct the picture under the pointer. Computing those
again in separate event handlers would give layout and hit testing two
opportunities to disagree.

| Stage | Decision | Owner |
| --- | --- | --- |
| Sample | Convert the primary pointer to logical canvas coordinates. Capture on press. Supply elapsed seconds on frame ticks. | [Host](../../demos/pulse/main.js) |
| Pick | Scan marks in paint order. Keep the last containing mark with a positive key. | [RouteUI](../../demos/pulse/plato/model.plato) |
| Route | Retain the pressed key during a drag, compute its horizontal fraction, and resolve activation or cancellation. | [Bindings](../../demos/pulse/plato/actions.plato) and [motion policy](../../demos/pulse/plato/motion.plato) |
| Update | Run numeric edits, advance channels and deliver the resolved action to typed state. | [StepUI](../../demos/pulse/plato/model.plato) |
| Describe | Build a fresh ordered layer for the current model. | [Gallery](../../demos/pulse/plato/gallery.plato) |
| Draw | Read the visual fields of the marks and issue instanced WebGPU drawing on one canvas. | [Painter](../../demos/pulse/paint.js) |

Moves update the sampled position. Press, release and cancellation step
immediately with zero elapsed time. A frame tick advances time and paints.
This distinction lets a quick press and release take effect between frames.
The host bounds the elapsed interval after a stall. Replaying the **same
sequence of samples and intervals** is the useful determinism guarantee.
Different sampling schedules can produce different drags or repeat counts.

The [display list](../../demos/pulse/plato/ui.plato) is an array of `Mark`
values. Boxes, text, numbers and lines share a representation. A mark can
also carry a binding for Plato to use on the next step. The GPU needs only
drawing data. The painter uses a cached font atlas and can fall back to
Canvas 2D with the same list. This boundary keeps widget logic out of
shaders and makes it possible to test a view by inspecting its marks.

## What “algebra” means here

An algebra specifies the values you can combine, the operations on them and
the rules those operations obey. Pulse has several small algebras. Keeping
their types distinct makes it clear whether a function edits a picture,
a control description or an event.

| Values | Composition | Identity | Observable result |
| --- | --- | --- | --- |
| `Layer` | `a.Over(b)` | `r.EmptyUI` | Marks of `a` followed by marks of `b` |
| `Modifier` | `a.ThenStyleUI(b)` | `t.PlainUI` | Apply `a` to a part, then apply `b` to that result |
| `BehaviorUI` | `a.ThenUI(b)` | `key.NoActionUI` | Run `a` on an event, then run `b` on the returned event |

For any one row, write `•` for its operation and `I` for its identity.

```text
I • a           ≃ a
a • I           ≃ a
(a • b) • c     ≃ a • (b • c)
```

The symbol `≃` means that a caller observing the result cannot distinguish
the two expressions. Two separate closures can implement the same function.
Compare the marks they produce and what happens to state on later input.
Comparing closure addresses tells us nothing useful here.

An associative operation with an identity is a **monoid**. That gives the
library author practical freedoms. A designer can name a group of effects,
an application can insert that group into a larger sequence, and an editor
can fold the enabled entries of a list starting with the identity. The
empty list already has a sensible meaning. Regrouping needs no special
cases. Reordering requires a decision.

### Why the laws hold

`Over` concatenates mark sequences. Either grouping of three layers visits
the same marks in the same order. `StackUI` flattens an array of layers.
In this API `a.Over(b)` paints **b last**. An overlapping interactive
mark in `b` wins the hit. An inert highlight in `b` lets the hit through.

A modifier is an **endomorphism**, a function whose input and output have
the same type. The same explanation applies to a behavior on a different
type. These are the definitions from [parts](../../demos/pulse/plato/parts.plato)
and [actions](../../demos/pulse/plato/actions.plato).

```plato
ThenStyleUI(a: Modifier, b: Modifier): Modifier
    => Modifier(p => b.Apply(a.Apply(p)));

ThenUI(a: BehaviorUI, b: BehaviorUI): BehaviorUI
    => BehaviorUI(e => b.Run(a.Run(e)));
```

Expanding either grouping of three modifiers gives
`c.Apply(b.Apply(a.Apply(p)))`. Nothing requires `a` and `b` to commute.
Start a target at zero. Flip it and then add a quarter with clamping.
The result is one. Add the quarter first and then flip it. The result is
three quarters. Both sequences are valid and mean different things.

## Building Charge out of independent decisions

Here is a reusable variation of the [Parts example](../../demos/pulse/plato/lab.plato).
The caller supplies a scope with two distinct, allocated slots. The meter
painter reads the second slot. The button needs no reference to that painter.

```plato
library PulseGuide
{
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
}
```

Read this expression from the inside out.

1. `ChangeUI` turns a numeric function into a behavior on the whole event.
   It edits one destination. `FlipUI` edits the button’s own target.
2. `ThenUI` gives the second edit the event returned by the first. No
   callback has to know that another callback exists.
3. `ClickingUI` turns the combined behavior into a modifier. Applying it
   appends to the part’s click binding. The behavior runs later on activation.
4. `DressUI` applies the assembled modifier. `RenderUI` invokes the resulting
   painter and appends a transparent interactive surface.

The conversions in steps 1 and 3 are often called **lifting**. A small
operation gains a way to participate in a larger composition. Other lifts
include `AdornmentUI` for a painter and `EffectUI` for a layer transformation.
Keeping the small operation independently callable is what makes it reusable.

### What a modifier can change

A `Part` holds a stable `Hit` region, an `Input` binding, a `Look` value
and a `Paint` function. The look contains drawing bounds, theme, local
channel, time, caption, radius and emphasis. The split answers a subtle
question about order. **When does a modifier see the control?**

| Operation | When it acts | Consequence |
| --- | --- | --- |
| `RoundedUI`, `LocalThemeUI` | Replace fields as the modifier runs | The last write to a field wins. |
| `MotionUI` | Sample the current look and translate its drawing box | Independent offsets add. A sample that reads already modified geometry can depend on order. |
| `PaintWithUI` | Replace the painter | Previously wrapped painting can be discarded. Input remains intact. |
| `BehindUI`, `AdornUI` | Wrap the painter and read the final look at render time | A halo or badge can follow a theme chosen later. |
| `EffectUI` | Transform the layer returned by the painter wrapped so far | Later additions sit outside that transformation. |
| `OnClickUI`, `OnDragUI` | Append a behavior to the binding | A second handler can observe the first handler’s changes. |

Try **Effects**. Keep Tint and Badge enabled and move Tint across Badge.
If `P` paints the face, `B` paints the badge and `T` tints eligible surfaces,
the two arrangements have different meanings.

```text
Tint then Badge     T(P(look)).Over(B(look))
Badge then Tint     T(P(look).Over(B(look)))
```

In the second arrangement Tint sees the badge marks too. The
[playground](../../demos/pulse/plato/playground.plato) also filters by
mark kind and ink, so some marks intentionally keep their original color.
By contrast, a badge attached before `LocalThemeUI` still receives the final
theme. Confusing a transformation of already painted marks with a change
to the painter’s inputs is an easy way to predict the wrong result.

The [palette](../../demos/pulse/plato/theme.plato) names roles such as
`Stage`, `Accent` and `OnAccent`. A local override supplies another palette
to a part. A painter that reads `l.Theme` participates automatically.
A closure that captures an outer palette deliberately fixes its colors.
The latter is useful for a preview swatch and usually surprising in a
reusable control.

## Space, time and identity

### Layout assigns space

[Layout](../../demos/pulse/plato/layout.plato) takes desired sizes and
returns geometry. `HStackUI` and `VStackUI` pack the main axis with gaps
between neighbors, measure the widest cross extent and align each child
within it. The result contains both a size and local child rectangles.
The size can participate in the next layout. `ChildUI` translates the
rectangles into the parent’s coordinates. `PlaceUI` adapts a component by
changing the region it receives at render time.

This keeps three operations separate. Layout assigns boxes, `Over` orders
marks, and `StackUI` flattens layers. A vertical arrangement alone says
nothing about which overlapping mark handles a click. A parent that wants
a floating handle to take priority can paint it last.

### Animation follows intent

For a toggle, `Target` records what the user requested and `Level` records
what to show now. The next click flips the target even if the picture is
halfway through a transition. `Hover` and `Press` have their own responses.
A painter can combine them without inventing a state for every combination.

[ChaseUI](../../demos/pulse/plato/model.plato) moves a value toward a fixed
goal over an interval of `dt` seconds.

```text
next = current + (goal - current) × (1 - exp(-18 × dt))
```

The remaining distance is multiplied by `exp(-18 × dt)`. Two consecutive
intervals with the same goal multiply those factors, giving the same decay
as one interval of their combined duration, up to rounding. A fixed fraction
per frame would instead make the response depend on refresh rate.

Some motion needs memory. [SpringStepUI](../../demos/pulse/plato/motion.plato)
retains velocity as well as position so reversing the goal preserves motion.
Dwell tracks time over a target for tooltips. Hold duration drives repeat.
Momentum uses recent motion to coast a slider after release. A simple pulse
can be sampled directly from scene time. The gallery pauses that clock
while continuing to process input and advance interaction feedback.

### Input follows a stable key

A button that rises on hover can move out from under a stationary pointer.
If the hit box rises too, hover ends and the button drops back, triggering
hover again. Pulse’s lift changes `Look.Box` and leaves `Hit` in place.
Decorative marks use key zero. A custom interactive decoration needs its
own positive key and a deliberate choice of paint order.

`Hot` is the current hit. `Held` identifies the captured control. Dragging
outside a slider continues to address the captured key and clamps the
horizontal fraction to the unit interval. A normal click requires release
over the captured target. A repeating binding can fire while held inside,
at most once per tick, and suppresses the extra release click after the
repeat delay. Cancellation clears capture and suppresses coasting.

The gallery allocates channel ranges through `LocalScope`. Reusable code
takes a key or a subscope. An invalid local index resolves to zero. Overlapping
valid ranges can couple otherwise independent controls, so the parent must
reserve disjoint ranges. Deliberately sharing a **destination** is useful.
For example, two stepper buttons have separate hit keys and edit the same
tempo target.

## Typed state, from a counter to a list of tracks

Channels fit normalized numeric targets. A track also has a name, a Boolean
and an integer count. Keeping these explicit lets the application inspect
and save them without reconstructing their meaning from numeric slots.

The [typed API](../../demos/pulse/plato/typed.plato) separates a component
definition from the state of a particular instance.

```plato
type ComponentUI<T> {
    Initial: T;
    Update: Function2<T, ActionUI, T>;
    Render: Function2<T, ContextUI, Layer>;
}
type StatefulUI<T> {
    Initial: T;
    Update: Function2<T, ActionUI, T>;
    Decorate: Function3<T, ContextUI, Layer, Layer>;
}
```

`ActionUI` carries the resolved click, hot key, held key and elapsed time.
`ContextUI` carries the box, theme and scene time. A typed counter can
therefore reuse the same repeat policy as a numeric stepper. Routing decides
when an activation occurs. The counter decides how to change its integer.

### Add an effect without editing the child

This is the counter expression from `TypedDemoUI`.

```plato
var initial = TapStateUI(0, 0.0);
var counter = (key + 1).TypedCounterUI
    .DecoratedUI(FlashOnUI(key + 1, key + 2))
    .BindLensUI(initial.TapLensUI, initial);
```

| Expression | State that the caller supplies | What changed |
| --- | --- | --- |
| `TypedCounterUI` | `Integer` | A minus or plus activation changes the count. |
| `DecoratedUI` | `DualUI<Integer, Number>` | The flash owns an intensity. Both updates see the same action. The flash draws over the child layer. |
| `BindLensUI` | `TapStateUI` | A lens translates between the pair and named fields `Count` and `Flash`. |
| `ProductUI` with the label on the left | `DualUI<LabelStateUI, TapStateUI>` | A row owns both states. The two placed children render in order. |

Press plus. The counter increments and the effect sets its intensity to
one. On an idle tick the intensity decays while the count stays put.
Neither implementation reads the other’s state. Their only agreement is
which activation keys matter, supplied where they are assembled.

`ProductUI` differs from `ThenUI`. A product gives both children the same
input and updates separate state. Sequencing feeds one result into the
next edit. If two editors share a document, sequence their edits on one
authoritative model. A product of two copies would let the copies diverge.

Products also have a different law for regrouping. `((A, B), C)` and
`(A, (B, C))` carry the same information after explicitly rearranging
fields. Their Plato types differ. Do not apply the modifier identity and
associativity rules blindly to every combinator.

### A lens gives a child a view of a larger model

`LensUI<A, B>` supplies `Get` from the whole to a focus and `Set` from a
whole and replacement focus to a new whole. `ThenLensUI` combines nested
focuses. `EditLensUI` reads, transforms and writes back. The enabled lens
can toggle a label while preserving its name. These are the laws a caller
should expect for a whole `s` and focused values `x` and `y`.

```text
Get(Set(s, x))          = x
Set(s, Get(s))          = s
Set(Set(s, x), y)       = Set(s, y)
```

Plato checks the function types. The author still has to establish these
laws. A setter that resets the label name on every edit violates the second
law for any label whose name differs from the reset value.

### A key gives state a lifetime

In [Tracks](../../demos/pulse/plato/tracks.plato), increment a row, toggle
its label and move it. Its position changes the drawing bounds. Its stable
ID selects its input keys and travels with its state. Removing the row
drops the entry. Reusing a free ID creates fresh typed state.

[KeyedUI](../../demos/pulse/plato/keyed.plato) stores `EntryUI<T>` values.
Duplicate insertions, missing IDs and invalid positions leave the list
unchanged. The demo reserves space for visible rows. The collection itself
does not impose that display limit. The row type contains several different
state types, but every row has the same shape. That distinction matters
when designing a general inspector.

## Where the algebra could go next

**Proposal.** A reorderable inspector might contain a toggle, a plot with
history and another inspector. The parent cannot name a single shared state
type for the children. The [heterogeneous component design](../design/pulse-heterogeneous-components.md)
packages each typed definition with its matching state and exposes operations
that need no knowledge of the private type.

```plato
type MountedUI {
    Render: Function1<ContextUI, Layer>;
    Step: Function1<ActionUI, MountedUI>;
}

library PulseMount
{
    MountUI(c: ComponentUI<$T>, state: $T): MountedUI
        => MountedUI(
            ctx => c.Render(state, ctx),
            e => c.MountUI(c.Update(state, e)));
}
```

In mathematical terms the package hides a type `T` with a value of that
type and a `ComponentUI<T>`. A consumer cannot accidentally hand a plot’s
history to a toggle. The functions already know which state to use.
`Step` returns a successor with the same public operations. Recursion is
deferred until input arrives.

A `KeyedUI<MountedUI>` could hold the mixed children. Mount once on
insertion, retain each successor, and render as often as needed. A container
could expose the same interface as a leaf. A modifier of type
`MountedUI → MountedUI` could then wrap a whole subtree with independent
state, using the same identity and composition rules as a part modifier.
The existing `Modifier` operates on `Part`. Mounted components remain a
proposal, separate from the running gallery.

Use a typed product when the structure is known, lenses when a parent owns
the data, and an explicit tagged sum for a closed set of variants that must
be serialized, subject to [backend support](../../tracker/issues/plato-440.md).
Closures suit transient private state. The prototype demonstrates that
encoding without a new language feature. First-class existential packages
could make the contract more explicit across backends. Runtime plugin
loading is a separate problem.

### What must survive a frame?

The browser already manages JavaScript objects. A Plato host needs a
lifetime strategy for escaping data. The algebra does not require a tracing
garbage collector.

| Lifetime | Examples | Possible native strategy |
| --- | --- | --- |
| Call | Arithmetic, local products, callbacks that cannot escape | Registers, stack or inlining |
| Frame | Temporary layout and scratch marks | Arena reset after the last reader, including any pending renderer |
| Across frames | Current hit list, channel values, typed entries, captured state | Retained buffers, owned slots or reference counting for acyclic sharing |
| Application | Document, shared assets, saved snapshots | Explicit ownership with a release or eviction policy |

Keep the previous view alive until routing has finished with it. Equally,
avoid retaining every previous view. A lazy array that reads an earlier
array can keep a whole session reachable. `RouteUI` and `MapStateUI`
materialize their updated entries at the boundary. A mounted successor
should capture the stable definition and current state. Capturing its
predecessor at every step would create the same retention problem. A
tracing collector cannot free reachable history. If a host permits strong
cycles, it must prevent or break them, detect cycles or trace reachability.

## How to check a new composition

Start with an observation a user can make. Then check the smallest value
that explains it. The [build instructions](../../demos/pulse/README.md#rebuild-from-the-repository-root)
run the interpreter laws and exercise generated code under Node.

| Try in the gallery | Check in code |
| --- | --- |
| Click Charge and switch palettes | Check both targets, the local palette and inert decoration in [interaction tests](../../demos/pulse/test.js). |
| Move Tint across Badge and change the preview control | Compare eligible mark colors and order using the [playground tests](../../demos/pulse/playground-test.js). |
| Reverse a hover, hold a stepper, cancel a drag | Inspect velocity, click timing and release behavior in [motion tests](../../demos/pulse/motion-test.js). |
| Move a live row, remove it and add another | Check identity and reset in [Tracks tests](../../demos/pulse/tracks-test.js). |
| Regroup modifiers or add an identity | Compare observations in [composition laws](../../demos/pulse/plato/laws.plato) and [typed tests](../../demos/pulse/typed-test.js). |

For a new effect, first ask what it needs to observe. A pure picture change
can transform a layer. An adornment that follows the final theme can wrap a
painter. An edit to existing targets can be a behavior. An effect that needs
its own history can be a typed decorator. Choose the smallest operation
that owns the decision, then try it on a second, unrelated control.
