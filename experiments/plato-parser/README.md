# Parse Plato with Plato

Compile these sources with the existing CLI and foundation. The grammar is
in [grammar.library.plato](grammar.library.plato). The scanner, parser and
tests are ordinary Plato code. The [comparison host](check/Program.cs)
supplies files and checks the results against the pinned CLI parser.

## Run from the repository root

```powershell
dotnet run --project src/Plato.CLI -c Release -- run stdlib/foundation experiments/plato-parser --laws --filter=Law_Parser --profile=cpu64i32 --differential
powershell -File tools/dotnet-build-record.ps1 -Project experiments/plato-parser/check/ParserCheck.csproj -TargetName parser-check
dotnet run --no-build -c Release --project experiments/plato-parser/check -- stdlib/foundation stdlib/geometry stdlib/graphics docs/reference/implementation/examples/tour
```

The first command checks the interpreter against generated C#. For native
execution use the [CPU recipe](../../docs/design/self-hosting.md) with
`experiments/plato-parser` as the laws folder and the `Law_Parser` functions
in [parser.laws.plato](parser.laws.plato) as roots.

The last command always parses this directory, plus any files or flat
directories supplied as arguments. It compares method names and binary
operator postorder per file. For pairs of binary operators it compares
both operands and operators in postorder. It also exercises deep grouping
and long addition chains on the generated parser alone. It fails on syntax
diagnostics, disagreement or degraded C# bodies. The host enables loop
lowering explicitly pending [compiler-608](../../tracker/issues/compiler-608.md).

## Consume a tree

Call `ScanSource(bytes)`, `ParseFormula(bytes)` or `ParseSource(bytes)`.
For example, `"x - 2 * 3".ToBytes.ParseFormula` works for ASCII. Supply
original UTF-8 bytes for real files. Keep the backing storage alive. The
scanner validates UTF-8, skips an initial BOM and comments, and keeps
zero-based half-open byte spans. Slice Source with Start and End for exact
spelling. Text holds ASCII names and punctuation. Numeric and quoted tokens
retain their source ranges without conversion.

Check Problems before using the tree. Expected and Found describe the
failure and Start and End select the bytes. Scanner errors stop parsing.
Syntax recovery skips to another member or declaration. A partial table can
contain Error nodes. Associate the file path with the result in the host.

The last node of a successful parse is the root. Its Anchor indexes Tokens.
The subtree of node i is the inclusive row range from Nodes[i].First to i.
Start at i minus one and walk backwards to enumerate children right to left.
After visiting child j, jump to Nodes[j].First minus one. Stop below the
parent's First. For a binary expression the right child is i minus one and
the left child immediately precedes the right subtree. This avoids separate
edge storage and keeps nested call arguments together.

## Scope

The parser handles product and sum declarations, interfaces, libraries,
generic types and constraints, expression and block bodies, initialized
locals with `var` or explicit types, assignment,
if, while, do-while, for, foreach, return, calls with positional or named
arguments, generic constructors, indexing, arrays, grouping and tuples, lambdas,
match, conditional and binary expressions. Tuple syntax shares Group with
parentheses. An explicit stack runs the predictive rules and precedence
climbing. There is no recursive host call per nested expression.

This is a syntax experiment. The shipping CLI still uses Parakeet. Passing
the corpus does not establish full AST or diagnostic equivalence. Literal
suffixes, interpolation, verbatim strings, casts, uninitialized local declarations,
multiple declarations in a for initializer and the full set of legacy productions are outside the tested
subset. Quoted ranges do not validate escape semantics or character width.
Resolution, checking, execution and code generation remain separate stages.
See the [design](../../docs/design/plato-parser.md) and the
[independent compiler experiment](../plato-core).
