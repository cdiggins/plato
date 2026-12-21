'use strict'
// The measured interval includes lazy evaluation and submission to Canvas,
// but not compositing, display refresh, or audio device latency.
function measured(label,draw) {
  return (...args)=>{
    const start=performance.now()
    draw(...args)
    measured.last=label+' · '+(performance.now()-start).toFixed(2)+' ms'
  }
}

function inspectInstrument(){
  const dialog=document.querySelector('dialog')
  const pre=dialog.querySelector('pre')
  const info=instrumentInfo
  const toolbar=document.createElement('div')
  const summary=document.createElement('p')
  summary.textContent=info.plato+' Plato lines · '+info.host+' host JS lines · '+(measured.last||'Waiting for first draw')
  summary.title='Nonblank lines excluding // comments, generated code, foundation, tests and markup. Includes shared helpers. Timing covers the last canvas draw.'
  toolbar.style.cssText='display:flex;flex-wrap:wrap;gap:6px;margin:12px 0'
  const select=(button,text)=>{
    for(const item of toolbar.children) item.style.borderColor=item===button?'currentColor':'transparent'
    pre.textContent=text
    pre.scrollTop=0
    pre.scrollLeft=0
  }
  const add=(label,get)=>{
    const button=document.createElement('button')
    button.textContent=label
    button.style.cssText='border:1px solid transparent;padding:6px 10px;width:auto;margin:0'
    button.onclick=()=>select(button,get())
    toolbar.append(button)
  }
  add('Plato',()=>platoSource)
  add('TypeScript excerpts',()=>info.typescript)
  add('Run laws',()=>{
    const start=performance.now()
    const results=Object.getOwnPropertyNames(Plato.Constants).filter(k=>k.startsWith('Law_')).map(k=>{
      try { return (Plato.Constants[k]===true?'PASS  ':'FAIL  ')+k }
      catch(error){ return 'ERROR '+k+' '+error.message }
    })
    return 'Browser · '+(performance.now()-start).toFixed(2)+' ms\n'+results.join('\n')+'\n\n'+info.laws
  })
  pre.before(summary,toolbar)
  dialog.addEventListener('close',()=>{summary.remove(); toolbar.remove()},{once:true})
  toolbar.firstChild.click()
  dialog.showModal()
}
document.getElementById('close').onclick=()=>document.querySelector('dialog').close()
