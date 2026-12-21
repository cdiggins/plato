const test=require('node:test')
const assert=require('node:assert/strict')
const fs=require('node:fs')
require('./plate.g.js')
const {mode,settle}=require('./model.js')

test('embedded source agrees with the Plato library',()=>{
  const src=fs.readFileSync(__dirname+'/plato/plate.plato','utf8').replaceAll('\r\n','\n')
  assert.ok(fs.readFileSync(__dirname+'/plate.g.js','utf8').includes(JSON.stringify(src)))
})
test('the plate frequency is symmetric and scales with inverse area',()=>{
  assert.equal((3).ModeHz(5,2.4,.5),326.4)
  assert.equal((3).ModeHz(5,2.4,.5),4*(5).ModeHz(3,2.4,1))
})
test('edges remain still and driving at a shared node gives silence',()=>{
  const field=mode(3,5,.5,.5)
  assert.equal(field.value(.5,.5),1)
  for(const x of [0,1])assert.ok(Math.abs(field.value(x,.3))<1e-10)
  const quiet=mode(2,4,.5,.5)
  assert.ok(quiet.strength<1e-6)
  assert.equal(quiet.value(.25,.7),0)
})
test('sand accumulates in low amplitude regions without leaving the plate',()=>{
  let seed=14
  const random=()=>((seed=Math.imul(1664525,seed)+1013904223>>>0)/4294967296)
  const points=Float32Array.from({length:2000},random)
  const shape=mode(3,5,.5,.5)
  const total=()=>{
    let sum=0
    for(let i=0;i<points.length;i+=2)sum+=Math.abs(shape.value(points[i],points[i+1]))
    return sum
  }
  const start=total()
  for(let i=0;i<50;i++)settle(points,shape,random)
  assert.ok(total()<start*.1)
  assert.ok(points.every(v=>v>=0 && v<=1))
})
