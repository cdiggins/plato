---
id: compiler-618
title: Interpreter resolves array membership to an ISet host obligation
type: bug
status: idea
priority: "?"
effort: "?"
risk: "?"
area: compiler
sprint:
created: 2026-12-21
closed:
links: [plato-617]
---

With the generic marker in experiments/plato-core/ir, replace CoreCppGeneric's body
in cpp/core-cpp.library.plato with `=> parameters.Contains(CoreType.CoreGeneric);`.
Run the core differential laws using experiments/plato-core/check.py.
Law_CoreCppTemplate, Law_CoreCppArity and Law_CoreCppSharedNodes failed in
the interpreter with `host obligation: ISet.Contains on Array<CoreType>` while
generated C# passed. The same error prevented CoreFactorialCpp from emitting code.
The emitter uses a direct indexed search until resolution and dispatch agree.

## Done means
- [ ] Isolate array membership on closed sums and fix the interpreter dispatch or binding error.
- [ ] Check both hit and miss against compiled C#.
