// Run from the repository root. The checked-in offline bundles also run on CI.
import {readFileSync, readdirSync, mkdirSync, writeFileSync} from 'node:fs'
import {execFileSync} from 'node:child_process'
import {runInNewContext} from 'node:vm'
import assert from 'node:assert/strict'

const demos=['chladni','musical-topology','sculpting-sound','harmonic-universe']
const inputs=['stdlib/foundation','demos/sound-lab/signals']
const checks=[]
const files=new Set()
const lines=path=>read(path).split('\n').filter(s=>s.trim()&&!s.trim().startsWith('//')).length
const read=f=>readFileSync(f,'utf8').replaceAll('\r\n','\n')
for(const demo of demos) {
  const root='demos/'+demo
  inputs.push(root+'/plato',root+'/laws')
  const paths=readdirSync(root+'/plato').map(f=>root+'/plato/'+f)
  const host=[root+'/app.js','demos/sound-lab/inspect.js']
  if(demo==='sculpting-sound')host.push(root+'/field.js')
  if(['sculpting-sound','harmonic-universe'].includes(demo)){
    paths.push('demos/sound-lab/signals/fourier.plato')
    host.push('demos/sound-lab/audio.js')
  }
  for(const path of [...paths,...host])files.add(path)
  const file=readdirSync(root).find(f=>f.endsWith('.g.js'))
  // The TypeScript writer installs prototype methods. Each instrument gets
  // its own realm, just like opening the four independent browser documents.
  const bundle=read(root+'/'+file)
  const {constants,info}=runInNewContext(bundle+'\n;({constants: Plato.Constants,info:instrumentInfo})',{}, {filename:file})
  const laws=Object.getOwnPropertyNames(constants).filter(k=>k.startsWith('Law_'))
  assert.ok(laws.length>0 && info.typescript.length>0)
  assert.equal(info.host,host.reduce((n,f)=>n+lines(f),0),demo+' host count is stale')
  assert.equal(info.plato,paths.reduce((n,f)=>n+lines(f),0),demo+' Plato count is stale')
  for(const name of laws) {
    assert.equal(constants[name],true,name)
    checks.push(name)
  }
  for(const file of readdirSync(root+'/laws')) assert.ok(info.laws.includes(read(root+'/laws/'+file)))
  for(const path of paths)assert.ok(bundle.includes(JSON.stringify(read(path))),path)
  const probes=Object.getOwnPropertyNames(constants).filter(k=>k.startsWith('Probe_'))
  assert.ok(probes.length>0,demo+' needs a numerical comparison')
  console.log(demo,laws.length,'browser laws passed')
  for(const name of probes) {
    const value=constants[name]
    assert.ok(Number.isFinite(value),name)
    console.log(name,value)
    checks.push({name,value})
  }
}
const count=suffix=>[...files].filter(f=>f.endsWith(suffix)).reduce((n,f)=>n+lines(f),0)
const plato=count('.plato'),host=count('.js')
console.log('Browser runtime lines (shared files counted once)',{plato,host,share:plato/(plato+host)})
if(process.argv.includes('--differential')) {
  const probes=checks.filter(c=>typeof c==='object')
  assert.ok(probes.length>=demos.length)
  // Compare the actual browser numbers, not just Boolean verdicts.
  // Tolerance is absolute and the values are rounded to ten decimal places.
  const out='.temp/sound-lab/comparison'
  mkdirSync(out,{recursive:true})
  const body=probes.map(({name,value})=>
    '    Law_'+name+'(): Boolean => ('+name+'() - ('+value.toFixed(10)+')).Abs < 0.000001;')
  writeFileSync(out+'/comparison.plato',['library BrowserComparison','{',...body,'}'].join('\n'))
  const dll=process.argv.find(a=>a.endsWith('.dll'))
  const cli=dll?[dll]:['run','--project','src/Plato.CLI','-c','Release','--']
  const flags=process.argv.includes('--loops')?['--loops','--fuse']:[]
  const result=execFileSync('dotnet',[...cli,'run',...inputs,out,'--laws','--differential',...flags],{encoding:'utf8'})
  console.log(result)
  for(const c of checks) {
    const name=typeof c==='string'?c:'Law_'+c.name
    assert.ok(result.split('\n').some(line=>line.startsWith('pass ')&&line.includes('.'+name+' ')),name)
  }
}
