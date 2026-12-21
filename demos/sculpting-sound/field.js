'use strict'
// Canvas and audio adapters. The generated functions own the field, tracing,
// shading, scan coordinates, depth integration and signal processing.
function scan(surface,height) {
  const wave=surface.SliceWave(height)
  return Float32Array.from({length:wave.Count()},(_,i)=>wave.At(i))
}
function render(surface,pixels,n) {
  const image=surface.RenderSurface(n)
  let offset=0
  for(let i=0;i<image.Count();i++) {
    const pixel=image.At(i)
    pixels[offset++]=pixel.Red
    pixels[offset++]=pixel.Green
    pixels[offset++]=pixel.Blue
    pixels[offset++]=pixel.Alpha
  }
}
if(typeof module!=='undefined') module.exports={scan,render}
