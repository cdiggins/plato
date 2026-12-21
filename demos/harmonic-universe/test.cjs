const test=require('node:test')
const assert=require('node:assert/strict')
const fs=require('node:fs')
require('./harmonics.g.js')
const tau=2*Math.PI
function near(a,b) {assert.ok(Math.abs(a-b)<1e-6,a+' != '+b)}
function materialize(xs) {return Array.from({length:xs.Count()},(_,i)=>xs.At(i))}

test('the embedded Plato source matches both libraries',()=>{
  for(const file of ['plato/harmonics.plato','../sound-lab/signals/fourier.plato']) {
    const source=fs.readFileSync(__dirname+'/'+file,'utf8').replaceAll('\r\n','\n')
    assert.ok(fs.readFileSync(__dirname+'/harmonics.g.js','utf8').includes(JSON.stringify(source)))
  }
})
test('a fifth has two root cycles and three upper cycles in one buffer',()=>{
  const duet=(2).IntervalPair(45,.25)
  const table=duet.SynthesizePair((256).SketchStart(true).Values.AnalyzeWave(0),2048)
  materialize(table.Samples).forEach((value,i)=>{
    const t=tau*i/2048
    near(value,.75*Math.sin(2*t)+.25*Math.sin(3*t+Math.PI/4))
    near(table.Axes.At(i).V,Math.cos(2*t))
    near(table.Axes.At(i).T,Math.cos(3*t+Math.PI/4))
  })
})
test('Fourier synthesis drops DC and recovers the selected partials',()=>{
  const raw=new Plato.Arr(256,i=>.1+.5*Math.cos(tau*i/256)-.25*Math.sin(3*tau*i/256))
  const terms=raw.AnalyzeWave(3)
  materialize(raw).forEach((v,i)=>near(terms.RebuildWave(tau*i/256),v-.1))
  near(raw.AnalyzeWave(1).RebuildWave(tau/4),0)
})
test('a square wave stays bounded and clearing gives silence',()=>{
  const duet=(5).IntervalPair(0,1)
  const wave=new Plato.Arr(256,i=>i<128?-1:1)
  const samples=materialize(duet.SynthesizePair(wave.AnalyzeWave(32),2048).Samples)
  near(Math.max(...samples),1)
  near(Math.min(...samples),-1)
  const empty=(256).SketchStart(false).Values.AnalyzeWave(32)
  assert.ok(materialize(duet.SynthesizePair(empty,2048).Samples).every(x=>x===0))
})
test('drawing, epicycles, projection and changing modes work without a canvas',()=>{
  const drawing=(256).SketchStart(false).StrokeWave(.5,0,true).StrokeWave(.25,1,false)
  near(drawing.Values.At(96),0)
  const state=new Plato.WaveEditor(0,false,0).SelectTrace(3).TickTrace(1)
  assert.equal(state.Custom,true)
  near(state.Clock,.05)
  const terms=drawing.Values.AnalyzeWave(5)
  const scene=terms.TraceCircles(state.Clock,800,600)
  near(scene.Wheels.At(4).Tip.Y,scene.Line.At(0).Y)
  const table=(1).IntervalPair(30,.5).SynthesizePair(terms,128)
  for(let mode=0;mode<3;mode++) {
    const path=state.SelectTrace(mode).Ribbon(.5,3).DrawStrand(table.Axes,1)
    assert.ok(materialize(path).every(p=>Number.isFinite(p.X+p.Y)))
  }
})
