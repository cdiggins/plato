'use strict'
const $=id=>document.getElementById(id)
const canvas=$('sand'), ctx=canvas.getContext('2d'), size=canvas.width
const reduced=matchMedia('(prefers-reduced-motion: reduce)')
const presets=Array.from({length:6},(_,i)=>i.PlatePreset())
let controls=new Plato.PlateControls(50,2.4,25,false,false)
let sand,fieldImage,audio,tone,gain

const render=measured('Sand draw',function(){
  ctx.fillStyle='#0c1116'
  ctx.fillRect(0,0,size,size)
  if(controls.Field)ctx.drawImage(fieldImage,0,0,size,size)
  const dots=sand.PlateDots(size)
  for(let i=0;i<dots.Count();i++) {
    const dot=dots.At(i)
    ctx.fillStyle=dot.Ink
    ctx.fillRect(dot.X,dot.Y,dot.Size,dot.Size)
  }
})

function field(){
  const count=256
  fieldImage=document.createElement('canvas')
  fieldImage.width=fieldImage.height=count
  const c=fieldImage.getContext('2d'), pixels=c.createImageData(count,count)
  for(let j=0;j<count;j++) {
    const row=sand.Mode.PlateFieldRow(j,count)
    for(let i=0;i<count;i++){
      const pixel=row.At(i), k=(j*count+i)*4
      pixels.data[k]=pixel.R
      pixels.data[k+1]=pixel.G
      pixels.data[k+2]=pixel.B
      pixels.data[k+3]=255
    }
  }
  c.putImageData(pixels,0,0)
}

function animate(){
  if(sand.Remaining>0){
    sand=sand.NextPlateFrame(1)
    render()
  }
  requestAnimationFrame(animate)
}

function tune(){
  controls=controls.PlateSettings(+$('edge').value,+$('material').value,+$('volume').value)
  const sound=sand.Mode.PlateAudio(controls)
  $('width').textContent=controls.Edge+' cm'
  $('hz').textContent=sound.Hertz.toFixed(1)
  $('gain').textContent=controls.Volume+'%'
  if(tone) {
    tone.frequency.setTargetAtTime(sound.Hertz,audio.currentTime,.02)
    gain.gain.setTargetAtTime(sound.Gain,audio.currentTime,.015)
  }
}

function update(mode,initialSteps=0){
  sand=mode.ScatterPlate(sand?.Seed??14,27000)
  if(reduced.matches || initialSteps)
    sand=sand.NextPlateFrame(reduced.matches ? sand.Remaining : initialSteps)
  $('m').value=$('mVal').textContent=mode.M
  $('n').value=$('nVal').textContent=mode.N
  $('driver').style.left=mode.X*100+'%'
  $('driver').style.top=mode.Y*100+'%'
  $('info').textContent=mode.SilentPlate() ?
    'The driver is on a node. Move it off the line to excite this mode.' :
    'Sand collects where the plate stays still. The field colors show regions vibrating in opposite directions.'
  Array.from($('presets').children).forEach((button,i)=>{
    button.setAttribute('aria-pressed',mode.M===presets[i].M && mode.N===presets[i].N)
  })
  tune()
  if(controls.Field)field()
  render()
}

for(const preset of presets){
  const button=document.createElement('button')
  button.textContent=preset.M+' × '+preset.N
  button.onclick=()=>update(preset)
  $('presets').append(button)
}

$('m').oninput=$('n').oninput=()=>update(sand.Mode.TunePlate(+$('m').value,+$('n').value))
$('edge').oninput=$('material').onchange=$('volume').oninput=tune
$('field').onclick=()=>{
  controls=controls.TogglePlateField()
  $('field').setAttribute('aria-pressed',controls.Field)
  $('field').textContent=controls.Field?'Hide field':'Show field'
  if(controls.Field)field()
  render()
}
$('scatter').onclick=()=>update(sand.Mode)
$('play').onclick=async()=>{
  try {
    if(!audio){
      audio=new AudioContext()
      gain=audio.createGain()
      gain.gain.value=0
      tone=audio.createOscillator()
      tone.frequency.value=sand.Mode.PlateAudio(controls).Hertz
      tone.connect(gain).connect(audio.destination)
      tone.start()
    }
    await audio.resume()
    controls=controls.TogglePlateTone()
    $('play').textContent=controls.Playing?'Ⅱ  Stop tone':'▶  Play tone'
    tune()
  } catch {
    $('info').textContent='Audio unavailable in this browser.'
  }
}

function move(event){
  const rect=canvas.getBoundingClientRect()
  update(sand.Mode.MovePlate((event.clientX-rect.left)/rect.width,(event.clientY-rect.top)/rect.height))
}
canvas.onpointerdown=e=>{canvas.setPointerCapture(e.pointerId);move(e)}
canvas.onpointermove=e=>{if(canvas.hasPointerCapture(e.pointerId))move(e)}
canvas.onkeydown=e=>{
  const direction={ArrowLeft:[-1,0],ArrowRight:[1,0],ArrowUp:[0,-1],ArrowDown:[0,1]}[e.key]
  if(!direction)return
  e.preventDefault()
  update(sand.Mode.NudgePlate(...direction))
}
$('source').onclick=inspectInstrument
update(presets[2],38)
animate()
