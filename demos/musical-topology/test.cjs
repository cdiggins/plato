const test=require('node:test')
const assert=require('node:assert/strict')
const fs=require('node:fs')
require('./topology.g.js')

test('the bundle contains both Plato sources',()=>{
  const generated=fs.readFileSync(__dirname+'/topology.g.js','utf8')
  for(const file of ['surface','topology']) {
    const source=fs.readFileSync(__dirname+'/plato/'+file+'.plato','utf8').replaceAll('\r\n','\n')
    assert.ok(generated.includes(JSON.stringify(source)))
  }
})
test('the strip reverses across the seam and both tubes close',()=>{
  for(const mode of [0,1,2])for(const v of [0,.2,.5,.8,1]){
    const start=mode.TopologySurface(0,v)
    const end=mode.TopologySurface(2*Math.PI,mode===0?1-v:v)
    assert.ok(['X','Y','Z'].every(k=>Math.abs(start[k]-end[k])<1e-9))
  }
})
function at(mode,step) {
  let s=mode.TopologyStart().TopologyPlay()
  for(let i=0;i<step;i++)s=s.TopologyAdvance()
  return s.TopologyVoices()
}
test('inversion restores the melody on the third lap and preserves rests',()=>{
  assert.deepEqual([0,16,32].map(i=>at(0,i).At(0).Lane),[0,6,0])
  assert.equal(at(0,19).Count(),0)
  assert.equal((0).TopologyStart().TopologyEdit(0,0).TopologyVoices().Count(),0)
})
test('torus pulse realigns after three laps and the knot plays a canon',()=>{
  assert.deepEqual([0,16,32,48].map(i=>at(1,i).Count()),[2,1,1,2])
  const voices=at(2,0)
  assert.deepEqual([0,1,2].map(i=>voices.At(i).Column),[0,12,8])
  assert.equal((5).TopologyTone(0,1).Hertz,2*(0).TopologyTone(0,1).Hertz)
})
test('projected faces are ordered and projected notes can be picked',()=>{
  for(const mode of [0,1,2]){
    const s=mode.TopologyStart()
    const image=s.TopologyRender(true.TopologyCamera(),mode.TopologyMesh(),s.TopologyVoices(),900,510)
    assert.equal(image.Faces.Count(),3840)
    for(let i=1;i<3840;i++)assert.ok(image.Faces.At(i-1).Z<=image.Faces.At(i).Z)
    const p=image.Targets.At(5).Center
    assert.equal(image.TopologyPick(p.X,p.Y),5)
    assert.equal(image.TopologyPick(-100,-100),-1)
  }
})
