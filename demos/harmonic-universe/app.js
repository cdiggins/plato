'use strict'
const $ = id => document.getElementById(id)
const size = 2048
const intervals = [
  [1,1,'Unison'], [2,1,'Octave'], [3,2,'Perfect fifth'],
  [4,3,'Perfect fourth'], [5,4,'Major third'], [7,5,'Tritone']
]
let interval = 2, view = 0, drawing = false, clock = 0
let moving = !matchMedia('(prefers-reduced-motion: reduce)').matches
const raw = Float64Array.from({length:256}, (_,i) => (tau*i/256).Voice(1,0))
const samples = new Float32Array(size)
let extent=1, terms = [], axes = [], dirty = true

function level(el) {
  el.style.setProperty('--level', 100*(el.value-el.min)/((el.max||100)-el.min)+'%')
}
function choose(group,index) {
  Array.from(group.children).forEach((button,i) => button.setAttribute('aria-pressed',i===index))
}
intervals.forEach(([p,q,title],i) => {
  const button = document.createElement('button')
  button.innerHTML = '<b>'+p+' : '+q+'</b>'+title
  button.onclick = () => { interval=i; update() }
  $('ratios').append(button)
})
const nav = document.querySelector('nav')
Array.from(nav.children).forEach((button,i) => button.onclick = () => {
  view=i
  if(view===3 && !drawing){drawing=true; editor()}
  choose(nav,i)
  dirty=true
})
const controls = [
  ['pitch','Root frequency',80,440,220,' Hz'],
  ['phase','Phase offset',0,360,45,'°'],
  ['balance','Voice mix',0,100,50,'%']
]
for (const [id,title,min,max,value] of controls) {
  $('sliders').insertAdjacentHTML('beforeend','<label>'+title+'<output id="'+id+'Value"></output>'+
    '<input type="range" id="'+id+'" min="'+min+'" max="'+max+'" value="'+value+'"></label>')
  $(id).oninput=update
}

function update() {
  const [p,q,title]=intervals[interval]
  const root=+$('pitch').value, phase=+$('phase').value*tau/360
  const mix=+$('balance').value/100
  choose($('ratios'),interval)
  $('name').textContent=title+' · '+p+':'+q
  $('tones').textContent=root+' Hz  +  '+ +(root*p/q).toFixed(2)+' Hz'
  for(const [id,,,,,unit] of controls) {
    level($(id))
    $(id+'Value').value=$(id).value+unit
  }
  // Keep the highest partial below Nyquist even at the highest pitch.
  const limit=Math.floor((context?.sampleRate||44100)*0.49*q/(root*p))
  $('count').max=Math.min(32,limit)
  level($('count'))
  $('n').value=$('count').value
  terms=drawing ? analyze(raw,+$('count').value) : []
  const result=synthesize(samples,p,q,phase,mix,terms)
  axes=result.axes
  extent=result.extent
  if(playing) sound(root/q)
  dirty=true
  scope()
}

// An integer number of cycles of each voice fits in one loop.
let context,master,current,playing=false
function fade() {
  if(!current) return
  const {source,gain}=current, now=context.currentTime
  gain.gain.cancelScheduledValues(now)
  gain.gain.setTargetAtTime(0,now,.008)
  source.stop(now+.06)
  current=null
}
function sound(hz) {
  fade()
  const source=context.createBufferSource(), gain=context.createGain()
  source.buffer=context.createBuffer(1,size,context.sampleRate)
  source.buffer.copyToChannel(samples,0)
  source.loop=true
  source.playbackRate.value=hz*size/context.sampleRate
  gain.gain.value=0
  gain.gain.setTargetAtTime(1,context.currentTime,.008)
  source.connect(gain).connect(master)
  source.start()
  current={source,gain}
}
$('volume').oninput=()=>{
  level($('volume'))
  if(master) master.gain.setTargetAtTime(.24*$('volume').value/100,context.currentTime,.015)
}
$('play').onclick=async()=>{
  try {
    if(!context) {
      context=new AudioContext()
      master=context.createGain()
      master.connect(context.destination)
      $('volume').oninput()
    }
    await context.resume()
    playing=!playing
    if(playing) update()
    else fade()
    $('play').textContent=playing?'Ⅱ  Pause sound':'▶  Play sound'
  } catch(error) {
    playing=false
    document.querySelector('small').textContent='Audio unavailable. '+error.message
  }
}

function canvas(id) {
  const el=$(id), w=el.clientWidth,h=el.clientHeight, scale=Math.min(devicePixelRatio,2)
  if(el.width!==Math.round(w*scale)||el.height!==Math.round(h*scale)){
    el.width=Math.round(w*scale)
    el.height=Math.round(h*scale)
  }
  const c=el.getContext('2d')
  c.setTransform(scale,0,0,scale,0,0)
  c.clearRect(0,0,w,h)
  return [c,w,h]
}
function plot() {
  const [c,w,h]=canvas('plot')
  c.translate(w/2,h/2)
  c.fillStyle='#9eacfa25'
  for(let x=0;x<w/2;x+=28) for(let y=0;y<h/2;y+=28)
    for(const i of [-1,1]) for(const j of [-1,1]) c.fillRect(x*i,y*j,1.2,1.2)
  if(view===3) {
    circles(c,w,h)
    return
  }
  const radius=Math.min(w*.45,(h-112)*.49) / (drawing ? extent : 1)
  const mix=$('balance').value/100
  const rotation=clock*.12
  const step=drawing?1:4
  c.globalCompositeOperation='lighter'
  for(let layer=0;layer<36;layer++) {
    const f=layer/35, angle=(f-.5)*(.75+.22*Math.sin(clock*.6))
    const a=Math.cos(angle), b=Math.sin(angle)
    const path=new Path2D()
    for(let i=0;i<size;i+=step) {
      const [u,v,s,t]=axes[i]
      const x=u*a+v*b, y=v*a-u*b
      let X,Y
      if(view===0) {
        X=x.Mix(s,mix)
        Y=y.Mix(-t,mix)
      } else if(view===1) {
        X=x*(1-mix)*1.35
        Y=s*mix*1.35
      } else {
        const r=s.KnotRadius()
        X=r*x
        Y=(r*y).KnotHeight(t,.95+angle+clock*.26)
      }
      path.lineTo(radius*X,radius*Y)
    }
    path.closePath()
    c.save()
    if(view!==1)c.rotate(rotation+angle*.23)
    const gradient=c.createLinearGradient(-radius,-radius*.35,radius,radius*.35)
    gradient.addColorStop(0,'#37f8cb')
    gradient.addColorStop(.28,'#329fff')
    gradient.addColorStop(.53,'#9452ff')
    gradient.addColorStop(.77,'#ff4895')
    gradient.addColorStop(1,'#ffc167')
    c.strokeStyle=gradient
    c.globalAlpha=.065
    c.lineWidth=6
    c.stroke(path)
    c.lineWidth=1.15
    c.globalAlpha=.65
    c.stroke(path)
    c.restore()
  }
  c.globalAlpha=1
  c.globalCompositeOperation='source-over'
}
// Each circle contributes one term of the drawn wave. Its tip's vertical
// coordinate equals the sum of all terms through that frequency.
function circles(c,w,h) {
  const theta=clock*1.7
  const total=terms.reduce((sum,[a,b])=>sum+Math.hypot(a,b),0)
  const radius=Math.min(w*.21,(h-120)*.44)/Math.max(1,total)
  let x=-w*.25,y=0
  c.lineWidth=1.5
  terms.forEach(([a,b],i)=>{
    const angle=theta*(i+1)
    c.beginPath()
    c.arc(x,y,radius*Math.hypot(a,b),0,tau)
    c.strokeStyle='#8f87ff99'
    c.stroke()
    c.beginPath()
    c.moveTo(x,y)
    x+=radius*angle.Partial(b,-a)
    y-=radius*angle.Partial(a,b)
    c.lineTo(x,y)
    c.strokeStyle='#ed9aff'
    c.stroke()
  })
  c.beginPath()
  c.moveTo(x,y)
  c.lineTo(0,y)
  c.strokeStyle='#8491b5'
  c.stroke()
  c.beginPath()
  c.arc(x,y,4,0,tau)
  c.fillStyle='#fff'
  c.fill()
  c.beginPath()
  for(let i=0;i<=512;i++) c.lineTo(w*.46*i/512,-radius*reconstruct(terms,theta-tau*i/512))
  c.strokeStyle='#72f4d1'
  c.stroke()
}
function scope() {
  const [c,w,h]=canvas('wave')
  c.translate(0,h/2)
  c.fillStyle='#272b3e'
  for(let i=0;i<33;i++)c.fillRect(i*w/32,-h/2,1,h)
  c.fillRect(0,0,w,1)
  function trace(values,color,width) {
    c.strokeStyle=color
    c.lineWidth=width
    c.beginPath()
    for(let i=0;i<=values.length;i++)c.lineTo(w*i/values.length,-values[i%values.length]*h*.46)
    c.stroke()
  }
  if(!drawing) {
    trace(samples,'#72f4d1',2)
    return
  }
  trace(raw,'#a0a6bd',1)
  trace(raw.map((_,i)=>reconstruct(terms,tau*i/raw.length)),'#72f4d1',2)
}
function frame(now) {
  if(moving||dirty) {
    if(moving) clock+=Math.min(.05,(now-last)/1000)
    plot()
    dirty=false
  }
  last=now
  requestAnimationFrame(frame)
}
let last=performance.now()
function motion() {
  $('motion').textContent=moving?'Ⅱ':'▶'
  $('motion').title=moving?'Pause animation':'Animate'
  $('motion').setAttribute('aria-label',$('motion').title)
}
$('motion').onclick=()=>{moving=!moving; motion()}
function drag(el,move) {
  let previous
  el.onpointerdown=e=>{
    el.setPointerCapture(e.pointerId)
    previous=move(e)
  }
  el.onpointermove=e=>{
    if(el.hasPointerCapture(e.pointerId)) previous=move(e,previous)
  }
}
drag($('plot'),(e,prev)=>{
  if(prev!==undefined) {
    $('phase').value=(+$('phase').value+360+(e.clientX-prev)*360/$('plot').clientWidth)%360
    update()
  }
  return e.clientX
})
drag($('wave'),(e,prev)=>{
  if(!drawing)return
  const rect=$('wave').getBoundingClientRect()
  const x=Math.max(0,Math.min(255,Math.floor(256*(e.clientX-rect.left)/rect.width)))
  const y=Math.max(-1,Math.min(1,(.5-(e.clientY-rect.top)/rect.height)/.46))
  if(prev)for(let j=Math.min(x,prev.x);j<Math.max(x,prev.x);j++)
    raw[j]=prev.y.Mix(y,(j-prev.x)/(x-prev.x))
  raw[x]=y
  update()
  return {x,y}
})
function editor() {
  if(!drawing && view===3) nav.firstElementChild.click()
  $('editor').hidden=!drawing
  $('wave').style.touchAction=drawing?'none':'pan-y'
  $('wave').style.cursor=drawing?'crosshair':'default'
  $('draw').textContent=drawing?'Use sine wave':'✎  Draw wave'
  $('guide').textContent=drawing?
    'Draw one cycle in gray. The mint line shows its Fourier reconstruction, used for both voices.':
    'One cycle of the mix. The root drives the first voice. The interval sets the second.'
  update()
}
$('draw').onclick=()=>{ drawing=!drawing; editor() }
$('count').oninput=update
$('clear').onclick=()=>{raw.fill(0); update()}
$('reset').onclick=()=>{
  interval=2
  nav.firstElementChild.click()
  for(const [id,,,,value] of controls)$(id).value=value
  raw.forEach((_,i)=>raw[i]=(tau*i/raw.length).Voice(1,0))
  $('count').value=8
  clock=0
  drawing=false
  editor()
}
const dialog=document.querySelector('dialog')
$('code').onclick=()=>{
  document.querySelector('pre').textContent=platoSource
  dialog.showModal()
}
$('close').onclick=()=>dialog.close()
new ResizeObserver(()=>{dirty=true;scope()}).observe($('plot'))
$('volume').oninput()
motion()
editor()
requestAnimationFrame(frame)
