# Plato

## Purpose

Plato is a statically typed language for geometry and numerical libraries.
Programs define data, pure functions and executable laws for interpretation or code generation.

## Users

Library authors define geometry and numerical operations in [Plato](docs/plato-for-agents.md).
Application developers consume [generated libraries](docs/plato-library-map.md).
Compiler contributors and agents check changes against laws and application workloads.

## Goals

The owner's direction of 2026-12-27, for the work shared with [plato-brep](https://github.com/cdiggins/plato-brep/blob/main/docs/coordination.md):

- The libraries serve sophisticated 3D and CAD work.
- Library code is reusable: one home for each algorithm, usable outside the project that needed it first.
- The compiler and its tools produce better code, and produce it faster.
- An edit reaches a law verdict quickly, in the interpreter and in C++.

## Workflows

**Check a law.** **Actor and trigger** A library author changes a function. **Today** The source and its laws live together in the checkout. **With this project** Run the [first law](README.md#run-your-first-law) and compare the interpreter and C# backend. **Done** Both return the expected result for the same cases. **Cost of failure** A backend can silently disagree with the language.

**Generate a library.** **Actor and trigger** A host developer needs updated geometry operations. **Today** The host consumes a generated artifact. **With this project** Compile the required tiers and build the emitted project. **Done** The project builds without degraded bodies and passes its consumer checks. **Cost of failure** A host call can fail on a throwing stub.

**Improve execution.** **Actor and trigger** A compiler contributor identifies an expensive operation. **Today** Generated loops and runtime calls can have different costs. **With this project** Compare [kernels](tools/benchmarks/kernels/README.md) and [STEP meshes](tools/experiments/BrepReuse/mesh/README.md) against a baseline. **Done** Checked outputs agree and the measurements identify the gain and its limits. **Cost of failure** A local improvement can hide a regression in a host.

## Principles

Preserve [language semantics](docs/SEMANTICS.md) so optimizations keep observable results and evaluation order.
Keep [intrinsics](docs/plato-intrinsics-surface.md) small so portable operations have a shared definition.

## Replaces or augments

The CLI and generated code work alongside the Parakeet parser, Ara3D SDK and host application builds.

## Scope

**In** Language tooling, standard libraries, evaluation, code generation and verification.

**Out** Ownership of consumer projects and their private model collections.

## Success

Laws run, emitted libraries build, and performance comparisons can be repeated against checked outputs.

## Open questions

None.
