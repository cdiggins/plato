'use strict'
const $ = id => document.getElementById(id)
const size = 2048
const intervals=['Unison','Octave','Perfect fifth','Perfect fourth','Major third','Tritone']
let interval=2, state=new Plato.WaveEditor(0,false,0)
let moving=!matchMedia('(prefers-reduced-motion: reduce)').matches
let sketch=(256).SketchStart(true), table, terms, duet, dirty=true
const samples=new Float32Array(size)

function level(el) {
  el.style.setProperty('--level', 100*(el.value-el.min)/((el.max||100)-el.min)+'%')
}
function choose(group,index) {
  Array.from(group.children).forEach((button,i) => button.setAttribute('aria-pressed',i===index))
}
intervals.forEach((title,i) => {
  const {P:p,Q:q}=i.IntervalPair(0,0)
  const button = document.createElement('button')
  button.innerHTML = '<b>'+p+' : '+q+'</b>'+title
  button.onclick = () => { interval=i; update() }
  $('ratios').append(button)
})
const nav = document.querySelector('nav')
Array.from(nav.children).forEach((button,i) => button.onclick = () => {
  const wasCustom=state.Custom
  state=state.SelectTrace(i)
  if(state.Custom!==wasCustom) editor()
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
  duet=interval.IntervalPair(+$('phase').value,$('balance').value/100)
  const tones=duet.TunePair(+$('pitch').value,context?.sampleRate||44100)
  choose($('ratios'),interval)
  $('name').textContent=intervals[interval]+' · '+duet.P+':'+duet.Q
  $('tones').textContent=tones.Root+' Hz  +  '+ +tones.Upper.toFixed(2)+' Hz'
  for(const [id,,,,,unit] of controls) {
    level($(id))
    $(id+'Value').value=$(id).value+unit
  }
  $('count').max=tones.MaxTerms
  level($('count'))
  $('n').value=$('count').value
  terms=sketch.Values.AnalyzeWave(state.Custom ? +$('count').value : 0)
  table=duet.SynthesizePair(terms,size)
  for(let i=0;i<size;i++) samples[i]=table.Samples.At(i)
  if(playing) sound(tones.CycleHz)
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
const plot=measured('Curve draw',function() {
  const [c,w,h]=canvas('plot')
  c.translate(w/2,h/2)
  c.fillStyle='#9eacfa25'
  for(let x=0;x<w/2;x+=28) for(let y=0;y<h/2;y+=28)
    for(const i of [-1,1]) for(const j of [-1,1]) c.fillRect(x*i,y*j,1.2,1.2)
  if(state.View===3) {
    circles(c,w,h)
    return
  }
  const radius=table.PlotRadius(w,h)
  c.globalCompositeOperation='lighter'
  for(let layer=0;layer<36;layer++) {
    const strand=state.Ribbon(duet.Blend,layer)
    const points=strand.DrawStrand(table.Axes,state.Custom?1:4)
    const path=new Path2D()
    for(let i=0;i<points.Count();i++) {
      const point=points.At(i)
      path.lineTo(radius*point.X,radius*point.Y)
    }
    path.closePath()
    c.save()
    c.rotate(strand.Rotation)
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
})
function stroke(c,points,color,width) {
  c.beginPath()
  for(let i=0;i<points.Count();i++) {
    const p=points.At(i)
    c.lineTo(p.X,p.Y)
  }
  c.strokeStyle=color
  c.lineWidth=width
  c.stroke()
}
function circles(c,w,h) {
  const scene=terms.TraceCircles(state.Clock,w,h)
  c.lineWidth=1.5
  for(let i=0;i<scene.Wheels.Count();i++) {
    const {Center,Tip,Radius}=scene.Wheels.At(i)
    c.beginPath()
    c.arc(Center.X,Center.Y,Radius,0,2*Math.PI)
    c.strokeStyle='#8f87ff99'
    c.stroke()
    c.beginPath()
    c.moveTo(Center.X,Center.Y)
    c.lineTo(Tip.X,Tip.Y)
    c.strokeStyle='#ed9aff'
    c.stroke()
  }
  const {X,Y}=scene.Wheels.At(scene.Wheels.Count()-1).Tip
  c.beginPath()
  c.moveTo(X,Y)
  c.lineTo(0,Y)
  c.strokeStyle='#8491b5'
  c.stroke()
  c.beginPath()
  c.arc(X,Y,4,0,2*Math.PI)
  c.fillStyle='#fff'
  c.fill()
  stroke(c,scene.Line,'#72f4d1',1.5)
}
function scope() {
  const [c,w,h]=canvas('wave')
  c.translate(0,h/2)
  c.fillStyle='#272b3e'
  for(let i=0;i<33;i++)c.fillRect(i*w/32,-h/2,1,h)
  c.fillRect(0,0,w,1)
  const values=state.Custom ? terms.RebuiltPath(sketch.Values.Count()) : table.Samples
  if(state.Custom) stroke(c,sketch.Values.ScopePath(w,h),'#a0a6bd',1)
  stroke(c,values.ScopePath(w,h),'#72f4d1',2)
}
function frame(now) {
  if(moving||dirty) {
    if(moving) state=state.TickTrace((now-last)/1000)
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
    $('phase').value=(+$('phase').value).DragPhase(e.clientX-prev,$('plot').clientWidth)
    update()
  }
  return e.clientX
})
drag($('wave'),(e,prev)=>{
  if(!state.Custom)return
  const rect=$('wave').getBoundingClientRect()
  sketch=sketch.StrokeWave((e.clientX-rect.left)/rect.width,(e.clientY-rect.top)/rect.height,!prev)
  update()
  return true
})
function editor() {
  const drawing=state.Custom
  choose(nav,state.View)
  $('editor').hidden=!drawing
  $('wave').style.touchAction=drawing?'none':'pan-y'
  $('wave').style.cursor=drawing?'crosshair':'default'
  $('draw').textContent=drawing?'Use sine wave':'✎  Draw wave'
  $('guide').textContent=drawing?
    'Draw one cycle in gray. The mint line shows its Fourier reconstruction, used for both voices.':
    'One cycle of the mix. The root drives the first voice. The interval sets the second.'
  update()
}
$('draw').onclick=()=>{ state=state.ToggleSketch(); editor() }
$('count').oninput=update
$('clear').onclick=()=>{sketch=(256).SketchStart(false); update()}
$('reset').onclick=()=>{
  interval=2
  state=new Plato.WaveEditor(0,false,0)
  for(const [id,,,,value] of controls)$(id).value=value
  sketch=(256).SketchStart(true)
  $('count').value=8
  editor()
}
$('code').onclick=inspectInstrument
new ResizeObserver(()=>{dirty=true;scope()}).observe($('plot'))
$('volume').oninput()
motion()
editor()
requestAnimationFrame(frame)
