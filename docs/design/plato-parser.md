# Parsing Plato in Plato

The [runnable syntax experiment](../../experiments/plato-parser/README.md)
implements the scanner, an explicit stack for predictive descent and precedence
climbing, and a self-parse check under [plato-604](../../tracker/issues/plato-604.md).
It uses contiguous postorder subtrees in place of a separate edge table.
The original [design review](../../tracker/issues/plato-600.md) below describes
the intended direction. See the experiment README for coverage and differences.
The broader [self-hosting work](self-hosting.md) remains under
[plato-590](../../tracker/issues/plato-590.md).

**Write a byte scanner and use recursive descent for declarations and statements.
Use precedence climbing for expressions.** Start with a single expression and
an explicit stack. This lets one loop own every growing table. A host supplies
file bytes and renders diagnostics. All recognition and tree construction run
in Plato.

## What to take from Parakeet

The baseline is Plato main at `ef476630` with
[Parakeet at 95b56ea4](https://github.com/ara3d/parakeet/tree/95b56ea4adc9cd208008e4282dd05465282b4ff8).
[Document](../../src/Plato.CLI/Document.cs) reads a .NET string and calls
`CommonParsers.PlatoParser`. In the pin, see `Parakeet.Parsers/CommonParsers.cs`
and `Parser.cs`. The start rule is `PlatoGrammar.File`. Matching creates a
parse tree and a factory builds a concrete syntax tree. The CLI calls
[ToAst](../../src/Plato.AST/AstNodeFactory.cs) on that tree.

* In `Parakeet/Rule.cs`, sequence composes rules and ordered choice tries each
  alternative from the same state until one succeeds. That makes the grammar
  readable. Porting it would require a representation for recursive rules,
  speculative state, discarded nodes and tree translation. These costs buy
  little for one grammar with mostly distinctive opening tokens.
* Keep the named productions, explicit end check and synchronization points in
  `Parakeet.Grammars/PlatoGrammar.cs`. Use `CommonGrammar.cs` for identifier,
  number and comment boundaries. Check alternatives with read-only lookahead
  before writing nodes. For example, scan a possible parenthesized parameter
  list through its closing delimiter and check for `=>` before choosing lambda
  over grouping or tuple. Cache matching delimiters if rescanning becomes costly.
* `PlatoTokenGrammar.cs` supplies shared rules. Its separate tokenizer also
  recognizes whole declaration fragments and runs of operator characters.
  The file parser never consumes that stream. Borrow its fixtures, not its
  token boundaries.
* A Pratt parser can give each prefix and infix its own parsing function.
  For this grammar a postfix loop, a prefix stack and one binary precedence
  lookup suffice. Climbing avoids a dispatch framework and a production per
  binding level. Keep assignment and conditional expressions explicit.

## Source and tokens

Use the original immutable `Bytes` and zero-based half-open ranges. A token holds
a kind, start and end. Its spelling is a source slice. Associate the whole result
with a file ID and the backing bytes. Guard every read with a bounds check.
Reject inputs whose end cannot fit the target integer before indexing.

1. Run [ValidUtf8PrefixLength](../../stdlib/foundation/utf8.library.plato).
   On failure report the sequence start plus the view base and stop that file.
   Propose skipping one initial UTF-8 BOM while retaining its byte cost. Test
   this separately from the CLI's BOM-sensitive `File.ReadAllText` behavior.
2. Use [ASCII predicates](../../stdlib/foundation/ascii.library.plato) for
   `[A-Za-z_][A-Za-z_0-9]*`, digits and whitespace. Match contextual words
   against complete identifiers. Skip spaces and line or block comments before
   recognizing division. Keep gaps recoverable from the source. Record line
   starts even in skipped text, counting CRLF once. Probe embedded NUL separately.
   Parakeet includes it in space characters. Initially diagnose it outside
   comments and literals to expose this difference.
3. Match known punctuation longest first, including `=>` before `=`. Keep
   consecutive generic closers separable. Scan unsigned decimals, keeping
   unary minus separate. When adding floats, require digits after the decimal
   point so `1.Twice` remains member access. Check signed exponents, suffixes,
   hex and both binary prefixes against the pin. Its lowercase `0b` alternative
   is written separately from the uppercase branch with digits.
4. Preserve raw quoted ranges including escapes. Once supported, accept valid
   multibyte text inside comments and literals. Elsewhere consume a complete
   unexpected scalar per error. Emit one zero-width end token at byte length.

ASCII byte and UTF-16 indices coincide until non-ASCII text appears.
In `/*😀*/x`, x starts at byte 8 and UTF-16 unit 6. Convert only at a
boundary such as comparing Parakeet locations. Count the UTF-8 bytes of the
decoded prefix and restore any skipped BOM. Compute display columns separately.
String indexing on the interpreter, C# and CPU C++ uses UTF-16 units.
`ToText` and `ToBytes` cannot transcode UTF-8.
[plato-599](../../tracker/issues/plato-599.md) proposes changing the default
and retaining explicit UTF-16. The scanner requires neither that change nor
a checked whole-file String codec.

## First executable example

Parse this expression through end of input, without a final newline.
For the existing CLI wrap it in
`library Probe { F(x: Integer): Integer => …; }` and subtract the prefix
length when comparing positions.

```plato
x - 2 * 3 - 4
```

| Kind | Spelling | Byte range |
| --- | --- | --- |
| Name | x | [0,1) |
| Minus | - | [2,3) |
| Integer | 2 | [4,5) |
| Star | * | [6,7) |
| Integer | 3 | [8,9) |
| Minus | - | [10,11) |
| Integer | 4 | [12,13) |
| End | | [13,13) |

```text
0 Name(x)          [0,1)
1 Integer(2)       [4,5)
2 Integer(3)       [8,9)
3 Multiply(1,2)    [4,9)
4 Subtract(0,3)    [0,9)
5 Integer(4)       [12,13)
6 Subtract(4,5)    [0,13)
```

Here the numbers in parentheses on binary rows are child indices.
Multiplication binds first and subtraction groups left. The root represents
`(x - (2 * 3)) - 4`. Evaluate with x equal to 12 as a secondary check
for 2. Compare tree shape first because arithmetic can hide grouping errors.

## Construction in current Plato

Use a distinct `NodeIndex` product around Integer and an array of node records
with ranges and a sum payload. Leaves point to token positions. Binary nodes
carry an operator token and two node indices. Emit children first, requiring
each child index to be nonnegative and smaller than its parent. For calls,
accumulate direct children in scratch space and copy their indices to one
contiguous edge range on close. Test `f(a,g(b,c),d)` for interleaving.
Check bounds and traverse with a work stack. No recursive value layout or
[indexed table syntax](indexed-tables-language-proposal.md) is needed.

Use [List and Buffer](../../stdlib/foundation/intrinsics.library.plato)
locally. Rebind after Add or Set and Freeze once. A token-sized Buffer with
a logical top supports push and pop without a removal operation. Respect
[affine restrictions](../affine-types.md) on storing builders in fields or
generic results. Start with separate scan and parse loops. Helpers take
immutable input and cursor and return decisions or the next cursor.
For larger productions, try recursive descent returning immutable ranges
into tokens, with node emission owned by the caller. If nested productions
need to emit into the same table, encode their pending work as tagged frames
in that loop. Avoid repeated concatenation of immutable subtrees.

For a left-associative binary operator of precedence p, parse its right side
with minimum p + 1. Implement this by saving the left node, operator and
previous minimum on a frame. Reduce and restore when the next precedence
falls below the minimum or a delimiter ends the expression. Recheck the same
lookahead after reduction. A grouping frame stops reductions at its opener.
This handles long flat chains without recursive calls. Bound nested descent
and diagnose excessive depth. [compiler-516](../../tracker/issues/compiler-516.md)
records stack exhaustion during concrete tree construction.

Use [Result](../../stdlib/foundation/result.types.plato) for a single failed
read or parse. Match before accessing a success value. Main includes fixes for
[inferred subjects](../../tracker/issues/compiler-595.md) and
[nested reconstruction](../../tracker/issues/compiler-594.md).
For recovery return frozen nodes, roots and diagnostics together. Defer
[InternBytes](../../stdlib/foundation/interning.library.plato) until consumers
need shared spellings. Its SpellingIndex identifies text, not a declaration.
Keep views alive through use and copy before CPU arena reset. SmallMap and
SmallSet already work for small tables. No general dictionary is required.

## Compatibility and recovery

Use [SEMANTICS](../SEMANTICS.md) for language intent. Record separate outcomes
for recognition, AST construction, resolution and checking. In particular,

- Parakeet recurses right for binary expressions. The AST factory rotates
  equal and looser precedence and moves binary operations inside a conditional's
  condition. Test every pair in [Operators](../../src/Plato.AST/Operators.cs),
  repeated subtraction and division, explicit grouping, `-x.Twice + 3`,
  indexing, mixed prefixes and nested conditionals. Apply tight postfixes
  before prefixes, then binary operators, then conditional. Check mixed prefix
  order explicitly against the factory's iteration order.
- The precedence table lists shifts but the binary name map omits them.
  Grammar spellings such as `and`, `+=` and prefix `++` also exceed the maps.
  Keep these as probes. Handle `=` separately with an identifier target.
  Distinguish unsupported syntax from a malformed expression.
- Normalize indexing to `At`, tuples to `TupleN` and loop forms to the common
  loop shape only for AST comparisons. Preserve grouping and original ranges
  for diagnostics. A parsed `foreach` fails resolution. Duplicate sum cases
  belong to checking, as [compiler-588](../../tracker/issues/compiler-588.md)
  illustrates. Neither should become a scanner error.

Report a stable code, file, byte range, expected construct and actual token.
Start with the first error. For `x +` expect an operand at [3,3).
For an unterminated block comment report from the opener through end.
Later insert an error node, skip to a comma or closing delimiter at the
current nesting level for lists, and synchronize statements at a semicolon
or closing brace as in Parakeet's AdvanceOnFail. Consume the semicolon and
leave the brace for its owner. At file scope restart at a declaration opener.
Each recovery must consume input, unwind a frame or terminate. Limit diagnostics,
retain the next valid declaration and disallow compilation of recovered trees.

## Experiments in order

1. **Freeze the comparison cases.** Use the pinned `Parakeet.Tests/PlatoTests.cs`
   file and tokenizer fixtures under `input/plato`, the
   [sum](../../tests/PlatoTests/Parsing/SumTypeParsingTests.cs) and
   [constraint](../../tests/PlatoTests/Parsing/TypeConstraintParsingTests.cs)
   tests and [location tests](../../tests/Plato.Navigation.Tests/ParserErrorLocationTests.cs).
   Capture a normalized tree with ordered children, operator spellings and
   literal text from the CLI path. Compare leaf locations after conversion.
   Derive full expression ranges from syntax because rotated AST locations
   can identify only an operator. Label known differences by stage.
2. **Run one expression law.** In a proposed flat `experiments/plato-parser`
   folder use foundation plus Plato laws over explicit byte fixtures. Start
   with ASCII names, decimal integers, spaces, comments, parentheses and
   `+ - * /`. Require exact rows above, full consumption, a missing operand,
   unmatched parentheses and trailing junk. Test a hand-built invalid index
   independently. Run the proposed command below once the folder exists.
3. **Parse a complete file.** Accept the Probe wrapper, typed parameters,
   expression bodies and multiple methods. Add postfix calls, members,
   indexing, unary operations, remaining supported binary operators and
   conditionals. Compare canonical trees including a valid method after a
   broken one. Generate operator pairs, mutate delimiters and truncate input
   at every token. Assert termination and in-bounds spans.
4. **Cover the implementation language.** Inventory syntax in the scanner
   and parser sources first. Add product and sum types, generic arguments,
   `$T`, constraints, blocks, locals, assignment, if, while, return and match.
   Add arrays, tuples, lambdas, quoted literals and the remaining numeric
   forms against real examples. Then cover interfaces, primitives, unique
   declarations and other forms used by foundation. Test nested generic
   closers versus comparisons. Keep a list of unsupported productions.
5. **Parse the parser.** Compile the Plato experiment with today's compiler.
   Feed the resulting parser its own unchanged Plato files and require clean
   end of input and matching normalized trees per file. Repeat on the
   [tour](../reference/implementation/examples/tour), foundation and then
   geometry and graphics. Report every difference with a minimized fixture.
   The current compiler is C#. Parsing future compiler modules as they move
   to Plato is a separate milestone from compiling a compiler with itself.

```powershell
dotnet run --project src/Plato.CLI -c Release -- run stdlib/foundation experiments/plato-parser --laws --filter=Law_Parser --profile=cpu64i32 --differential
```

Require named passes on interpreter and generated C#, with no skips or
degraded bodies. This comparison checks execution engines. The independent
CLI tree comparison checks syntax. Follow the [native example](self-hosting.md)
with parser law roots on CPU C++ and actually invoke them. Inspect
[the FromIntegers reporting issue](../../tracker/issues/compiler-600.md)
when preparing byte fixtures. Exercise empty input, CRLF, BOM, supplementary
text, invalid UTF-8, long chains and deep nesting on each engine. Keep any
change to language acceptance or CLI integration subject to separate review.
