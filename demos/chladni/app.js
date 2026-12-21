'use strict'
const $=id=>document.getElementById(id)
const canvas=$('sand'), ctx=canvas.getContext('2d'), size=canvas.width
const points=new Float32Array(54000)
const presets=[[1,3],[2,4],[3,5],[3,7],[4,8],[5,9]]
let x=.5,y=.5,shape,frequency,showField=false,fieldPixels,remaining=0
let audio,tone,gain,playing=false
const reduced=matchMedia('(prefers-reduced-motion: reduce)')
const clamp=v=>Math.min(.99,Math.max(.01,v))

function scatter(){
  for(let i=0;i<points.length;i++)points[i]=Math.random()
  remaining=110
}

function render(){
  ctx.fillStyle='#0c1116'
  ctx.fillRect(0,0,size,size)
  if(showField)ctx.putImageData(fieldPixels,0,0)
  const colors=['#c77d31a8','#ffca6fb8','#fff0b7df']
  for(let j=0;j<3;j++) {
    ctx.fillStyle=colors[j]
    for(let i=j*2;i<points.length;i+=6)
      ctx.fillRect(points[i]*size,points[i+1]*size,1.8,1.8)
  }
}

function field(){
  const count=256
  const tile=document.createElement('canvas')
  tile.width=tile.height=count
  const c=tile.getContext('2d'), pixels=c.createImageData(count,count)
  for(let j=0;j<count;j++)for(let i=0;i<count;i++){
    const z=shape.value(i/count,j/count), k=(j*count+i)*4
    const [r,g,b]=z>0?[20,125,135]:[115,70,155]
    pixels.data[k]=12+r*Math.abs(z)
    pixels.data[k+1]=17+g*Math.abs(z)
    pixels.data[k+2]=22+b*Math.abs(z)
    pixels.data[k+3]=255
  }
  c.putImageData(pixels,0,0)
  ctx.drawImage(tile,0,0,size,size)
  fieldPixels=ctx.getImageData(0,0,size,size)
}

function animate(){
  if(remaining>0){
    settle(points,shape)
    remaining--
    render()
  }
  requestAnimationFrame(animate)
}

function volume(){
  $('gain').textContent=$('volume').value+'%'
  if(gain)gain.gain.setTargetAtTime(playing ? .0016*$('volume').value*Math.min(1,shape.strength) : 0,audio.currentTime,.015)
}
function tune(){
  const m=+$('m').value, n=+$('n').value
  frequency=m.ModeHz(n,+$('material').value,$('edge').value/100)
  $('width').textContent=$('edge').value+' cm'
  $('hz').textContent=frequency.toFixed(1)
  if(tone)tone.frequency.setTargetAtTime(frequency,audio.currentTime,.02)
}
function update(){
  const m=+$('m').value, n=+$('n').value
  $('mVal').textContent=m
  $('nVal').textContent=n
  $('driver').style.left=x*100+'%'
  $('driver').style.top=y*100+'%'
  shape=mode(m,n,x,y)
  $('info').textContent=shape.strength<1e-6 ?
    'The driver is on a node. Move it off the line to excite this mode.' :
    'Sand collects where the plate stays still. The field colors show regions vibrating in opposite directions.'
  Array.from($('presets').children).forEach((button,i)=>{
    button.setAttribute('aria-pressed',m===presets[i][0] && n===presets[i][1])
  })
  tune()
  volume()
  if(showField)field()
  scatter()
  if(reduced.matches) {
    for(let i=0;i<55;i++)settle(points,shape)
    remaining=0
  }
  render()
}

for(const [m,n] of presets){
  const button=document.createElement('button')
  button.textContent=m+' × '+n
  button.onclick=()=>{
    $('m').value=m
    $('n').value=n
    x=y=m%2===0 ? .38 : .5
    update()
  }
  $('presets').append(button)
}

$('m').oninput=$('n').oninput=()=>{
  if(mode(+$('m').value,+$('n').value,x,y).strength<1e-6)x=y=.37
  update()
}
$('edge').oninput=$('material').onchange=tune
$('volume').oninput=volume
$('field').onclick=()=>{
  showField=!showField
  $('field').setAttribute('aria-pressed',showField)
  $('field').textContent=showField?'Hide field':'Show field'
  if(showField)field()
  render()
}
$('scatter').onclick=scatter
$('play').onclick=async()=>{
  try {
    if(!audio){
      audio=new AudioContext()
      gain=audio.createGain()
      gain.gain.value=0
      tone=audio.createOscillator()
      tone.frequency.value=frequency
      tone.connect(gain).connect(audio.destination)
      tone.start()
    }
    await audio.resume()
    playing=!playing
    $('play').textContent=playing?'Ⅱ  Stop tone':'▶  Play tone'
    volume()
  } catch {
    $('info').textContent='Audio unavailable in this browser.'
  }
}

function move(event){
  const rect=canvas.getBoundingClientRect()
  x=clamp((event.clientX-rect.left)/rect.width)
  y=clamp((event.clientY-rect.top)/rect.height)
  update()
}
canvas.onpointerdown=e=>{canvas.setPointerCapture(e.pointerId);move(e)}
canvas.onpointermove=e=>{if(canvas.hasPointerCapture(e.pointerId))move(e)}
canvas.onkeydown=e=>{
  const direction={ArrowLeft:[-1,0],ArrowRight:[1,0],ArrowUp:[0,-1],ArrowDown:[0,1]}[e.key]
  if(!direction)return
  e.preventDefault()
  x=clamp(x+.01*direction[0])
  y=clamp(y+.01*direction[1])
  update()
}
$('source').onclick=()=>{
  document.querySelector('pre').textContent=platoSource
  document.querySelector('dialog').showModal()
}
$('close').onclick=()=>document.querySelector('dialog').close()
update()
if(!reduced.matches)for(let i=0;i<38;i++)settle(points,shape)
render()
animate()
