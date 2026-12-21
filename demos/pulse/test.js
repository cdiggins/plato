import './tracks-test.js';
import './playground-test.js';
import './typed-test.js';
import './motion-test.js';
import { Region, UISize, UIEvent, Channel, InteractionUI } from '../../.temp/pulse/plato.g.ts';
import assert from 'node:assert/strict';

let state = (1).OpenUI();
const keys = state.Keys;
function step(x, y, phase = 0, dt = 0.016) {
    state = state.StepUI(state.ViewUI(), x, y, phase, dt);
}
function click(x, y) {
    step(x,y,1);
    step(x,y,2);
}
function slot(k) { return state.Slots.At(k); }

step(130,615);
assert.ok(slot(keys.Pause).Hover > 0);
step(130,615,1);
assert.ok(slot(keys.Pause).Press > 0);
step(0,0,2);
assert.equal(slot(keys.Pause).Target,0,'release outside cancels');
click(130,615);
const paused = state.Clock;
step(200,400);
assert.equal(state.Clock,paused);
click(130,615);
click(1100,615);
assert.equal(slot(keys.Grid).Target,0);
click(740,615);
assert.equal(slot(keys.ParameterKey(0)).Target,0.92);
step(1000,270,1);
step(1200,400);
assert.equal(slot(keys.ParameterKey(0)).Target,1);
step(0,0,2);
assert.equal(slot(keys.ParameterKey(0)).Target,0);
assert.ok(slot(keys.ParameterKey(0)).Level > 0,'level eases toward target');
click(230,615);
assert.equal(slot(keys.ParameterKey(0)).Target,0.68);
assert.equal(slot(keys.Grid).Target,1);

for (let page=1; page<=7; page++) {
    click(314+(page-1)*100,60);
    assert.equal(state.Page,page);
    if (page === 2) {
        click(540,160);
        assert.equal(slot(keys.Tempo).Target,0.55);
        click(95,270);
        assert.equal(slot(keys.PadKey(0)).Target,1);
    }
    for (const x of [872,1128]) {
        for (let i=0; i<4; i++) click(x,270+85*i);
        step(0,0,0,2);
        const items = state.ViewUI().Items;
        const seen = new Set();
        for (let i=0; i<items.Count(); i++) {
            const m = items.At(i);
            if (m.Binding.Key) {
                assert.ok(!seen.has(m.Binding.Key));
                seen.add(m.Binding.Key);
            }
            const {X,Y,W,H} = m.Bounds;
            assert.ok([X,Y,W,H,m.Alpha,m.Size].every(Number.isFinite));
            const right = m.Kind === 3 ? W : X+W;
            const bottom = m.Kind === 3 ? H : Y+H;
            assert.ok(X >= 0 && Y >= 0 && right <= 1200 && bottom <= 740);
        }
        assert.equal(seen.size,page === 2 ? 86 : page === 7 ? 23 : 20);
    }
}
assert.equal(slot(keys.PadKey(0)).Target,1,'pad pattern survives navigation');

// The same base part in three independent local scopes.
const local = i => slot(keys.LabKey(i)).Target;
click(191,497);
assert.deepEqual([local(0),local(1),local(2),local(3)],[1,0,0,0]);
click(430,497);
click(669,497);
assert.deepEqual([local(0),local(1),local(2),local(3)],[1,1,1,0.2]);
for (let n=0;n<4;n++) click(669,497);
assert.equal(local(3),1);
click(669,497);
assert.equal(local(3),0);
assert.equal(local(1),1);
assert.equal(keys.Lab.LocalKey(keys.Lab.Count),0);

const dusk = state.ThemeUI;
click(1080,165);
assert.equal(slot(keys.Palette).Target,1);
step(0,0,0,0.04);
const transition = state.ThemeUI;
step(0,0,0,2);
const reef = state.ThemeUI;
assert.notEqual(dusk.Accent,transition.Accent);
assert.notEqual(reef.Accent,transition.Accent);
assert.equal(reef.Accent,0x72ebbc);
click(230,615);
assert.equal(slot(keys.Palette).Target,1);
assert.equal(local(1),0);

// Compare observable output, since closures have no meaningful reference equality.
const box = new Region(10,20,100,40);
const key = keys.LabKey(0);
const part = state.PartUI(box,key,'Part');
const marks = layer => Array.from({length:layer.Items.Count()},(_,i)=>layer.Items.At(i));
const draw = m => JSON.stringify(marks(part.DressUI(m).RenderUI()));
const a = dusk.LiftUI(4), b = dusk.RoundedUI(12), c = dusk.BadgeUI();
assert.equal(draw(a.ThenStyleUI(b).ThenStyleUI(c)),draw(a.ThenStyleUI(b.ThenStyleUI(c))));
assert.equal(draw(dusk.PlainUI().ThenStyleUI(b)),draw(b));
assert.equal(draw(b.ThenStyleUI(dusk.PlainUI())),draw(b));
assert.notEqual(draw(b.ThenStyleUI(dusk.RoundedUI(5))),draw(b));
assert.equal(draw(c.ThenStyleUI(dusk.LocalThemeUI(dusk))),draw(dusk.LocalThemeUI(dusk).ThenStyleUI(c)));
assert.equal(part.Look.Theme.Accent,reef.Accent);
assert.equal(part.DressUI(reef.LocalThemeUI(dusk)).Look.Theme.Accent,dusk.Accent);
assert.equal(marks(part.DressUI(c).RenderUI()).filter(m=>m.Binding.Key).length,1);

const ev = new UIEvent(1,0,0.6,state.Slots.Map(c=>c.Target));
const apply = action => action.Run(ev).Values.At(key);
const flip = key.FlipUI(), add = key.AddUI(0.25), id = key.NoActionUI();
assert.equal(apply(flip.ThenUI(add).ThenUI(flip)),apply(flip.ThenUI(add.ThenUI(flip))));
assert.equal(apply(id.ThenUI(add)),apply(add));
assert.equal(apply(add.ThenUI(id)),apply(add));
assert.notEqual(apply(add.ThenUI(flip)),apply(flip.ThenUI(add)));
const combined = part.OnClickUI(add).OnClickUI(flip).OnDragUI(add);
assert.equal(apply(combined.Input.Click),0.75);
assert.equal(apply(combined.Input.Drag),0.25);

const pair = (2).MapRange(i=>new UISize(10+i,20+i)).HStackUI(3,0.5);
assert.deepEqual(pair.Size,new UISize(24,21));
assert.deepEqual(pair.Children.At(0),new Region(0,0.5,10,20));
assert.deepEqual((0).MapRange(i=>new UISize(1,1)).VStackUI(5,0.2).Size,new UISize(0,0));
assert.deepEqual(box.InsetUI(60,2),new Region(60,22,0,36));

// Compose two identical controls under independent sibling scopes. A test
// supplies a view directly, so the gallery has no knowledge of these parts.
let pairState = (1).OpenWithUI(4);
const root = pairState.ExtrasUI();
const left = root.SubscopeUI(0,2), right = root.SubscopeUI(2,2);
assert.equal(root.SubscopeUI(2,3).Count,0);
function instance(scope,x) {
    const id = scope.LocalKey(0), count = scope.LocalKey(1);
    const t = pairState.ThemeUI;
    const style = t.BadgeUI().ThenStyleUI(t.LiftUI(9))
        .ThenStyleUI(count.AddUI(0.25).ClickingUI())
        .ThenStyleUI(count.AddUI(0.1).DraggingUI());
    return pairState.SwitchPartUI(new Region(x,10,56,30),id).DressUI(style).RenderUI();
}
function send(phase,x=20) {
    const view = instance(left,10).Over(instance(right,100));
    pairState = pairState.StepUI(view,x,24,phase,0.02);
}
send(1);
send(0);
send(0);
send(2);
const targets = () => Array.from({length:4},(_,i)=>pairState.Slots.At(root.LocalKey(i)).Target);
assert.deepEqual(targets(),[1,0.35,0,0]);
send(1,120);
send(3,120);
assert.deepEqual(targets(),[1,0.35,0,0.1],'cancellation must not click');
send(1,120);
send(2,120);
assert.deepEqual(targets(),[1,0.35,1,0.45]);
const face = part.RenderUI(), empty = box.EmptyUI();
assert.deepEqual(marks(face.Over(empty)),marks(empty.Over(face)));
assert.deepEqual(marks(empty.Over(face)),marks(face));
const layers = [face,instance(left,10),instance(right,100)];
const [x,y,z] = layers;
assert.deepEqual(marks(x.Over(y).Over(z)),marks(x.Over(y.Over(z))));
assert.equal(draw(dusk.EffectUI(layer=>layer.Over(empty))),draw(dusk.PlainUI()));
assert.equal(marks(part.DressUI(dusk.BadgeUI()).RenderUI()).at(-1).Bounds,box);

// A minimal caller supplies a clock and three slots. No gallery model is used.
const bank = (3).MapRange(()=>new Channel(0,0,0,0,(0).IdleMotionUI()));
let frame = new InteractionUI(1,5,0,0,-1,-1,bank,0);
function bare(id) {
    return box.PartFromUI(id,'Independent',dusk,bank.At(id),5)
        .DressUI(dusk.AdornmentUI(l=>l.Box.BoxUI(4,dusk.Mint)))
        .OnClickUI(id.FlipUI()).RenderUI();
}
const overlapping = bare(1).Over(bare(2));
frame = frame.RouteUI(overlapping,40,35,1,0).RouteUI(overlapping,40,35,2,0.02);
assert.equal(frame.Slots.At(1).Target,0);
assert.equal(frame.Slots.At(2).Target,1);
assert.equal(frame.Time,5);
console.log('Nine views, input, layout, local state, palette and composition checks passed.');
