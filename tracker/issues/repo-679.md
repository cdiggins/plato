---
id: repo-679
title: Demos: the ray tracer and the ray marcher each have their own code for drag, pinch, wheel and keys
type: debt
status: ready
priority: p3
effort: S
risk: low
area: repo
sprint: 
created: 2026-12-30
closed:
links: []
---

`steer` in `demos/webgpu-raytracer/main.ts` and `Camera` in `demos/webgpu-raymarcher/camera.ts` both turn drags, pinches, the wheel and the arrow keys into turning and zooming. The ray tracer also moves the view and picks objects.

Fix: one file that reports `turn`, `zoom`, `move` and `click` to its caller, kept beside `demos/webgpu-raytracer/gpu.ts`, which both demos already share. Each demo keeps its own limits and camera.
