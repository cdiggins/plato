'use strict'
const $=id=>document.getElementById(id)
const form=$('sculpture'), wave=$('wave')
const shapes=['Linked rings','Hollow cube','Orb cluster']
const buttons=Array.from($('choices').children)
let view=(0).StartSculpture(),model,context,gain,oscillator,playing=false
let refine,frame,values,samples
function drawWave() {
  wave.width=wave.clientWidth*2
  wave.height=wave.clientHeight*2
  const c=wave.getContext('2d'),w=wave.width,h=wave.height
  c.fillStyle='#3e384d'
  for(let i=0;i<32;i++)c.fillRect(i*w/32,0,2,h)
  c.fillRect(0,h/2,w,2)
  c.beginPath()
  const path=samples.SlicePath(w,h)
  for(let i=0;i<path.Count();i++) {
    const point=path.At(i)
    c.lineTo(point.X,point.Y)
  }
  c.strokeStyle='#ffe073'
  c.lineWidth=4
  c.stroke()
}
function volume() {
  if(gain) gain.gain.setTargetAtTime(model.OutputGain(playing),context.currentTime,.012)
}
function sound() {
  if(!playing)return
  const pitch=model.Pitch
  const {real,imag}=spectrum(values,model.PartialLimit(context.sampleRate))
  oscillator.setPeriodicWave(context.createPeriodicWave(real,imag,{disableNormalization:true}))
  oscillator.frequency.setTargetAtTime(pitch,context.currentTime,.01)
}
$('play').onclick=async()=>{
  try {
    if(!context) {
      context=new AudioContext()
      oscillator=context.createOscillator()
      gain=context.createGain()
      gain.gain.value=0
      oscillator.connect(gain).connect(context.destination)
      oscillator.start()
    }
    await context.resume()
    playing=!playing
    sound()
    volume()
    $('play').textContent=playing?'Ⅱ  Pause sound':'▶  Play sound'
  } catch(error) { document.querySelector('small').textContent='Audio unavailable. '+error.message }
}
const paint=measured('Surface draw',function(sdf,n) {
  const c=form.getContext('2d')
  form.width=form.height=n
  const image=c.createImageData(n,n)
  render(sdf,image.data,n)
  c.putImageData(image,0,0)
})
function update(solid=true,preview=false) {
  model=view.AdjustForm(+$('size').value,+$('blend').value,+$('height').value,+$('pitch').value,+$('volume').value)
  const sdf=model.Surface()
  const shape=view.Shape
  if(solid) {
    clearTimeout(refine)
    if(preview) {
      paint(sdf,152)
      refine=setTimeout(()=>paint(sdf,640),120)
    } else paint(sdf,640)
  }
  buttons.forEach((button,i)=>button.setAttribute('aria-pressed',shape===i))
  document.querySelector('b').textContent='0'+(shape+1)+' / '+shapes[shape]
  $('line').style.top=model.ScanPercent()+'%'
  $('thickness').value=model.Size.toFixed(2)
  $('radius').value=model.Blend.toFixed(2)
  $('offset').value=model.Height.toFixed(2)
  $('hz').value=$('pitch').value+' Hz'
  for(const input of document.querySelectorAll('input'))
    input.style.setProperty('--level',100*(input.value-input.min)/((input.max||100)-input.min)+'%')
  values=scan(sdf,model.Height)
  samples=new Plato.Arr(values.length,i=>values[i])
  $('period').textContent=samples.HasSignal()?model.PeriodMs().toFixed(2)+' ms / cycle':'Empty slice'
  drawWave()
  sound()
}
function rotate(){
  if(!frame)frame=requestAnimationFrame(()=>{frame=0;update(true,true)})
}
buttons.forEach((button,i)=>button.onclick=()=>{view=view.SetForm(i);update()})
for(const input of document.querySelectorAll('input'))input.oninput=()=>{
  if(input.id==='size'||input.id==='blend')rotate()
  else update(false)
  if(input.id==='volume')volume()
}
let start
form.onpointerdown=e=>{
  form.setPointerCapture(e.pointerId)
  start={x:e.clientX,y:e.clientY,view}
}
form.onpointermove=e=>{
  if(!form.hasPointerCapture(e.pointerId))return
  view=start.view.DragForm(e.clientX,e.clientY,start.x,start.y)
  rotate()
}
form.onkeydown=e=>{
  if(!e.key.startsWith('Arrow'))return
  e.preventDefault()
  view=view.TurnForm(e.key==='ArrowLeft',e.key==='ArrowRight',e.key==='ArrowUp',e.key==='ArrowDown')
  rotate()
}
$('reset').onclick=()=>{
  view=(0).StartSculpture()
  for(const input of document.querySelectorAll('input:not(#volume)'))input.value=input.defaultValue
  update()
}
$('code').onclick=inspectInstrument
window.addEventListener('resize',drawWave)
update()
