import assert from 'node:assert/strict';
import { EntryUI } from '../../.temp/pulse/plato.g.ts';

let s = (9).OpenUI();
const rows = () => Array.from({length:s.Tracks.Entries.Count()}, (_,i)=>s.Tracks.Entries.At(i));
const ids = () => rows().map(row=>row.Id);
const read = id => rows().find(row=>row.Id === id).State;
function send(x,y,phase,dt=0.016) {
    s = s.StepUI(s.ViewUI(),x,y,phase,dt);
}
function click(x,y) { send(x,y,1); send(x,y,2); }
function checkTargets() {
    const items = s.ViewUI().Items, keys = new Set();
    for (let i=0;i<items.Count();i++) {
        const {Binding:b,Bounds:r} = items.At(i);
        if (b.Key) {
            assert.ok(!keys.has(b.Key) && b.Key < s.Slots.Count());
            assert.ok(r.X>=0 && r.Y>=0 && r.X+r.W<=1200 && r.Y+r.H<=740);
            keys.add(b.Key);
        }
    }
    return keys;
}
assert.ok((-1).Law_KeyedOrderUI());
send(540,245,1,0);
send(540,245,0,0.46);
send(540,245,0,0.1);
assert.equal(read(0).Right.Count,2);
send(540,245,2,0);
assert.equal(read(0).Right.Count,2,'a repeating hold must not also click on release');
click(290,615);
assert.deepEqual(ids(),[0,1,2]);
const xs = s.Tracks;
assert.equal(xs.RemoveEntryUI(-1),xs);
assert.equal(xs.MoveEntryUI(1,9),xs);
assert.equal(xs.InsertEntryUI(0,new EntryUI(1,read(0))),xs);
assert.equal(xs.InsertEntryUI(-1,new EntryUI(6,read(0))),xs);
const inserted = xs.InsertEntryUI(1,new EntryUI(6,read(0))).MoveEntryUI(6,3);
assert.deepEqual([0,1,2,3].map(i=>inserted.Entries.At(i).Id),[0,1,2,6]);

click(540,245);
click(540,245);
click(145,245);
assert.equal(read(0).Right.Count,2);
assert.equal(read(0).Left.Enabled,false);
assert.equal(read(1).Right.Count,0);
click(690,245);
assert.deepEqual(ids(),[1,0,2]);
assert.equal(read(0).Left.Name,'Aurora');
assert.equal(read(0).Right.Count,2);
assert.equal(read(0).Left.Enabled,false);
click(750,245);
assert.deepEqual(ids(),[0,2]);
click(146,615);
assert.deepEqual(ids(),[0,2,1]);
assert.equal(read(0).Right.Count,2);
assert.equal(read(1).Right.Count,0);
click(146,615);
click(146,615);
assert.deepEqual(ids(),[0,2,1,3,4]);
assert.ok(!checkTargets().has(s.Keys.AddTrackKeyUI()));
click(617,540);
assert.deepEqual(ids(),[0,2,1,4,3]);
click(310,58);
assert.equal(s.Page,1);
click(1100,58);
assert.equal(s.Page,9);
assert.equal(read(0).Right.Count,2);
for (let i=0;i<5;i++) click(750,245);
assert.deepEqual(ids(),[]);
assert.ok(checkTargets().has(s.Keys.AddTrackKeyUI()));
click(146,615);
assert.deepEqual(ids(),[0]);
assert.equal(read(0).Right.Count,0);
assert.equal(read(0).Left.Enabled,true);
click(290,615);
assert.deepEqual(ids(),[0,1,2]);
console.log('Keyed rows passed insertion, moves, deletion, empty list, remount and reset.');
