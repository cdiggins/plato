// Compare exported C# files against the checked-in TypeScript bundles.
import {readFileSync} from 'node:fs'
import {runInNewContext} from 'node:vm'
import assert from 'node:assert/strict'

function run(file,expression,context={}) {
  const bundle=readFileSync('demos/'+file+'.g.js','utf8')
  return runInNewContext(bundle+'\n;'+expression,context)
}

const shape=run('sculpting-sound/sculpt','(0).StartSculpture().AdjustForm(31,27,-11,110,35).Surface()')
const image=readFileSync('.temp/sound-lab/export/rings.bmp')
const size=image.readInt32LE(18)
assert.equal(image.readInt32LE(22),-size)
assert.equal(size,640)
const pixels=shape.RenderSurface(size)
let maxDiff=0
for(let i=0;i<pixels.Count();i++) {
  const p=pixels.At(i)
  const channels=Uint8ClampedArray.of(p.Blue,p.Green,p.Red)
  for(let j=0;j<3;j++)
    maxDiff=Math.max(maxDiff,Math.abs(channels[j]-image[54+i*4+j]))
}
console.log('Maximum 8-bit channel difference',maxDiff)
assert.ok(maxDiff<=1)

const wave=shape.SliceWave(-.11)
const values=Array.from({length:wave.Count()},(_,i)=>wave.At(i))
const cycle=run('harmonic-universe/harmonics',
  '(2).IntervalPair(45,.5).SynthesizePair(new Plato.Arr(values.length,i=>values[i]).AnalyzeWave(32),400).Samples',{values})
const audio=readFileSync('.temp/sound-lab/export/rings.wav')
assert.equal(audio.readUInt32LE(24),48000)
assert.equal(audio.length,44+144000*2)
const pcm=i=>audio.readInt16LE(44+2*i)
assert.equal(pcm(0),0)
assert.equal(pcm(143999),0)
let maxError=0
// Compare the sustained region. The native host ramps the edges separately.
for(let i=1200;i<144000-1200;i++)
  maxError=Math.max(maxError,Math.abs(pcm(i)-Math.trunc(cycle.At(i%cycle.Count())*12000)))
console.log('Maximum signed 16-bit sample difference',maxError)
assert.ok(maxError<=1)
