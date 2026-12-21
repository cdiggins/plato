'use strict'
const span = 3.2
function field({shape, yaw, tilt, blend, size}) {
  const a=Math.cos(yaw), b=Math.sin(yaw), c=Math.cos(tilt), d=Math.sin(tilt)
  return (u,v,w) => {
    const y=v*c-w*d, z0=w*c+v*d
    const x=u*a-z0*b, z=u*b+z0*a
    const ring=x.Ring(y,z,.81,size)
    if(shape===0) return ring.Melt((z+.08).Ring(y-.08,x-.22,.7,size*.85),blend)
    if(shape===1) {
      const box=(Math.abs(x)-.62).RoundedBox(Math.abs(y)-.62,Math.abs(z)-.62)
      return -(-box).Melt(x.Sphere(y,z,1.14-size*.73),blend)
    }
    const pair=(x-.49).Sphere(y-.14,z,.33+size).Melt((x+.52).Sphere(y+.12,z-.2,.21+size),blend)
    return pair.Melt(x.Sphere(y+.55,z+.28,.17+size),blend)
  }
}

// Integrate solid depth at each horizontal position with soft edge coverage.
function scan(sdf,height) {
  const values=new Float32Array(256)
  let sum=0
  for(let i=0;i<values.length;i++) {
    const x=span*(i/values.length-.5)
    let depth=0
    for(let j=0;j<96;j++) {
      const distance=sdf(x,height,span*((j+.5)/96-.5))
      depth+=Math.min(1,Math.max(0,.5-96*distance/span))
    }
    values[i]=depth/96
    sum+=values[i]
  }
  return values.map(x=>x-sum/values.length)
}

function spectrum(values,partials) {
  const real=new Float32Array(partials+1), imag=new Float32Array(partials+1)
  for(let k=1;k<=partials;k++) {
    let a=0,b=0
    for(let i=0;i<values.length;i++) {
      const phase=k*i*2*Math.PI/values.length
      a+=values[i]*Math.cos(phase)
      b+=values[i]*Math.sin(phase)
    }
    real[k]=2*a/values.length
    imag[k]=2*b/values.length
  }
  return {real,imag}
}

// Orthographic sphere tracing with central-difference normals.
function render(sdf,pixels,n) {
  pixels.fill(0)
  const e=.001
  for(let j=0;j<n;j++) {
    const y=span*(.5-(j+.5)/n)
    for(let i=0;i<n;i++) {
      const x=span*((i+.5)/n-.5)
      let z=span/2
      for(let k=0;k<72 && z>-span/2;k++) {
        const step=sdf(x,y,z)
        if(step>e){ z-=step; continue }
        const dx=sdf(x+e,y,z)-sdf(x-e,y,z)
        const dy=sdf(x,y+e,z)-sdf(x,y-e,z)
        const dz=sdf(x,y,z+e)-sdf(x,y,z-e)
        const len=Math.sqrt(dx*dx+dy*dy+dz*dz)||1
        const nx=dx/len,ny=dy/len,nz=dz/len
        const sun=Math.max(0,-nx*.47+ny*.69+nz*.55)
        const side=Math.max(0,nx*.9-ny*.38+nz*.2)
        const rim=(1-Math.max(0,nz))**3
        const highlight=180*Math.pow(Math.max(0,-nx*.29+ny*.43+nz*.855),22)
        const occlusion=.48+.52*Math.max(0,sdf(x+nx*.24,y+ny*.24,z+nz*.24)/.24)
        const light=highlight+140*rim
        const index=(j*n+i)*4
        pixels[index]=(91+232*sun+25*side+light)*occlusion
        pixels[index+1]=(19+122*sun+110*side+light)*occlusion
        pixels[index+2]=(116-35*sun+180*side+light)*occlusion
        pixels[index+3]=255
        break
      }
    }
  }
}
if(typeof module!=='undefined') module.exports={field,scan,spectrum,render}
