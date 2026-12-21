# Harmonic Universe

Open [index.html](index.html) directly in a modern browser. No server or network
connection is required. Press **Play sound**, switch intervals and drag the
curve horizontally to shift the second voice. The animation runs in slow
motion independently of audio playback.

Select **Fourier** and draw across the waveform. The gray trace is the input.
The mint trace is its reconstruction with the constant offset removed.
The rotating circles show that single voice. Both voices use the reconstructed
wave until you select **Use sine wave**. The harmonic limit drops at high
pitches to keep partials below half the audio sample rate.

## How it works

[Harmonics](plato/harmonics.plato) computes the instrument state, drawing
strokes, wave tables, curve geometry and rotating circles. Both this demo
and Sculpting Sound use the [Fourier library](../sound-lab/signals/fourier.plato).
The browser copies the samples into a looping audio buffer. For a ratio p/q and root
frequency f, the buffer contains q root cycles and p upper cycles. Repeating
it f/q times per second gives frequencies f and fp/q.

The canvas uses those same voice samples plus quarter-cycle offsets.
Spirograph combines counter-rotating vectors, Lissajous uses one voice per
axis, and 3D Knot wraps one around the other. The colored strands show a
range of phase offsets around the selected value.

## Development

From this directory run `node --test test.cjs`. To regenerate the checked-in
browser code after editing Plato, set up the [compiler](../../README.md),
run `npm ci --prefix ../typescript/geometry-samples` to install the existing
demo toolchain, then run `node generate.mjs` and rerun the tests.
An optional argument to the generator selects a prebuilt Plato.CLI.dll.
