const test=require('node:test')
const assert=require('node:assert/strict')
require('./sculpt.g.js')
const {scan,render}=require('./field.js')
const field=({shape,yaw,tilt,size,blend})=>new Plato.SculptModel(
  new Plato.SculptureView(shape,yaw,tilt),size,blend,-.11,110,35).Surface()
const base={shape:0,size:.31,blend:.27,yaw:.54,tilt:.41}
const near=(x,y)=>assert.ok(Math.abs(x-y)<1e-6,x+' != '+y)

test('compiled distances have the correct sign and blend width',()=>{
  near((1).Ring(0,0,1,.2),-.2)
  near((0).Ring(0,0,1,.2),.8)
  near((0).Sphere(3,4,5),0)
  near((-.62).RoundedBox(-.62,-.62),-.79)
  near((0).Melt(0,.4),-.1)
  near((1).Melt(2,.3),1)
})
test('each preset produces a visible surface and a centered slice',()=>{
  for(let shape=0;shape<3;shape++) {
    const sdf=field({...base,shape})
    const pixels=new Uint8ClampedArray(64*64*4)
    render(sdf,pixels,64)
    assert.ok(pixels.filter((v,i)=>i%4===3&&v===255).length>400)
    const wave=scan(sdf,-.11)
    near(wave.reduce((a,b)=>a+b)/wave.length,0)
    assert.ok(Math.max(...wave)>.05)
    assert.ok(scan(sdf,2).every(v=>v===0))
    assert.notDeepEqual(wave,scan(field({...base,shape,yaw:1}),-.11))
  }
})
test('Web Audio coefficients recover sine and cosine amplitudes',()=>{
  const values=Array.from({length:256},(_,i)=>Math.sin(i*Math.PI/128)+.3*Math.cos(i*Math.PI/64))
  const {real,imag}=spectrum(values,4)
  near(real[2],.3)
  near(imag[1],1)
  near(real[0],0)
  near(imag[3],0)
})

test('the embedded Plato source matches the file',()=>{
  const fs=require('node:fs')
  const source=fs.readFileSync(__dirname+'/plato/sculpt.plato','utf8').replaceAll('\r\n','\n')
  assert.ok(fs.readFileSync(__dirname+'/sculpt.g.js','utf8').includes(JSON.stringify(source)))
})

test('drag and keyboard state agree and the displayed trace closes',()=>{
  const view=(0).StartSculpture()
  const model=view.TurnForm(false,true,false,false).AdjustForm(31,27,-11,110,35)
  near(model.View.Yaw,view.DragForm(10,0,0,0).Yaw)
  near(model.PartialLimit(8000),35)
  near(model.OutputGain(false),0)
  const values=model.Surface().SliceWave(model.Height)
  const path=values.SlicePath(640,100)
  near(path.At(0).Y,path.At(256).Y)
  near(path.At(256).X,640)
})
