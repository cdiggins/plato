import '../../.temp/pulse/plato.g.ts';
import assert from 'node:assert/strict';

let state = (8).OpenUI();
const key = i => state.Keys.PlayKey(i);
const value = i => state.Slots.At(key(i)).Target;
const list = xs => Array.from({length:xs.Count()}, (_,i) => xs.At(i));
const order = () => list(state.PlayOrderUI());
function send(x, y, phase, dt=0) {
    state = state.StepUI(state.PlaygroundUI(), x, y, phase, dt);
}
function click(x,y) {
    send(x,y,1);
    send(x,y,2);
}
function marks() {
    const scene = list(state.PlaygroundUI().Items);
    const keys = scene.map(m => m.Binding.Key).filter(Boolean);
    assert.equal(keys.length,20);
    assert.equal(new Set(keys).size,20);
    return scene;
}

// The badge is painted after Tint initially. Moving Tint changes the actual
// badge ink while leaving the shape and all of its input bindings unchanged.
const badge = () => marks().find(m => m.Bounds.X === 661 && m.Bounds.W === 12).Ink;
const initial = badge();
assert.deepEqual(order(),[0,1,2,3,4,5]);
click(348,325);
assert.deepEqual(order(),[0,2,1,3,4,5]);
assert.notEqual(badge(),initial);
click(150,325);
assert.equal(value(2),0,'the second row now toggles Badge');
click(306,373);
assert.deepEqual(order(),[0,1,2,3,4,5]);
assert.equal(value(2),0,'disabled state follows identity');
click(150,373);
assert.equal(badge(),initial);

for(let i=0;i<6;i++) {
    const before = value(i);
    click(150,277+48*i);
    assert.notEqual(value(i),before);
    if (before) click(150,277+48*i);
}
click(590,423);
assert.equal(value(21),1);
click(590,268);
assert.equal(value(24),1);
click(590,423);
assert.equal(value(22),1);
marks();
click(705,268);
assert.equal(value(24),2);
click(645,423);
assert.ok(value(23)>0.7);
assert.equal(value(21),1);
assert.equal(value(22),1);
send(590,423,0,0.51);
assert.ok(marks().some(m=>m.Caption==='I follow this part'));
click(471,268);
assert.equal(value(24),0);
assert.ok(marks().some(m=>m.Caption==='Turn off'));
