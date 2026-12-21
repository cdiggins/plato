// Web Audio expects two typed arrays with DC at index zero.
globalThis.spectrum = function(values,partials) {
  const terms=new Plato.Arr(values.length,i=>values[i]).AnalyzeWave(partials)
  const real=new Float32Array(partials+1), imag=new Float32Array(partials+1)
  for(let i=0;i<partials;i++) {
    real[i+1]=terms.At(i).A
    imag[i+1]=terms.At(i).B
  }
  return {real,imag}
}
