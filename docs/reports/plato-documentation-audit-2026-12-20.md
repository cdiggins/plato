# How reliable are Plato's instructions for people and agents?

**20 December 2026 · Review of the working tree at `7f13bad9`.** The reference, optimizer,
compiler and tracker already had local edits, so these results describe what a reader of
this checkout saw. A clean checkout of the commit could differ.

**Start with the [reference tour](../reference/start/tour.md) for learning. For changes to
the language, consult [SEMANTICS](../SEMANTICS.md) and the
[discrepancy register](../reference/implementation/discrepancies.md) together.** The recent
reference has working examples and unusually good evidence about its limits. The entry
points that people and agents encounter first still give contradictory instructions. The
most damaging errors would lead a contributor to avoid a supported construct, depend on an
incomplete one, or investigate a compiler path that has been retired.

## What I verified

| Check | Result | Limit |
|---|---|---|
| [Reference generator](../../tools/reference/README.md) in check mode | Passed for 5,265 pages and 279 sources. | Checks generated freshness, coverage, local links and selected example fences. Handwritten explanations still need review. |
| [Tour source](../reference/implementation/examples/tour) with the local Release interpreter | 26 law declarations in the tour, 26 passes, including examples of generic alternatives. | Existing binary, no fresh build. The test inputs establish examples, with no general proof of those operations. |
| Relative Markdown link targets in 13 entry and authority files | All 190 sampled link occurrences resolved to existing paths. | Counted inline relative destinations after removing fragments. Excluded URLs, bare paths, code commands and anchor validity. |
| [Formal model](../reference/formal/README.md) and [implementation bridge](../reference/formal/implementation-bridge.md) | Explicit separation between Lean theorems about a small calculus and claims about real Plato programs. | Read the proof scope. No new Lean run, backend survey, full cookbook run or hosted reader check. |

To reproduce the first two checks, run these commands from the repository root with
Python and a Release CLI available.

```powershell
python tools/reference/build.py --check
dotnet src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll run stdlib/foundation docs/reference/implementation/examples/tour --filter=Law_ReferenceTour --laws
```

The link sample included the root README and AGENTS, the documentation index, agent
guide, semantics, verification inventory, compiler pipeline and interpreter pages, the
stdlib README, AGENTS, VERIFICATION and CONVENTIONS, and the CLI README. A working link
can still lead to an obsolete instruction. An overall accuracy percentage would be misleading.

## Fix first · Correct the instructions people act on

| Reader and decision | Evidence in the checkout | Correction and acceptance test |
|---|---|---|
| Agent deciding how to represent absence | [AGENTS](../../AGENTS.md) forbids generic sums and says CHK306 always rejects them. [SumTypeChecker](../../src/Plato.Compiler/Checking/SumTypeChecker.cs) defaults to allowing them. [CONVENTIONS](../../stdlib/CONVENTIONS.md) already permits a locally declared `Maybe<T>` for presence or absence. | Update both the folder guidance and language facts. Distinguish the ability to declare a generic sum from the availability of a standard declaration. Run the [sum fixture](../reference/implementation/examples/tour/sums.plato) and [generic sum tests](../../tests/Plato.Interpreter.Tests/GenericSumTests.cs). Retire the settled portion of the register. |
| Author choosing a loop | [SEMANTICS](../SEMANTICS.md) groups `foreach` with working loop translations. [AstNodeFactory](../../src/Plato.AST/AstNodeFactory.cs) creates a variable and a `MoveNext` call but does not use the collection expression or bind each element. This finding comes from source inspection. | Mark iteration over a collection incomplete. Teach a supported indexed loop. Require a test that reads elements from a nonempty collection in order and checks an empty collection before claiming support. |
| Compiler contributor tracing an error | The [root README](../../README.md) still describes shadow checking. Its [pipeline link](../compiler-pipeline.md) describes obsolete alternatives. The [C# writer](../../writers/Plato.CSharpWriter/CSharpWriter.cs) uses typed intermediate representation for bodies. [Generation](../../src/Plato.CLI/GenerateCommand.cs) can log degraded bodies and return success. | Replace the old architecture with the current paths for checking, interpretation and generation. Include how to recognize a generated throwing stub. Confirm a contributor can trace a function to its emitter and identify a degraded run. |
| Agent running a command from this checkout | [AGENTS](../../AGENTS.md) includes a lint command using `submodules\Plato\Plato.CLI` and `submodules\Plato\stdlib-legacy`. The [agent guide](../plato-for-agents.md) has the current local CLI and tier paths. The [CLI dispatcher](../../src/Plato.CLI/Program.cs) routes lint, run and generation. [Interpreter documentation](../interpreter.md) attributes `plato verify` to a separate consumer. | Give every recipe a working directory, prerequisites and expected output. Separate local commands from Studio and external verification tools. Test the supported commands from a standalone clone. |

The existing [docs-525 issue](../../tracker/issues/docs-525.md) and
[documentation defect register](../reference/review/documentation-issues.md) already cover
the core contradictions. Correct each original source in the same change as its register
entry. Keep semantic questions that require a decision separate from editorial fixes.

## Then improve each reader's first session

**Human authors.** The root README explains the submodule checkout, while
[Getting started](../reference/start/getting-started.md) installs the documentation
reader. Put a direct route to the first running Plato program in both. Show the .NET SDK
prerequisite, a minimal project command, the expected law name, an edit that fails and
the corrected result. Move reader installation under its own heading. Link the tour,
cookbook and current forward library before introducing older generated artifacts. Have
a new reader run and repair a law without installing the reader or asking which tier to load.

**Agents.** Keep mandatory contribution rules in AGENTS. Link to the relevant rule or
decision for changeable language facts. Add a compact task index for authoring a function,
finding an overload, checking a law and generating a library. Point to the
[declaration exporter](../../src/Plato.ContextExport/README.md) for shapes,
[navigation](../../src/Plato.Navigation/README.md) for candidate definitions and an
executable fixture for behavior. Ask an agent with only the entry guide to declare a generic
sum, select the correct source roots and produce a passing named law. Record invented
commands, wrong paths and repair attempts.

**Maintainers.** For each supported example, identify its source, required tiers, execution
backend and expected evidence. Keep the [dated integration record](../reference/implementation/verification-2026-10-25.md)
as historical evidence. Route readers looking for current results to a fresh check. Preserve
the formal model's explicit limits wherever proofs are mentioned.

## Prevent the same divergence

1. On pull requests, run the reference freshness check **before** regeneration. The
   [Pages workflow](../../.github/workflows/pages.yml) invokes the [reader build](../../tools/reference-reader/package.json),
   whose prebuild regenerates data. A successful publication alone cannot detect drift in
   the original checkout.
2. Run [check_examples.py](../../tools/reference/check_examples.py) against a freshly built
   CLI for the tour and affected recipes. It rejects empty selections and checks reported
   verdicts. Schedule broader differential runs separately. Keep [Lean checking](../../tools/reference/check_formal.py)
   independent so readers know which evidence passed.
3. Require language changes to include an executable example, updates to the corresponding
   rule and contributor guidance, and a review of open discrepancies. Follow the
   [optimizer handbook's maintenance process](../../tools/optimizer-docs/MAINTENANCE.md)
   where compiler evidence is generated. Validate the reader's actual task as well as its links.
