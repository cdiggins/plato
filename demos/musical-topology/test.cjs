const test=require('node:test')
const assert=require('node:assert/strict')
const fs=require('node:fs')
require('./topology.g.js')
const {pitch,point,voices}=require('./music.js')

test('generated source matches the Plato file',()=>{
  const source=fs.readFileSync(__dirname+'/plato/topology.plato','utf8').replaceAll('\r\n','\n')
  assert.ok(fs.readFileSync(__dirname+'/topology.g.js','utf8').includes(JSON.stringify(source)))
})
test('the strip reverses across the seam and both tubes close',()=>{
  for(const mode of [0,1,2])for(const v of [0,.2,.5,.8,1]){
    const start=point(mode,0,v)
    const end=point(mode,2*Math.PI,mode===0?1-v:v)
    assert.ok(start.every((n,i)=>Math.abs(n-end[i])<1e-9))
  }
})
test('inversion restores the melody on the third lap and preserves rests',()=>{
  const notes=Array(16).fill(2)
  notes[1]=-1
  assert.deepEqual([0,16,32].map(s=>voices(0,notes,s)[0].lane),[2,4,2])
  assert.deepEqual(voices(0,notes,17),[])
})
test('torus pulse realigns after three laps and the knot plays a canon',()=>{
  const notes=Array.from({length:16},(_,i)=>i%7)
  assert.deepEqual([0,16,32,48].map(s=>voices(1,notes,s).length),[2,1,1,2])
  assert.deepEqual(voices(2,notes,0).map(v=>v.column),[0,12,8])
  assert.equal(pitch(5),2*pitch(0))
})
