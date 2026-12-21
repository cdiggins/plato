import assert from 'node:assert/strict';
import { ActionUI, ContextUI, DualUI, LabelStateUI, Region, TapStateUI }
    from '../../.temp/pulse/plato.g.ts';

// Exercise the same Plato laws as the interpreter, through generated TypeScript.
for (const a of [false, true]) {
    assert.ok(a.Law_PulseBehaviorUI());
    assert.ok(a.Law_PulseStyleUI());
    assert.ok(a.Law_PulseTypedModifier());
    for (const b of [false, true]) {
        assert.ok(a.Law_PulseTypedProduct(b));
        for (const n of [-31, 0, 1, 999]) assert.ok(a.Law_PulseTypedLens(b, n));
    }
}

for (const n of [-31,0,999]) assert.ok(n.Law_PulseLayersUI());
const row = (41).TypedDemoUI();
const initial = new DualUI(new LabelStateUI(false, 'Reverb'), new TapStateUI(7, 0));
const advance = (state, click, dt = 0) => row.Update(state, new ActionUI(click, 0, 0, dt));
const on = advance(initial, 41);
const plus = advance(on, 43);
const idle = advance(plus, 0, 0.25);
assert.equal(on.Left.Enabled, true);
assert.deepEqual(plus.Right, new TapStateUI(8, 1));
assert.deepEqual(idle.Right, new TapStateUI(8, 0.25));
assert.equal(idle.Left.Name, 'Reverb');
assert.deepEqual(advance(idle, 999), idle);
assert.deepEqual(advance(idle, 42).Right, new TapStateUI(7, 1));
assert.equal(advance(row.Initial, 42).Right.Count, 0);
assert.equal(initial.Left.Enabled, false);
assert.equal(initial.Right.Count, 7);

// Reuse the same stateful flash around the unrelated label component.
const decorated = (41).TypedLabelUI().DecoratedUI((41).FlashOnUI(99));
const blink = decorated.Update(decorated.Initial, new ActionUI(99, 0, 0, 0));
assert.equal(blink.Right, 1);
assert.deepEqual(blink.Left, decorated.Initial.Left);

// The numeric target bank is not used as storage for labels or counters.
const box = new Region(10, 50, 484, 65);
const ctx = new ContextUI(box, (0).PaletteUI(), 0);
const items = row.Render(idle, ctx).Items;
const marks = Array.from({length: items.Count()}, (_, i) => items.At(i));
assert.deepEqual(marks.map(m => m.Binding.Key).filter(Boolean), [41, 42, 43]);
assert.ok(marks.some(m => m.Caption === 'Reverb'));
assert.ok(marks.some(m => m.Kind === 2 && m.Digit === 8));
assert.ok(marks.every(m => m.Bounds.X >= box.X && m.Bounds.Y >= box.Y &&
    m.Bounds.X + m.Bounds.W <= box.X + box.W &&
    m.Bounds.Y + m.Bounds.H <= box.Y + box.H));
const total = box.CountReadoutUI(4995,0).Items;
assert.deepEqual([0,1,2,3].map(i=>total.At(i).Digit),[4,9,9,5]);
console.log('Typed components, lenses, product isolation and private effect state passed.');
