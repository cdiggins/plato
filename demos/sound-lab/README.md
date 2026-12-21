# Sound Lab

Open [the gallery](../sound.html) directly. Each instrument uses the shipping
foundation tier. The browser host binds input events, timers, Canvas and Web Audio
to generated Plato functions. For example, [Sculpting Sound](../sculpting-sound/plato/sculpt.plato)
defines a distance field, uses it to trace shaded pixels and samples its thickness.
[Harmonic Universe](../harmonic-universe/plato/harmonics.plato) builds a period
of mixed audio and projects those channels onto curves. Both use
[real Fourier coefficients](signals/fourier.plato).

## Inspect a running model

**View Plato** shows application source and shared signal code. **TypeScript
excerpts** shows methods from the compiler output before bundling. **Run laws**
executes the compiled Boolean checks in the current browser.

The time shown is the most recent instrument draw, including lazy evaluation
and Canvas submission. It excludes compositing and audio latency. Drawing a
preview can be much cheaper than drawing a full resolution image. The source
comparison counts nonblank lines other than standalone double-slash comments.
It includes shared helpers, excludes foundation, generated files, tests,
markup and tools, and measures source size rather than time spent executing it.

## Rebuild and compare

From the repository root, with Node 22 and [Plato set up](../../README.md),
install the existing TypeScript demo dependencies and regenerate the bundles.

```powershell
npm ci --prefix demos/typescript/geometry-samples
foreach ($demo in 'harmonic-universe','sculpting-sound','musical-topology','chladni') {
    Push-Location "demos/$demo"
    try { node generate.mjs } finally { Pop-Location }
}
node demos/sound-lab/verify.mjs
node demos/sound-lab/verify.mjs --differential
node demos/sound-lab/verify.mjs --differential --loops
```

Regenerate after changing a host file so the source comparison stays current.
The first check needs only Node and the checked-in bundles. It uses separate
JavaScript contexts because the TypeScript writer installs methods on built-in
prototypes. It checks the embedded sources, runs each instrument's laws, samples
its numerical probes and counts shared files once across the gallery.

The differential commands also run the interpreter and compiled C# on the
same laws. They turn JavaScript probe outputs into temporary Plato assertions
under `.temp/sound-lab/comparison`. The tolerance is in [verify.mjs](verify.mjs).
The final command enables C# loop lowering and fusion. These commands accept
a path to a prebuilt Plato.CLI.dll as an optional argument.

## Offline .NET host

```powershell
pwsh -File demos/sound-lab/export.ps1
node demos/sound-lab/compare-native.mjs
```

The [export script](export.ps1) generates C# from the same instrument sources
and records the build through the repository build wrapper. The [host](native/Program.cs)
writes a top-down bitmap and a mono PCM recording under `.temp/sound-lab/export`.
It plays the sculpture's slice as a perfect fifth, uses a short [fade](native/plato/recording.plato)
at the ends and prints a grain position and a canonic voice frequency.
Elapsed time and current-thread allocation include file output and first-use
costs. They are diagnostic readings.

[The comparison](compare-native.mjs) checks every RGB channel and sustained
PCM sample against the browser bundles, allowing one quantization step.
It checks silence at both endpoints separately. The desktop example is a
file exporter. Interactive controls and device scheduling remain in the browser.
