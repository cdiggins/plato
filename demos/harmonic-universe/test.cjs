const test=require('node:test')
const assert=require('node:assert/strict')
const fs=require('node:fs')
require('./harmonics.g.js')
const {synthesize,analyze,reconstruct}=require('./signal.js')
const tau=2*Math.PI
function near(a,b) {assert.ok(Math.abs(a-b)<1e-6,a+' != '+b)}

test('the embedded Plato source matches the file',()=>{
  const source=fs.readFileSync(__dirname+'/plato/harmonics.plato','utf8').replaceAll('\r\n','\n')
  assert.ok(fs.readFileSync(__dirname+'/harmonics.g.js','utf8').includes(JSON.stringify(source)))
})
test('a fifth has two root cycles and three upper cycles in one buffer',()=>{
  const samples=new Float32Array(2048)
  const {axes}=synthesize(samples,3,2,Math.PI/4,.25,[])
  samples.forEach((value,i)=>{
    const t=tau*i/samples.length
    near(value,.75*Math.sin(2*t)+.25*Math.sin(3*t+Math.PI/4))
    near(axes[i][1],Math.cos(2*t))
    near(axes[i][3],Math.cos(3*t+Math.PI/4))
  })
})
test('Fourier synthesis drops DC and recovers the selected partials',()=>{
  const raw=Array.from({length:256},(_,i)=>.1+.5*Math.cos(tau*i/256)-.25*Math.sin(3*tau*i/256))
  const terms=analyze(raw,3)
  raw.forEach((v,i)=>near(reconstruct(terms,tau*i/256),v-.1))
  near(reconstruct(terms.slice(0,1),tau/4),0)
})
test('square wave stays bounded after reconstruction and clearing gives silence',()=>{
  const samples=new Float32Array(2048)
  const raw=new Float64Array(256).fill(-1).fill(1,128)
  synthesize(samples,7,5,0,1,analyze(raw,32))
  near(Math.max(...samples),1)
  near(Math.min(...samples),-1)
  synthesize(samples,7,5,0,1,analyze(raw.fill(0),32))
  assert.ok(samples.every(x=>x===0))
})
