'use strict'

function mode(m,n,x,y) {
  const a=x.Shape(m)*y.Shape(n)
  const b=x.Shape(n)*y.Shape(m)
  const strength=Math.abs(a)+Math.abs(b)
  return {
    strength,
    value(u,v) {
      return strength<1e-6 ? 0 : u.Displacement(v,m,n,a,b)/strength
    }
  }
}

// A dissipative random walk. Each trial hop favors lower amplitudes,
// and the step size contracts as the grain approaches a node.
function settle(points,shape,random=Math.random) {
  if(shape.strength<1e-6)return
  for(let i=0;i<points.length;i+=2) {
    const x=points[i], y=points[i+1]
    const energy=Math.abs(shape.value(x,y))
    const step=.002+.044*Math.sqrt(energy)
    const u=x+step*(random()-.5), v=y+step*(random()-.5)
    if(u<=0 || v<=0 || u>=1 || v>=1)continue
    if(Math.abs(shape.value(u,v))<energy || random()<.09) {
      points[i]=u
      points[i+1]=v
    }
  }
}

if(typeof module!=='undefined')module.exports={mode,settle}
