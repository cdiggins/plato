'use strict'
const tau=2*Math.PI
// Real Fourier series, omitting DC so drawing above zero adds no speaker bias.
function analyze(values,count) {
  return Array.from({length:count},(_,i) => {
    let a=0,b=0
    values.forEach((value,j) => {
      const theta=tau*j*(i+1)/values.length
      a+=theta.Partial(value,0)
      b+=theta.Partial(0,value)
    })
    return [2*a/values.length,2*b/values.length]
  })
}
function reconstruct(terms,theta) {
  let sum=0
  for(let k=0;k<terms.length;k++) sum+=(theta*(k+1)).Partial(...terms[k])
  return sum
}
function synthesize(samples,p,q,phase,mix,terms) {
  const size=samples.length
  const drawing=terms.length>0
  let extent=1
  const axes=[]
  let peak=1
  // Both integer ratios revisit the same phases. Compute each phase once,
  // then read the quadrature channels a quarter cycle ahead.
  const wave=offset=>Float64Array.from({length:size},(_,i)=>{
    const theta=tau*i/size
    return drawing ? reconstruct(terms,theta+offset) : theta.Voice(1,offset)
  })
  const root=wave(0), upper=wave(phase)
  for(let i=0;i<size;i++) {
    const x=root[i*q%size], y=upper[i*p%size]
    samples[i]=x.Mix(y,mix)
    peak=Math.max(peak,Math.abs(samples[i]))
    axes.push([x,root[(i*q+size/4)%size],y,upper[(i*p+size/4)%size]])
  }
  if(drawing) for(const [x,y,u,v] of axes)
    extent=Math.max(extent, Math.hypot(x,y), Math.hypot(u,v))
  for(let i=0;i<size;i++) samples[i]/=peak
  return {axes,extent}
}

if(typeof module!=='undefined') module.exports={analyze,reconstruct,synthesize}
