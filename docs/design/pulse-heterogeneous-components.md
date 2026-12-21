# Heterogeneous components in Pulse

**Proposal.** Keep the state of each control typed in Plato. When a parent needs to
store unrelated controls together, let each child close over its own state and expose
only rendering and stepping. Give a container the same operations as a leaf.

Consider a reorderable inspector containing a toggle, a counter and a nested plot.
The plot can keep a history of samples while the toggle keeps a Boolean. Moving the
plot should preserve its history. Wrapping the inspector in a fade should require
no changes to the plot, the toggle or the container. The [Pulse host](../../demos/pulse/README.md)
should still receive the same flat display list for its WebGPU canvas.

## Choose where the state lives

| Situation | Representation | Reason |
| --- | --- | --- |
| Fixed children with independent state | `ProductUI` | The parent can name every field and inspect the whole product. |
| Children editing one document | `BindLensUI` | Each lens focuses on a field. Keep one authoritative model and fold updates over it. |
| Repeated instances of the same component | `KeyedUI<T>` | Reordering preserves typed state by key. |
| A fixed vocabulary of saved widget kinds | A sum and `match` | An explicit tag lets a loader reconstruct each variant. Check [TypeScript sum support](../../tracker/issues/plato-440.md) before relying on it in the browser. |
| Independent children with arbitrary private state | Proposed `KeyedUI<MountedUI>` | The container can accept a new kind without adding a case to its update function. |

Use the [typed combinators](../../demos/pulse/plato/typed.plato) for as long as the
caller needs access to the model. A toggle that changes a document setting should
keep that setting in the document. Its hover animation can stay private.

## Mount a component

The existing `ComponentUI<T>` supplies an initial state, an update from `T` and
`ActionUI` to `T`, and a render function from `T` and `ContextUI` to `Layer`.
The proposed adapter packages a component with a matching state. In type theory
the package is `∃ T. (ComponentUI<T>, T)`. Only the producer chooses `T`.
Allowing the caller to supply an arbitrary state would lose that guarantee.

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

    StartUI(c: ComponentUI<$T>): MountedUI
        => c.MountUI(c.Initial);

    PairUI(a: ComponentUI<$A>, b: ComponentUI<$B>): KeyedUI<MountedUI>
        => KeyedUI(MapRange(2, i =>
            EntryUI(i + 1, i == 0 ? a.StartUI : b.StartUI)));

    AdvanceUI(xs: KeyedUI<MountedUI>, e: ActionUI): KeyedUI<MountedUI>
        => xs.MapStateUI((id, child) => child.Step(e));
}
```

`PairUI` illustrates construction. Both branches of the conditional produce
`MountedUI` even when `$A` and `$B` differ. The recursion in `MountUI` is deferred
until an action arrives. Each successor captures the original definition and
the updated state. Old values remain usable for independent branches of a replay.

### Identity, input and lifetime

1. **Insert.** Allocate a stable sibling key and start the instance once. Keep the
   returned value in the parent's model across frames. Starting during render would
   reset the control on every repaint.
2. **Route.** Resolve hits in paint order, with the topmost interactive mark winning.
   Give each interactive target a unique nonzero input key across the scene. A sibling
   key alone cannot identify a button inside a nested child. Preserve those input
   keys on moves. Reserve zero for no target.
3. **Step.** Broadcast the resolved action. Each control handles only its own target
   keys while every animation receives elapsed time. Retain the returned collection.
   [`MapStateUI`](../../demos/pulse/plato/keyed.plato) materializes the entries so
   lazy maps do not retain the entire sequence of previous frames.
4. **Render.** Compute each child's box from the current order and pass a derived
   context with the inherited theme and time. Fold child layers with `Over` in order,
   starting from an empty layer. Rendering alone never advances state.
5. **Move or remove.** Move the whole entry. On removal, drop the entry and clear
   any capture held by its targets before reusing their keys. Reinsertion starts
   fresh unless the caller explicitly retained and supplied the previous value.

A vertical stack can itself be a `ComponentUI<KeyedUI<MountedUI>>`. Its update is
`AdvanceUI` and its renderer performs the layout and fold above. Mounting the stack
lets another stack contain it without knowing its depth or the types of its leaves.
Keep the collection visible to any parent that needs to insert or move children.

## Compose independent modifiers

The existing [`Modifier`](../../demos/pulse/plato/parts.plato) transforms a
`Part`. The proposed `ModifierUI` acts on a whole mounted subtree. Use a distinct
composition name to keep it separate from [behavior sequencing](../../demos/pulse/plato/actions.plato).

```plato
type ModifierUI { Apply: Function1<MountedUI, MountedUI>; }

library PulseMountModifiers
{
    IdentityUI(_: ModifierUI): ModifierUI => ModifierUI(x => x);

    ThenMountedUI(a: ModifierUI, b: ModifierUI): ModifierUI
        => ModifierUI(x => b.Apply(a.Apply(x)));

    WrapUI(child: MountedUI, fx: StatefulUI<$T>, state: $T): MountedUI
        => MountedUI(
            ctx => fx.Decorate(state, ctx, child.Render(ctx)),
            e => child.Step(e).WrapUI(fx, fx.Update(state, e)));

    AsModifierUI(fx: StatefulUI<$T>): ModifierUI
        => ModifierUI(child => child.WrapUI(fx, fx.Initial));
}
```

For example, `flash.AsModifierUI.ThenMountedUI(badge.AsModifierUI)` paints the
badge after the flash. Reversing the order lets the flash affect the badge.
Each wrapper advances its own state and forwards the action once. Apply the
composition at insertion and keep its successor, or the effects will restart.

Different modifiers act at different points in this protocol. A local theme
changes the context before rendering a child. A badge adds marks afterwards.
A behavior can filter the incoming action before passing it down. A moving
control must transform its hit regions along with its paint. Dragging that needs
pointer coordinates requires a richer action or access to Pulse's existing drag
bindings. `ActionUI` alone carries target identifiers and elapsed time.

### Laws and acceptance examples

Compare the layers and hit targets observable after every prefix of the same
action sequence under the same contexts. Function identity is irrelevant.

| Property | Observable check |
| --- | --- |
| Mount preserves behavior | Stepping a mounted component agrees with updating its typed state and mounting that result. |
| Identity | Composing the identity on either side of a modifier leaves every observation unchanged. |
| Associativity | Grouping a sequence of modifiers either way gives the same observations, including on later actions. Together with identity this makes modifiers a monoid. |
| Order matters | A tint applied after a badge can color it. The reverse order leaves the badge's own color intact. |
| Isolation | Clicking the counter while a toggle animates increments only the counter. The toggle still receives time. |
| Stable identity | Move a live plot between rows and verify its history and hit targets follow it. Remove it and verify a new instance starts empty. |
| Replay | Step the same starting value along different action sequences and verify neither branch changes the other. |

## Memory and lifetime

**Tracing garbage collection is optional for this design.** In a browser, the
JavaScript engine already manages the generated closures. Pulse need not add
its own collector. A native implementation can instead separate allocations by
how long their owners need them.

- **Frame storage.** Put temporary layout data and scratch display lists in a
  frame arena. Reset it when the last reader has finished. Copy data needed for
  the next hit test or keep its arena alive. If a renderer borrows memory
  asynchronously, wait for completion before reusing that storage.
- **Persistent storage.** Keep mounted state, captured values, the keyed tree
  and retained snapshots outside the frame arena. A closure must own its captures
  or reference storage that outlives it. Unique ownership works for an unshared
  tree. Reference counting can reclaim shared, acyclic snapshots when the last
  owner releases them. Use keys or weak references for links back to parents.
- **Retention.** The recursive type creates no cycle by itself. A successor can
  hold just the current child and effect state. Capturing the previous wrapper
  instead keeps every earlier frame reachable. Even a tracing collector cannot
  reclaim that chain while the current root refers to it. Bound any intentional
  history and release removed roots.

If arbitrary strong reference cycles are allowed, ordinary reference counting
alone cannot reclaim them. The runtime must prevent cycles, break them explicitly
or provide cycle detection or tracing. The ownership rules belong to the backend.
They preserve the same immutable behavior visible to Plato code.

### Which features need storage?

| Feature | Possible host representation |
| --- | --- |
| Numbers, fixed records, products, tags and bounded inline payloads | Registers, stack slots or fields in the enclosing value. Generics alone add no lifetime requirement. |
| Noncapturing functions and local callbacks | A code pointer or an inlined call. A callback that finishes before its caller returns can borrow local data. |
| Escaping closures | Preserve the captured environment. A known layout can live directly in an owner. A variable layout may need a pool or a separate allocation. |
| Dynamic arrays, strings and mixed collections | Carry storage with an explicit lifetime. A length and a slice of an owned buffer can suffice. |
| Immutable updates and sharing | Reuse a uniquely owned buffer when old values cannot be observed. Keep shared data alive until its final reader finishes. |

For a bounded inspector, one possible host stores a tag and a fixed state slot
per control, plus a scratch arena per frame. This trades open-ended component
sizes for predictable capacity. With arbitrary sharing and unknown release times,
a managed heap may simplify the host. Purity alone guarantees neither bounded
memory use nor the absence of cycles in host objects.

## Evidence and limits

A standalone Plato probe captured an integer counter and a Boolean toggle in
records with `Read` and `Step` functions. It placed them in one array, stepped
each twice and read the results through generated TypeScript executed as JavaScript
in Node. Starting at four and adding four per step gives twelve. A toggle starting
false returns to false. This exercises the closure encoding and recursive return
type. The Pulse snippets above remain proposed APIs. Browser input, rendering,
other compiler targets and allocation costs require separate validation.

The proposed browser test is a mixed inspector with nested layout, reorder,
removal and independently animated adornments. Exercise the laws against the
generated display list and verify pointer capture on the canvas. Profile retained
memory during repeated updates with a fixed tree and after removal. Watch for
closures retaining previous wrappers or unevaluated arrays. Keep measurements in
test and profiling reports so this design stays independent of a particular run.

Closed-over state is hard to inspect, serialize or migrate. Persist explicit
typed models and reconstruct transient wrappers on load. Keep functions on the
CPU and send only [rendered marks](../../demos/pulse/plato/ui.plato) to the host.
The collection can mix components supplied by the running program. Loading new
code at runtime is a separate concern.

No new language feature is required for the demonstrated encoding. If allocation
or portability makes it unsuitable, evaluate explicit existential packages against
the same laws. [Plato semantics](../SEMANTICS.md) treats interfaces as static
constraints. The [dual-interface decision](../../tracker/decisions/2026-07-29-existential-concepts-dual-interface.md)
excludes methods returning `Self` from its dynamic view. A future interface-based
design must explain how a step returns a newly packaged successor while keeping
the concrete state private.
