import { Region } from '../../.temp/pulse/plato.g.ts';
import assert from 'node:assert/strict';

// Exercise compiled Plato with direct input samples. No wall clock or renderer.
let frame = (1).OpenWithUI(4);
const group = frame.ExtrasUI();
const [button, counter, left, right] = [0,1,2,3].map(i => group.LocalKey(i));
const value = key => frame.Slots.At(key).Target;
const t = frame.ThemeUI;
const area = new Region(100,100,200,40);
const motion = t.SpringUI(8).ThenStyleUI(t.RepeatUI()).ThenStyleUI(t.TooltipUI('Hold to add'));
const buttonPart = () => frame.PartUI(area,button,'Add').DressUI(motion).OnClickUI(counter.AddUI(0.1));
const fader = (key,y) => frame.FaderPartUI(new Region(100,y,200,85),key,'Slide',0)
    .DressUI(t.MomentumUI()).RenderUI();
const view = () => buttonPart().RenderUI().Over(fader(left,200)).Over(fader(right,300));
function send(x,y,phase=0,dt=0) {
    frame = frame.StepUI(view(),x,y,phase,dt);
}
function hasHint() {
    const list = buttonPart().RenderUI().Items;
    return Array.from({length:list.Count()},(_,i)=>list.At(i)).some(m=>m.Caption==='Hold to add');
}

// An exact spring step has the same result under time subdivision.
const spring = frame.Slots.At(button).Motion.Spring;
const one = spring.SpringStepUI(1,0.15);
const two = spring.SpringStepUI(1,0.1).SpringStepUI(1,0.05);
assert.ok(one.Offset > 1 && Math.abs(one.Offset-two.Offset)<1e-9);
assert.ok(Math.abs(one.Velocity-two.Velocity)<1e-9);
send(180,120,0,0.15);
assert.ok(buttonPart().Look.Box.Y < 92);
assert.deepEqual(buttonPart().Hit,area);
assert.equal(hasHint(),false);
send(180,120,0,0.36);
assert.equal(hasHint(),true);
const topEdge = frame.PartUI(new Region(100,0,200,40),button,'Add').DressUI(motion);
const items = topEdge.RenderUI().Items;
const hint = Array.from({length:items.Count()},(_,i)=>items.At(i)).find(m=>m.Caption==='Hold to add');
assert.ok(hint.Bounds.Y > topEdge.Look.Box.Y + topEdge.Look.Box.H);
send(180,120,1);
assert.equal(hasHint(),false);
send(180,120,2);
assert.equal(value(counter),0.1);
assert.ok(frame.Slots.At(button).Motion.Spring.Velocity<0,'tap between frames gives a press impulse');
send(180,120,1);
for(let i=0;i<12;i++) send(180,120,0,0.05);
assert.ok(Math.abs(value(counter)-0.3)<1e-9);
const beforeRelease=value(counter);
send(180,120,2);
assert.equal(value(counter),beforeRelease,'release must not add a final repeat');

// Drag two controls in opposite directions. The first coasts during and
// after the second gesture. Clamping and cancellation both stop inertia.
send(140,245,1);
send(170,245,0,0.04);
send(170,245,2);
const a=value(left);
send(260,345,1);
send(230,345,0,0.04);
send(230,345,2);
const b=value(right);
send(0,0,0,0.02);
assert.ok(value(left)>a && value(right)<b);
send(270,245,1);
send(298,245,0,0.04);
send(298,245,2);
send(0,0,0,0.04);
assert.equal(value(left),1);
assert.equal(frame.Slots.At(left).Motion.Speed,0);
send(230,345,1);
send(150,345,0,0.04);
send(150,345,3);
const stopped=value(right);
send(0,0,0,0.04);
assert.equal(value(right),stopped);
console.log('Motion checks passed for spring, delayed hint, repeat and independent inertial drags.');
