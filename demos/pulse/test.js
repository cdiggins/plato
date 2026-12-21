import '../../.temp/pulse/plato.g.ts';
import assert from 'node:assert/strict';

let state = (1).OpenUI();
function step(x, y, phase = 0, dt = 0.016) {
    state = state.StepUI(state.ViewUI(), x, y, phase, dt);
}
function click(x, y) {
    step(x,y,1);
    step(x,y,2);
}
function slot(k) { return state.Slots.At(k); }

step(130,615);
assert.ok(slot(7).Hover > 0);
step(130,615,1);
assert.ok(slot(7).Press > 0);
step(0,0,2);
assert.equal(slot(7).Target,0,'release outside cancels');
click(130,615);
const paused = state.Clock;
step(200,400);
assert.equal(state.Clock,paused);
click(130,615);
click(1100,615);
assert.equal(slot(9).Target,0);
click(740,615);
assert.equal(slot(10).Target,0.92);
step(1000,270,1);
step(1200,400);
assert.equal(slot(10).Target,1);
step(0,0,2);
assert.equal(slot(10).Target,0);
assert.ok(slot(10).Level > 0,'level eases toward target');
click(230,615);
assert.equal(slot(10).Target,0.68);
assert.equal(slot(9).Target,1);

for (let page=1; page<=6; page++) {
    click(394+(page-1)*139,60);
    assert.equal(state.Page,page);
    if (page === 2) {
        click(540,160);
        assert.equal(slot(19).Target,0.55);
        click(95,270);
        assert.equal(slot(20).Target,1);
    }
    for (const x of [872,1128]) {
        for (let i=0; i<4; i++) click(x,270+85*i);
        step(0,0,0,2);
        const items = state.ViewUI().Items;
        const keys = new Set();
        for (let i=0; i<items.Count(); i++) {
            const m = items.At(i);
            if (m.Key) {
                assert.ok(!keys.has(m.Key));
                keys.add(m.Key);
            }
            const {X,Y,W,H} = m.Bounds;
            assert.ok([X,Y,W,H,m.Alpha,m.Size].every(Number.isFinite));
            const right = m.Kind === 3 ? W : X+W;
            const bottom = m.Kind === 3 ? H : Y+H;
            assert.ok(X >= 0 && Y >= 0 && right <= 1200 && bottom <= 740);
        }
        assert.equal(keys.size,page === 2 ? 82 : 16);
    }
}
assert.equal(slot(20).Target,1,'pad pattern survives navigation');
console.log('All six Pulse views and input checks passed.');
