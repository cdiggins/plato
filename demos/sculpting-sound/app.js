'use strict'
const $=id=>document.getElementById(id)
const form=$('sculpture'), wave=$('wave')
const shapes=['Linked rings','Hollow cube','Orb cluster']
const buttons=Array.from($('choices').children)
let shape=0,yaw=.54,tilt=.41,context,gain,oscillator,playing=false
let refine,frame,values
function drawWave() {
  wave.width=wave.clientWidth*2
  wave.height=wave.clientHeight*2
  const c=wave.getContext('2d'),w=wave.width,h=wave.height
  c.fillStyle='#3e384d'
  for(let i=0;i<32;i++)c.fillRect(i*w/32,0,2,h)
  c.fillRect(0,h/2,w,2)
  c.beginPath()
  for(let i=0;i<=values.length;i++)c.lineTo(i*w/values.length,h*(.5-values[i%values.length]))
  c.strokeStyle='#ffe073'
  c.lineWidth=4
  c.stroke()
}
function volume() {
  if(gain) gain.gain.setTargetAtTime(playing ? +$('volume').value*.003 : 0,context.currentTime,.012)
}
function sound() {
  if(!playing)return
  const pitch=+$('pitch').value
  const {real,imag}=spectrum(values,Math.min(96,Math.floor(context.sampleRate*.49/pitch)))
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
function paint(sdf,n) {
  const c=form.getContext('2d')
  form.width=form.height=n
  const image=c.createImageData(n,n)
  render(sdf,image.data,n)
  c.putImageData(image,0,0)
}
function update(solid=true,preview=false) {
  const size=$('size').value/100, blend=$('blend').value/100,height=$('height').value/100
  const sdf=field({shape,yaw,tilt,size,blend})
  if(solid) {
    clearTimeout(refine)
    if(preview) {
      paint(sdf,152)
      refine=setTimeout(()=>paint(sdf,640),120)
    } else paint(sdf,640)
  }
  buttons.forEach((button,i)=>button.setAttribute('aria-pressed',shape===i))
  document.querySelector('b').textContent='0'+(shape+1)+' / '+shapes[shape]
  $('line').style.top=100*(.5-height/span)+'%'
  $('thickness').value=size.toFixed(2)
  $('radius').value=blend.toFixed(2)
  $('offset').value=height.toFixed(2)
  $('hz').value=$('pitch').value+' Hz'
  for(const input of document.querySelectorAll('input'))
    input.style.setProperty('--level',100*(input.value-input.min)/((input.max||100)-input.min)+'%')
  values=scan(sdf,height)
  $('period').textContent=values.some(x=>Math.abs(x)>.0001)?(1000/$('pitch').value).toFixed(2)+' ms / cycle':'Empty slice'
  drawWave()
  sound()
}
function rotate(){
  if(!frame)frame=requestAnimationFrame(()=>{frame=0;update(true,true)})
}
buttons.forEach((button,i)=>button.onclick=()=>{shape=i;update()})
for(const input of document.querySelectorAll('input'))input.oninput=()=>{
  if(input.id==='size'||input.id==='blend')rotate()
  else update(false)
  if(input.id==='volume')volume()
}
let start
form.onpointerdown=e=>{
  form.setPointerCapture(e.pointerId)
  start={x:e.clientX,y:e.clientY,yaw,tilt}
}
form.onpointermove=e=>{
  if(!form.hasPointerCapture(e.pointerId))return
  yaw=start.yaw-(e.clientX-start.x)*.012
  tilt=start.tilt-(e.clientY-start.y)*.012
  rotate()
}
form.onkeydown=e=>{
  if(!e.key.startsWith('Arrow'))return
  e.preventDefault()
  yaw+=.12*((e.key==='ArrowLeft')-(e.key==='ArrowRight'))
  tilt+=.12*((e.key==='ArrowUp')-(e.key==='ArrowDown'))
  rotate()
}
$('reset').onclick=()=>{
  shape=0;yaw=.54;tilt=.41
  for(const input of document.querySelectorAll('input:not(#volume)'))input.value=input.defaultValue
  update()
}
$('code').onclick=()=>{
  document.querySelector('pre').textContent=platoSource
  document.querySelector('dialog').showModal()
}
$('close').onclick=()=>document.querySelector('dialog').close()
window.addEventListener('resize',drawWave)
update()
