'use strict'
const tau=2*Math.PI
const notes=['C4','D4','E4','G4','A4','C5','D5']
const pitch=lane=>261.625565*2**([0,2,4,7,9,12,14][lane]/12)

function point(mode,t,v) {
  const u=tau*v
  const r=mode===0?t.StripRadius(2*v-1):mode===1?u.RingRadius():t.KnotRadius(u)
  const y=mode===0?t.StripHeight(2*v-1):mode===1?u.RingHeight():t.KnotHeight(u)
  const angle=mode===2?2*t:t
  return [r.Horizontal(angle),y,r.Depth(angle)]
}

function voices(mode,pattern,step) {
  const result=[]
  const count=mode===2?3:1
  for(let i=0;i<count;i++) {
    const column=(step+16-4*i)%16
    const lane=pattern[column]
    if(lane<0)continue
    const inverted=mode===0 && step%32>=16
    result.push({column,lane:inverted?lane.FlipLane():lane,rate:[1,.5,2][i]})
  }
  // A second clock advances around the torus cross-section in 6 steps.
  if(mode===1 && step%6===0)result.push({column:step%16,lane:0,rate:.5})
  return result
}

if(typeof module!=='undefined')module.exports={pitch,point,voices}
