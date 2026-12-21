'use strict'
const $=id=>document.getElementById(id)
const canvas=$('scene'), ctx=canvas.getContext('2d')
const instruments=[
  ['Möbius strip','The strip has one side. Follow a lane through the half twist and its pitch mirrors on the next lap. Two laps restore the melody.'],
  ['Torus','Two loops run at different speeds. The melody wraps every 16 steps and a low C rings every 6. They meet again after three laps.'],
  ['Trefoil knot','Three voices trace the knot. The melody returns four steps later an octave lower, then four steps later an octave higher.']
]
const initial=[0,2,3,-1,5,4,2,3,1,-1,3,6,4,3,2,-1]
const palette=['#69e1ff','#75aeff','#ae96ff','#f28bf8','#ff8faa','#ffc381','#e6ff82']
let mode=0,pattern=initial.slice(),playing=false,step=0,active=[],timer
let yaw=-.8,tilt=.61,spinning=!matchMedia('(prefers-reduced-motion: reduce)').matches
let audio,master,mesh=[],targets=[],dirty=true
const nav=document.querySelector('nav')
const cells=[]
for(let lane=6;lane>=0;lane--) {
  const note=document.createElement('span')
  note.textContent=notes[lane]
  $('grid').append(note)
  for(let column=0;column<16;column++) {
    const button=document.createElement('button')
    button.setAttribute('aria-label',notes[lane]+', step '+(column+1))
    button.style.setProperty('--note',palette[lane])
    button.onclick=()=>{
      pattern[column]=pattern[column]===lane?-1:lane
      if(pattern[column]>=0) audition(lane,column)
      refresh()
    }
    $('grid').append(button)
    cells.push({column,lane,button})
  }
}

function refresh() {
  for(const {column,lane,button} of cells) {
    button.setAttribute('aria-pressed',pattern[column]===lane)
    button.classList.toggle('now',playing && column===step%16)
  }
  $('lap').textContent='Lap '+(Math.floor(step/16)+1)+' · '+(mode===0&&step%32>=16?'Inverted':notes[active[0]?.lane]||'Rest')
  $('play').textContent=playing?'Ⅱ  Pause':'▶  Play loop'
  $('spin').textContent=spinning?'Pause spin':'Spin'
  dirty=true
}
function setup(index) {
  mode=index
  Array.from(nav.children).forEach((b,i)=>b.setAttribute('aria-pressed',i===mode))
  $('mode').textContent='Instrument 0'+(mode+1)
  ;[$('name').textContent,$('story').textContent]=instruments[mode]
  mesh=Array.from({length:161},(_,i)=>
    Array.from({length:25},(_,j)=>point(mode,tau*i/160,j/24)))
  step=0
  active=[]
  if(playing)tick()
  else refresh()
}
Array.from(nav.children).forEach((b,i)=>b.onclick=()=>setup(i))

function enableAudio() {
  try {
    if(!audio) {
      audio=new AudioContext()
      master=audio.createGain()
      master.connect(audio.destination)
      master.gain.value=$('volume').value/100
    }
    audio.resume().catch(report)
    return true
  } catch(error) { report(error); return false }
}
function report(error) {
  document.querySelector('[role=alert]').textContent='Audio unavailable. '+error.message
}
function tone(lane,rate) {
  const t=audio.currentTime
  const osc=audio.createOscillator(), envelope=audio.createGain()
  osc.type=rate<1?'triangle':'sine'
  osc.frequency.value=pitch(lane)*rate
  envelope.gain.setValueAtTime(0,t)
  envelope.gain.linearRampToValueAtTime(rate===1?.18:.09,t+.012)
  envelope.gain.exponentialRampToValueAtTime(.0001,t+1.4)
  osc.connect(envelope).connect(master)
  osc.start(t)
  osc.stop(t+1.45)
}
function audition(lane,column) {
  if(enableAudio())tone(lane,1)
  if(!playing)active=[{lane,column}]
  refresh()
}
function tick() {
  clearTimeout(timer)
  active=voices(mode,pattern,step)
  for(const voice of active)tone(voice.lane,voice.rate)
  refresh()
  timer=setTimeout(()=>{step++;tick()},30000/$('tempo').value)
}
$('play').onclick=()=>{
  if(playing) {
    clearTimeout(timer)
    playing=false
    refresh()
  } else if(enableAudio()) {
    playing=true
    tick()
  }
}
$('tempo').oninput=()=>$('bpm').value=$('tempo').value+' BPM'
$('volume').oninput=()=>{
  $('level').value=$('volume').value+'%'
  if(master)master.gain.setTargetAtTime($('volume').value/100,audio.currentTime,.015)
}
$('spin').onclick=()=>{spinning=!spinning;refresh()}
$('shuffle').onclick=()=>{
  pattern=pattern.map(()=>Math.floor(Math.random()*8)-1)
  refresh()
}
$('reset').onclick=()=>{
  yaw=-.8
  tilt=.61
  pattern=initial.slice()
  $('tempo').value=100
  $('tempo').oninput()
  setup(0)
}

function draw() {
  const w=canvas.clientWidth,h=canvas.clientHeight,dpr=Math.min(devicePixelRatio,2)
  if(canvas.width!==Math.round(w*dpr)||canvas.height!==Math.round(h*dpr)){
    canvas.width=Math.round(w*dpr)
    canvas.height=Math.round(h*dpr)
  }
  ctx.setTransform(dpr,0,0,dpr,0,0)
  const radius=Math.min(w*.445,(h-55)*.59)
  const bg=ctx.createRadialGradient(w/2,h/2,0,w/2,h/2,w*.6)
  bg.addColorStop(0,'#1b2340')
  bg.addColorStop(1,'#080f1a')
  ctx.fillStyle=bg
  ctx.fillRect(0,0,w,h)
  ctx.fillStyle='#b5cbff30'
  for(let x=w/2%26;x<w;x+=26)for(let y=h/2%26;y<h;y+=26)ctx.fillRect(x,y,1,1)
  const c=Math.cos(yaw),s=Math.sin(yaw),ct=Math.cos(tilt),st=Math.sin(tilt)
  function project([x,y,z]) {
    const a=c*x-s*z,b=s*x+c*z
    const depth=b*ct-y*st
    const k=radius/(1-.13*depth)
    return [w/2+k*a,h*.51+k*(y*ct+b*st),depth]
  }
  const rows=mesh.map(row=>row.map(project))
  const faces=[]
  for(let i=0;i<160;i++)for(let j=0;j<24;j++){
    const a=rows[i][j],b=rows[i+1][j],d=rows[i][j+1],e=rows[i+1][j+1]
    faces.push({a,b,d,e,i,j,z:(a[2]+b[2]+d[2]+e[2])/4})
  }
  faces.sort((a,b)=>a.z-b.z)
  for(const {a,b,d,e,i,j,z} of faces) {
    const hue=205+95*Math.sin(tau*i/160)+65*j/24
    ctx.beginPath()
    ctx.moveTo(a[0],a[1]);ctx.lineTo(b[0],b[1])
    ctx.lineTo(e[0],e[1]);ctx.lineTo(d[0],d[1]);ctx.closePath()
    ctx.fillStyle='hsl('+hue+' 64% '+(25+z*12)+'%)'
    ctx.fill()
    ctx.lineWidth=i%10===0?1.1:.55
    ctx.strokeStyle='hsla('+hue+',95%,75%,'+(.45+z*.25)+')'
    ctx.stroke()
  }
  targets=[]
  function bead(column,lane,lit) {
    const [x,y,z]=rows[column*10][mode===0?lane*4:lane*3+3]
    if(!lit)targets.push({column,lane,x,y,z})
    if(!lit && pattern[column]!==lane)return
    ctx.fillStyle=lit?'#fff':palette[lane]
    ctx.shadowColor=ctx.fillStyle
    ctx.shadowBlur=lit?24:9
    ctx.beginPath()
    ctx.arc(x,y,lit?9:4.8+z,0,tau)
    ctx.fill()
    ctx.shadowBlur=0
    ctx.strokeStyle=lit?'#e6ff82':'#080c18'
    ctx.lineWidth=lit?3:1.4
    ctx.stroke()
  }
  for(let column=0;column<16;column++)for(let lane=0;lane<7;lane++)bead(column,lane,false)
  for(const {column,lane} of active)bead(column,lane,true)
}

let pointer=null
canvas.onpointerdown=e=>{
  canvas.setPointerCapture(e.pointerId)
  pointer={x:e.clientX,y:e.clientY,yaw,tilt,moved:false}
}
canvas.onpointermove=e=>{
  if(!pointer)return
  const dx=e.clientX-pointer.x,dy=e.clientY-pointer.y
  if(Math.hypot(dx,dy)<5&&!pointer.moved)return
  pointer.moved=true
  yaw=pointer.yaw+dx*.01
  tilt=pointer.tilt+dy*.01
  dirty=true
}
canvas.onpointercancel=()=>pointer=null
canvas.onpointerup=e=>{
  if(pointer&&!pointer.moved) {
    const rect=canvas.getBoundingClientRect()
    const distance=p=>Math.hypot(p.x+rect.left-e.clientX,p.y+rect.top-e.clientY)
    const hit=targets.sort((a,b)=>distance(a)-distance(b))[0]
    if(hit&&distance(hit)<60)audition(hit.lane,hit.column)
  }
  pointer=null
}
let last=0
function animate(t) {
  if(spinning&&!pointer&&t-last>=32) {
    yaw+=Math.min(t-last,80)*.00022
    last=t
    dirty=true
  }
  if(dirty){draw();dirty=false}
  requestAnimationFrame(animate)
}
new ResizeObserver(()=>dirty=true).observe(canvas)
const dialog=document.querySelector('dialog')
$('source').onclick=()=>{
  document.querySelector('pre').textContent=platoSource
  dialog.showModal()
}
$('close').onclick=()=>dialog.close()
$('tempo').oninput()
$('volume').oninput()
setup(0)
draw()
requestAnimationFrame(animate)
