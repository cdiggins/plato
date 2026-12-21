# Plato language strategy

**Proposal for discussion.** Make the clearest mathematical expression of an algorithm the
easiest way to write a correct, reusable and efficient implementation. The
[language specification](../SEMANTICS.md) and [accepted decisions](../../tracker/decisions/)
govern behavior. This proposal recommends priorities and experiments. Each implementation
needs its own scope and acceptance criteria in the [tracker](../../tracker/BACKLOG.md).

## Start with a task that exercises the whole language

In the [point transformation example](../reference/cookbook/transform-points.md), a programmer
describes a rigid motion once and applies it to every point. The central line of the
[executable source](../reference/implementation/examples/cookbook-transform-points/transform-points.plato)
is `return points.Map(p => p.Transform(map));`.

Give a new contributor and a coding agent the same extension task. Accept a pose from the
caller, preserve the order of the points and handle an empty input. Have them find the needed
operations, check their implementation, exercise it from C# and investigate its cost.
Keep the expected answers independent of the implementation. A test that exchanges two
distinct points should catch a reversal even when every individual coordinate is plausible.

Use this task to decide where to invest. If finding the right transform dominates the work,
improve discovery. If type annotations obscure the operation, investigate inference. If a
temporary array dominates execution, examine the generated loop. A shorter spelling alone
does little for any of these problems.

## What to improve and how to judge it

| Goal | Proposed change | Evidence of progress |
|---|---|---|
| Easy to use | Give errors a source span, expected and actual types, relevant candidates and a checked repair when possible. | Users repair seeded mistakes faster and introduce fewer new errors. |
| Expressive | Try library composition and inference from expected types before adding syntax. Compare equivalent implementations with the same failure behavior. | Less repeated type information, glue code and manual iteration, with the operation still clear in review. |
| Good programming practices | Preserve immutable values and pure interfaces. Reject unsafe builder reuse and discarded updates. Use domain types for validated inputs. | Negative examples fail at the offending expression. Consumers can use the result without repeating validation inside the trusted boundary. |
| Reusable output | Use C# as a reference and test C++ alongside it wherever an application ships both. Check exported signatures, documentation, packaging and backend support against a separately built consumer. | The consumer builds and runs against fresh output without patches, missing operations or throwing placeholders. |
| Efficient execution | Optimize representative kernels and explain which transformations ran or why they were refused. | Runtime and allocations approach a reviewed handwritten implementation under equivalent numerical and ownership rules. Track code size and compile cost too. |
| Mathematical laws | Give each property a domain, assumptions, witnesses and a replayable failure. Associate shared laws with mathematical concepts. | Deliberately faulty implementations produce useful counterexamples. Empty domains and unsatisfied premises are visible. |
| Provability | Generate obligations for a small, precisely specified subset and expose the assumptions and trust boundary of each result. | Independent reviewers can replay the proof or inspect the reason a claim remains open. |
| Fast compilation | Cache checked functions by their inputs and invalidate affected dependents. Measure editor feedback separately from generation and host builds. | Warm edits get faster while clean and incremental runs agree on diagnostics, resolutions and output. |
| Easy for humans to learn | Build a path from a value and a function to a collection, a law and a generated library. Run the examples as part of documentation checks. | Newcomers complete an unfamiliar variation without copying a solution or needing an expert. |
| Easy for LLMs | Expose lookup, overload resolution, checking, evaluation and counterexample replay as structured queries against the same source revision. | More solutions pass hidden tests within a fixed budget, with fewer invented calls, repairs and context tokens. |

## Sequence the work

### 1. Make a successful build trustworthy

Start with malformed source, a selected law that disappears, a requested operation the target
cannot emit and a C# body that degrades to a throwing stub. The
[generation command](../../src/Plato.CLI/GenerateCommand.cs) illustrates why logging degradation
and reporting process success can mislead consumers. Require production builds to reject
incomplete output and identify the declaration responsible. Permit partial output only through
an explicit diagnostic mode. Test each target's declared capabilities with positive and
negative fixtures.

Build a small, versioned task set alongside this work. Include a numeric reduction, a partial
geometric query, a generic collection operation and an application workload. Retain simple
cases to isolate failures that an application test cannot explain.

### 2. Share compiler feedback across tools

Extend the [navigation index](../../src/Plato.Navigation/README.md) with answers from the
type checker for the selected overload, inferred types and conversions. Let the editor, command
line and agents request the same structured result. Use the
[declaration exporter](../../src/Plato.ContextExport/README.md) for compact context, with
links to applicable laws and runnable examples.

Start with the opt-in warm law runner experiment on `incremental-frontend` at `c6947c57`.
It reuses the compilation after body-only edits and falls back to full compilation for other
edits. Reproduce its comparisons on the candidate revision before extending the cache to
editor queries. Measure parsing, binding, checking, specialization and emission separately.
Test edits to a body, a public signature and an overload set. Adding an overload
can change a previously valid call even when its source and former target are unchanged.
Require clean-build equivalence before routing interactive checks through a persistent service.

### 3. Improve the idioms people actually use

Study where users struggle in the [reference tour and cookbook](../reference/README.md).
Try clearer examples and better lookup first. Prototype inference, destructuring or function
references where repeated work persists across unrelated algorithms. Keep a change when
readers can still identify the chosen operation and understand its failure cases.

Use [standard-library conventions](../../stdlib/CONVENTIONS.md) to choose between an absent
value and a classified outcome such as different kinds of intersection. The
[generic sum decision](../../tracker/decisions/2026-10-23-generic-sums-monomorphize-per-use.md)
already enables a reusable representation of absence. Check the actual shipping flags before
replacing application types. For example, `compiler-577` on `origin/cpp-opt` at `298631f5`
proposes testing a generic result carrying a reason for failure in both C# and C++.
For validated types, test both Plato
construction and foreign inputs. [Sealed construction](../../tracker/decisions/2026-10-22-sealed-by-names-a-types-constructors.md)
alone cannot guarantee that a host supplied a valid value.

### 4. Make the scope of every mathematical claim explicit

Build on the [interpreter](../interpreter.md) and [law runner](../../src/Plato.CLI/RunCommand.cs).
Distinguish a fixed example, sampled evidence, exhaustive checking over a named finite domain,
a proof under stated assumptions, a counterexample and an unresolved obligation. Report the
numeric profile and any tolerance. A parameterless check of a corner's coordinates establishes
that example. A claim about all input arrays needs its own argument.

For the transformation task, specify preservation of length separately from approximate
preservation of distances. The former concerns collection structure. The latter needs bounds
on the inputs and an error model. Prototype preconditions, postconditions, invariants and
quantified properties in the shared typed representation before committing to new syntax.

### 5. Optimize against the same contracts

Run performance experiments alongside the earlier stages. Follow the
[checked transformation proposal](checked-optimizer-pipeline.md) to separate legality from
profitability. Use [boundary representation workloads](brep-compiler-optimization-plan.md)
to test whether opportunities found in small programs survive in a geometry application.
Use the [plato-brep assessment](../reports/plato-brep-language-assessment-2026-12-20.md)
to select application tasks and record the exact compiler and consumer revisions together.
Compare unoptimized output, optimized output and handwritten code on the same inputs.

For example, fusing a map and reduction can remove an intermediate allocation. Reordering a
floating-point reduction requires separate justification. Preserve required validation under
the [evaluation decision](../../tracker/decisions/2026-10-25-mixed-evaluation-preserves-required-results.md).
Require evidence for every assumption used to enable a transformation. Passing sampled laws
alone cannot authorize a rewrite.

### 6. Pilot proof before broadening the language

Build on the [Lean model and its implementation gap](../reference/formal/README.md).
Choose a rewrite already proved there and check how actual typed expressions correspond to
the model, including refusals for unsupported nodes. The existing theorems apply to the model.
Translate total, side-effect-free expressions over Booleans,
products and sums into obligations for an automated solver. Include a true property, a false
variant and a case outside the supported fragment. Replay counterexamples in Plato. Report
timeouts, unsupported constructs and missing assumptions distinctly. Document which translation
and solver components must be trusted, and whether an independent checker validated the result.

Extend to collection length preservation only after specifying the collection model, callback
termination and integer overflow. Keep source proofs distinct from guarantees about generated
machine code. A proof about the source still depends on correct lowering and runtime behavior.

## How to compare revisions

Pin the source, dependencies, inputs, expected results, build options and machine. Record cold
starts separately from repeated edits and execution. For human trials, record prior experience
and rotate equivalent tasks to limit learning effects. For agent trials, hold the model, tools,
prompt and budget fixed and repeat the runs. Keep hidden cases separate from examples supplied
to participants. Include failures and timeouts in the results.

Review each goal separately. A speedup that changes a required result fails the correctness
check. A new abstraction that shortens source while making errors harder to fix needs further
study. This proposal defines comparisons and deliberately leaves measurements in
[dated reports](../reports/) and the [gate log](../gate-log.md), where each result can be
associated with the revision tested.
