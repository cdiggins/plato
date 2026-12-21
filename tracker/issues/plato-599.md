---
id: plato-599
title: Default String and literals to UTF-8 and support explicit UTF-16 strings
type: idea
status: idea
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-20
closed:
links: [plato-590, compiler-542, docs/design/self-hosting.md]
---

## Idea

Use UTF-8 for ordinary String values and literals. Keep an explicit UTF-16 type for .NET interop and code that relies on current indexing. Allow both types in the same program. Use explicit conversions so a caller can see where transcoding happens.

For example, the zero-based start of b in a😀b is byte 5 in UTF-8 and code unit 3 in UTF-16. Existing callers carrying the latter offset need to retain UTF-16 or convert their offsets along with the text.

## Done means

- [ ] Define indexing, slicing, comparison, hashing and literal typing for both representations. Distinguish raw bytes from validated text.
- [ ] Specify checked conversion for invalid UTF-8 and unpaired UTF-16 surrogates. Test ASCII, supplementary characters and embedded NULs across the interpreter, generated C# and CPU C++.
- [ ] Provide a migration path for existing String, Character, Count, At and Substring callers and native host signatures before changing the default.
