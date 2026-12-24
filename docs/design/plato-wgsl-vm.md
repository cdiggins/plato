# A Plato interpreter for WebGPU

**Proposal for [plato-627](../../tracker/issues/plato-627.md).** Start implementation only
when the tracker marks the work ready or in progress. The paths and commands introduced
below are proposed interfaces. Neither a working shader nor a speedup is assumed.

An editor should be able to change a distance function, upload a small program and redraw
a field without compiling another shader. The performance question is how much evaluation
time this saves on the first frame and how much it costs on subsequent frames. Use the
same inputs and output format to compare a cached interpreter with direct WGSL.

## What runs where

There are two programs. **The interpreter is written in Plato.** Its instruction decoder,
register updates, arithmetic, termination and fault handling compile to WGSL when building
the application. **The user's function becomes data.** Editing it replaces the bytecode
and constants consumed by the existing compute pipeline.

```text
Build time
  VM source (.plato) ──┬── host evaluator for differential tests
                       └── WGSL writer ── validated compute shader

Edit time
  User source ── typed IR ── specialization ── bytecode + parameters + source map
                                                   │
                                       validate and upload
                                                   │
Frame time                                         ▼
  Point buffers ──────────────── cached WebGPU pipeline ── distances + status
```

The host owns parsing, type checking, resource validation, dispatch and diagnostics.
One invocation evaluates one point. Dispatch one program per batch so neighboring invocations
normally fetch the same instruction. Assign different programs to separate dispatches.
No invocation waits for another. A consumer can render directly from the output buffer.

Use the [typed IR](../../src/Plato.Compiler/Checking/Tir.cs) after monomorphization for
both compilation paths. The [existing interpreter](../../src/Plato.Interpreter/Evaluation/Interpreter.cs)
running the original user function under [gpu32](../../src/Plato.Interpreter/Evaluation/Numbers.cs)
is the independent reference. Keep it independent of the bytecode decoder.

## Prove a small program first

Start with a scalar result over a 3D point and uniform parameters. Compile finite numeric
literals, component reads, local bindings, addition, subtraction, multiplication and
square root. Inline eligible calls and lower records to scalar components. Reject surviving
calls, recursion, guest loops, dynamic arrays, closures, strings and unresolved nodes with
the source span and reason. Offer host evaluation explicitly. Never silently omit an operation.
This follows the diagnostic goal of [plato-453](../../tracker/issues/plato-453.md).

The interpreter itself needs more language features than its guests. It needs integer
bit operations, a bounded `while`, conditionals, records and indexed reads. The
[foundation intrinsics](../../stdlib/foundation/intrinsics.library.plato) supply the
scalar operations. Start with a fixed record of scalar registers and pure read and
replace functions. Express the loop with local state. Avoid constructing a new dynamic
array per instruction.

Use this logical entry point for host fixtures and shader generation. The signature is a
design sketch. The writer binds the array arguments to read-only storage views and
constructs the point from the lane's input. Keep the program and constants out of private
per-lane copies.

```plato
Evaluate(code: Array<Integer>, constants: Array<Number>,
         point: Vector3D, budget: Integer): VmResult
```

`VmResult` carries a Number and an Integer status. The writer may supply bindings,
entry point, lane bounds, output stores and equivalent storage or dispatch lowering.
The writer must never supply a second handwritten implementation of the opcode semantics.
Compile an independent probe of the loop, register update and array reads before attempting
the whole interpreter. Fail the build on any unsupported reachable function. Use stable
signature-derived names and validate emitted modules as proposed in
[plato-451](../../tracker/issues/plato-451.md). This VM experiment does not complete that
writer's broader standard library and matrix requirements.

## Version 1 contract

The supervisor freezes the following draft in `experiments/plato-vm/contract/v1.json`
before parallel work. Once committed, that schema owns the encoding. Generate language
constants, disassembly names and fixture checks from it. Keep an independently calculated
example to detect a consistently wrong encoder and decoder.

Each instruction is one little-endian 32-bit word. From high to low byte the fields are
`op, dst, a, b`. Extract by shifting and masking with 255. The host passes the same
bits as a Plato Integer and the writer preserves those bits across signed conversions.
Registers hold binary32 values. Start with eight slots, numbered zero through seven.
Only r0, r1 and r2 are initially defined, holding x, y and z. Read all operands before
writing the destination. Reuse of an input slot is legal.

| Opcode | Instruction | Meaning |
|---|---|---|
| 1 | CONST dst, index | Load constant at unsigned index `256*a + b` |
| 2 | ADD dst, a, b | Add two registers |
| 3 | SUB dst, a, b | Subtract register b from a |
| 4 | MUL dst, a, b | Multiply two registers |
| 5 | SQRT dst, a | Return a domain fault for negative input, otherwise take the square root |
| 6 | RET a | End the invocation with register a as its result |

Unused fields must be zero. Require one final RET and reject earlier returns. Scan from
the start, checking version, exact lengths, opcode, operand ranges, defined reads and
constant indices before accepting a program. Reject excess live values with a diagnostic.
Do not truncate a register index. Keep a host map from instruction offset to source span.

The host imposes a finite instruction limit and rejects longer programs. The VM checks
remaining budget before each fetch, including RET. It also checks the program counter
before reading. Status values are 0 for success, 1 for exhausted budget, 2 for invalid
program and 3 for square-root domain failure. Write zero on failure and require callers
to inspect status. These are VM outcomes. A domain failure requires host handling under
the requested Plato semantics. Never display the zero as a valid distance.

### Shared test vector

Evaluate `sqrt((x*x + y*y) + z*z) - radius` with 2 in constant slot 0.

```text
04000000    MUL  r0, r0, r0
04010101    MUL  r1, r1, r1
02000001    ADD  r0, r0, r1
04020202    MUL  r2, r2, r2
02000002    ADD  r0, r0, r2
05000000    SQRT r0, r0
01010000    CONST r1, 0
03000001    SUB  r0, r0, r1
06000000    RET  r0
```

Points `(0,0,0)`, `(3,4,0)` and `(0,0,-2)` produce `[-2,3,0]` with success.
Changing the radius to 1 gives `[-1,4,1]` without replacing the pipeline. Budget 8
must stop before RET. Replacing the first word with `04000700` must fail validation
because r7 is undefined. The compiler may choose other slots. Check its result separately
from the exact encoding test.

### WebGPU bindings

Use group zero. Each dispatch processes one contiguous chunk with local lane indices.
The host rebinds or repacks chunks at device-aligned offsets. All offsets below count
elements within the bound range.

| Binding | Access and layout | Content |
|---|---|---|
| 0 | Uniform, four u32 fields | Version, point count N, instruction count, budget |
| 1 | Read-only storage, u32 words | Bytecode |
| 2 | Read-only storage, f32 elements | Constants, one padding element if logically empty |
| 3 | Read-only storage, f32 elements | X, Y and Z planes at offsets 0, N and 2N |
| 4 | Writable storage, f32 elements | One result per point |
| 5 | Writable storage, u32 elements | One status per point |

Use checked host arithmetic for sizes, offsets, index conversions and dispatch dimensions.
Check [WebGPU device limits](https://www.w3.org/TR/webgpu/#limits) and ensure the complete
input fits the shader's index range. Skip empty batches. Dispatch `ceil(N / W)` workgroups
for workgroup width W. Return before any lane access when `global_invocation_id.x >= N`.
Never recycle buffers still in use. Key pipelines by shader revision, layout and workgroup
variant. Exclude guest code, radius and batch size from the key.

## Parallel implementation plan

The supervisor owns the schema, common fixtures, generated declarations, project manifests,
CLI wiring, tracker, integration tests and `tools/check-plato-vm.ps1`. All paths below are
relative to the repository root. Reserve `experiments/plato-vm/` as `VM/` in this table.
Each agent owns its tests under its assigned directory. Keep temporary outputs and a
checkpoint under `.temp/plato-vm/<track>/`.

| Track | Exclusive writes | Can start when | Handoff and acceptance |
|---|---|---|---|
| A · Plato evaluator | `VM/evaluator/` | Schema and fixtures frozen | Supply Evaluate and host laws. Pass the shared vector, aliasing, negative root and budget tests under gpu32. |
| B · Guest compiler | `VM/compiler/` | Same freeze | Supply typed IR lowering, register allocation, serialization, validator and source map. Round-trip words and reject malformed or unsupported programs. |
| C · WGSL writer | `writers/Plato.WgslWriter/` | Same freeze and independent probe | Compile the probe through a library API. Validate with Tint or naga, test overloads and reject a missing reachable body. Then compile A's frozen evaluator. |
| D · WebGPU host | `VM/web/` | Binding layout frozen | Test upload, buffer reuse, chunking, tail lanes and readback with a copy shader. Replace it with C's output for integration. |
| E · Comparison and timing | `VM/bench/` | Fixtures and result format frozen | Supply seeded inputs, direct WGSL baseline, CPU reference adapter, comparison policy and raw timing export. Prove an injected mismatch fails. |

1. **Freeze the contract.** Confirm the shared checkout and baseline, resolve dependencies
   and record the contract commit. Supply the probe, fixture bytes, result layout and a
   test driver that fails on empty selections. Each agent acknowledges the same revision.
2. **Develop independently.** Run A, B and C together. Start D and E as slots free up.
   Before handing off, report the commit, contract revision, tests run, outputs and blockers.
   Serialize commits and any checks that share build outputs. Only the supervisor changes
   common files. Pause affected agents before changing a contract and rerun invalidated tests.
3. **Connect the paths.** The supervisor compares B's output on A against the source
   interpreter. C consumes A's stable source. D runs the generated shader first with
   fixture words and then with B's output. E checks both. Use one owner for the device
   and timing runs. A copy shader or software adapter alone cannot establish hardware success.
4. **Optimize after agreement.** Assign separate experiments within the owning tracks.
   Recheck numerical results after each change. Keep the simplest passing version as the
   comparison baseline. Integrate only after all writers stop and the combined checks pass.

The supervisor supplies these commands during the contract step. Run them from the repository root.

```powershell
.\tools\check-plato-vm.ps1 -Track A
.\tools\check-plato-vm.ps1 -Track All -RequireHardware
.\tools\check-plato-vm.ps1 -Benchmark -RequireHardware
```

Support A through E individually. The combined run must regenerate the shader from Plato,
validate it and execute the compiler-produced program. Report unavailable hardware as
blocked when required. Save the failing source, seed, bytecode, shader, adapter and first
disagreeing lane. Follow the repository's [gate and commit rules](../../AGENTS.md).

## Correctness and performance decisions

Compare validation decisions, statuses and exactly representable fixtures exactly. Generate
bounded finite inputs that keep intermediates in range. Document operation-specific error
bounds using [WGSL floating-point accuracy](https://www.w3.org/TR/WGSL/#floating-point-accuracy)
before comparing approximate results. Test cancellation near the sphere boundary using
absolute error and record sign changes separately. Escalate ambiguous classification to
the host. Reject unproven numeric domains or use the host for them. Keep invalid input,
overflow, subnormal and non-finite cases outside timing runs and verify their fallback.
Test empty, partial, exact and multiple workgroups, exhausted budgets, stale output
sentinels, bad versions, invalid reads and simultaneous successful and faulting lanes.

Measure cold pipeline creation, edit to first usable result, warmed GPU execution, upload
and optional readback separately. Use timestamp queries when available and label queue
completion timings separately. Compare equal work against direct WGSL and host evaluation.
Vary point count, program length and live register count independently. Include a sphere,
a transformed field and a long arithmetic chain. Alternate variants after warmup, report
distributions and keep device, browser, revision and raw samples in a dated report.
This proposal records no timings because those depend on the implementation and adapter.

Test these hypotheses one at a time.

- Compare named slots against indexed private storage. Inspect compiler output where
  available. Dynamic indexing may move values out of hardware registers. Benchmark
  transposed workgroup storage only within the device's memory limits.
- Extract point-independent expressions when safe. Recompute them when their parameters
  change. Preserve required evaluation under the [mixed evaluation decision](../../tracker/decisions/2026-10-25-mixed-evaluation-preserves-required-results.md).
- Try vector and fused distance instructions only after profiling dispatch cost. Version
  the encoding, define a scalar expansion and verify rounding and faults. Keep these
  instructions local to the backend.

Recommend the VM for an editing workload only if it improves measured edit latency
and meets the application's frame budget. Record where direct WGSL wins over repeated
frames. Defer guest branches, call stacks, allocation and general-purpose interpretation
until a workload justifies their cost.
