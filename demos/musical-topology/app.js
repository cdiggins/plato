'use strict'
const $=id=>document.getElementById(id)
const canvas=$('scene'), ctx=canvas.getContext('2d')
const instruments=[
  ['Möbius strip','The strip has one side. Follow a lane through the half twist and its pitch mirrors on the next lap. Two laps restore the melody.'],
  ['Torus','Two loops run at different speeds. The melody wraps every 16 steps and a low C rings every 6. They meet again after three laps.'],
  ['Trefoil knot','Three voices trace the knot. The melody returns four steps later an octave lower, then four steps later an octave higher.']
]
let score=(0).TopologyStart()
let camera=(!matchMedia('(prefers-reduced-motion: reduce)').matches).TopologyCamera()
let audio,master,mesh,image,timer,dirty=true,active=new Plato.Arr(0,()=>null)
const nav=document.querySelector('nav')
const cells=[]
function each(array,f) {
  for(let i=0;i<array.Count();i++)f(array.At(i),i)
}
each(score.TopologyGrid(),cell=>{
  if(cell.Column===0) {
    const note=document.createElement('span')
    note.textContent=cell.Note
    $('grid').append(note)
  }
  const button=document.createElement('button')
  button.setAttribute('aria-label',cell.Note+', step '+(cell.Column+1))
  button.style.setProperty('--note',cell.Tint)
  button.onclick=()=>{
    score=score.TopologyEdit(cell.Column,cell.Lane)
    if(score.TopologyTile(cell.Column,cell.Lane).Selected)audition(cell)
    refresh()
  }
  $('grid').append(button)
  cells.push(button)
})
function refresh() {
  each(score.TopologyGrid(),(cell,i)=>{
    cells[i].setAttribute('aria-pressed',cell.Selected)
    cells[i].classList.toggle('now',cell.Current)
  })
  const label=active.Count()?active.At(0).Lane.TopologyNote():'Rest'
  $('lap').textContent='Lap '+score.TopologyLap()+' · '+(score.TopologyInverted()?'Inverted':label)
  $('play').textContent=score.Playing?'Ⅱ  Pause':'▶  Play loop'
  $('spin').textContent=camera.Spin?'Pause spin':'Spin'
  $('tempo').value=score.Tempo
  $('bpm').value=score.Tempo+' BPM'
  dirty=true
}
function setup(index) {
  clearTimeout(timer)
  score=score.TopologySelect(index)
  Array.from(nav.children).forEach((b,i)=>b.setAttribute('aria-pressed',i===index))
  $('mode').textContent='Instrument 0'+(index+1)
  ;[$('name').textContent,$('story').textContent]=instruments[index]
  mesh=index.TopologyMesh()
  active=new Plato.Arr(0,()=>null)
  if(score.Playing)tick()
  else refresh()
}
Array.from(nav.children).forEach((b,i)=>b.onclick=()=>setup(i))
function enableAudio() {
  try {
    if(!audio) {
      audio=new AudioContext()
      master=audio.createGain()
      master.connect(audio.destination)
      master.gain.value=(+$('volume').value).TopologyVolume()
    }
    audio.resume().catch(report)
    return true
  } catch(error) { report(error); return false }
}
function report(error) {
  document.querySelector('[role=alert]').textContent='Audio unavailable. '+error.message
}
function tone(voice) {
  const t=audio.currentTime
  const osc=audio.createOscillator(), envelope=audio.createGain()
  osc.type=voice.Wave
  osc.frequency.value=voice.Hertz
  envelope.gain.setValueAtTime(0,t)
  envelope.gain.linearRampToValueAtTime(voice.Gain,t+voice.Attack)
  envelope.gain.exponentialRampToValueAtTime(.0001,t+voice.Release)
  osc.connect(envelope).connect(master)
  osc.start(t)
  osc.stop(t+voice.Stop)
}
function audition(cell) {
  const voice=cell.Lane.TopologyTone(cell.Column,1)
  if(enableAudio())tone(voice)
  if(!score.Playing)active=new Plato.Arr(1,()=>voice)
  refresh()
}
function tick() {
  active=score.TopologyVoices()
  each(active,tone)
  refresh()
  timer=setTimeout(()=>{score=score.TopologyAdvance();tick()},score.TopologyDelay())
}
$('play').onclick=()=>{
  if(!score.Playing&&!enableAudio())return
  score=score.TopologyPlay()
  clearTimeout(timer)
  if(score.Playing)tick()
  else refresh()
}
$('tempo').oninput=()=>{
  score=score.TopologyTempo(+$('tempo').value)
  refresh()
}
$('volume').oninput=()=>{
  $('level').value=$('volume').value+'%'
  if(master)master.gain.setTargetAtTime((+$('volume').value).TopologyVolume(),audio.currentTime,.015)
}
$('spin').onclick=()=>{camera=camera.TopologySpin();refresh()}
$('shuffle').onclick=()=>{
  score=score.TopologyShuffle(crypto.getRandomValues(new Uint16Array(1))[0])
  refresh()
}
$('reset').onclick=()=>{
  camera=camera.Spin.TopologyCamera()
  score=(0).TopologyStart()
  setup(0)
}
function bead(b) {
  if(!b.Visible)return
  ctx.fillStyle=b.Color
  ctx.shadowColor=b.Color
  ctx.shadowBlur=b.Blur
  ctx.beginPath()
  ctx.arc(b.Center.X,b.Center.Y,b.Radius,0,2*Math.PI)
  ctx.fill()
  ctx.shadowBlur=0
  ctx.strokeStyle=b.Edge
  ctx.lineWidth=b.Width
  ctx.stroke()
}
const draw=measured('Mesh draw',function() {
  const w=canvas.clientWidth,h=canvas.clientHeight,dpr=Math.min(devicePixelRatio,2)
  if(canvas.width!==Math.round(w*dpr)||canvas.height!==Math.round(h*dpr)){
    canvas.width=Math.round(w*dpr)
    canvas.height=Math.round(h*dpr)
  }
  ctx.setTransform(dpr,0,0,dpr,0,0)
  ctx.clearRect(0,0,w,h)
  image=score.TopologyRender(camera,mesh,active,w,h)
  each(image.Faces,f=>{
    ctx.beginPath()
    ctx.moveTo(f.A.X,f.A.Y);ctx.lineTo(f.B.X,f.B.Y)
    ctx.lineTo(f.C.X,f.C.Y);ctx.lineTo(f.D.X,f.D.Y);ctx.closePath()
    ctx.fillStyle='hsl('+f.Hue+' 64% '+f.Light+'%)'
    ctx.fill()
    ctx.lineWidth=f.Width
    ctx.strokeStyle='hsla('+f.Hue+',95%,75%,'+f.Alpha+')'
    ctx.stroke()
  })
  each(image.Targets,bead)
  each(image.Markers,bead)
})
let pointer=null
canvas.onpointerdown=e=>{
  canvas.setPointerCapture(e.pointerId)
  pointer={x:e.clientX,y:e.clientY,camera,moved:false}
}
canvas.onpointermove=e=>{
  if(!pointer)return
  const dx=e.clientX-pointer.x,dy=e.clientY-pointer.y
  if(!dx.TopologyDrag(dy)&&!pointer.moved)return
  pointer.moved=true
  camera=pointer.camera.TopologyTurn(dx,dy)
  dirty=true
}
canvas.onpointercancel=()=>pointer=null
canvas.onpointerup=e=>{
  if(pointer&&!pointer.moved) {
    const rect=canvas.getBoundingClientRect()
    const hit=image.TopologyPick(e.clientX-rect.left,e.clientY-rect.top)
    if(hit>=0)audition(image.Targets.At(hit))
  }
  pointer=null
}
let last=0
function animate(t) {
  if(camera.Spin&&!pointer&&t-last>=32) {
    camera=camera.TopologyRotate(t-last)
    last=t
    dirty=true
  }
  if(dirty){draw();dirty=false}
  requestAnimationFrame(animate)
}
new ResizeObserver(()=>dirty=true).observe(canvas)
$('source').onclick=inspectInstrument
$('volume').oninput()
setup(0)
draw()
requestAnimationFrame(animate)
