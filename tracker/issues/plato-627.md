---
id: plato-627
title: Run a Plato bytecode interpreter as a WebGPU compute shader
type: idea
status: idea
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-20
closed:
links: [plato-451, plato-453, docs/design/plato-wgsl-vm.md]
---

## Problem

Interactive geometry tools need to evaluate edited expressions over many inputs without
compiling a new shader for each edit. Test whether one interpreter written in Plato and
compiled to WGSL can provide that turnaround at useful throughput. See the
[design and agent assignments](../../docs/design/plato-wgsl-vm.md).

## Done means

- [ ] Validate a versioned instruction stream and reject unsupported programs before dispatch.
- [ ] Compile the same Plato evaluator for host tests and a validated WGSL compute pipeline.
- [ ] Run compiler-produced programs on hardware against the gpu32 reference, including faults and tail lanes.
- [ ] Measure edit latency and steady throughput against direct WGSL and a CPU baseline and record the decision.

Renumbered on 2026-12-24: this issue was plato-604 until the merge with the remote main, where that id was taken. Commit messages before the merge use plato-604.
