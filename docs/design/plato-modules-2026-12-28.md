# Modules in Plato: grammar and rules

**Status: proposal of 2026-12-28, waiting for the owner. Nothing here is in the language yet.**
[`SEMANTICS.md`](../SEMANTICS.md) governs until the owner approves, and [section 12](#12-edits-semanticsmd-would-need) lists what would change in it.

This document extends Proposal 2 of `docs/plans/plato-module-system-2026-12-26.md` in the plato-brep repository. That
document compares a module declaration with a table outside the language, with scoped names and with interfaces, and is not repeated here. If it
and this one differ on a rule, this one is meant.

The counts are dated measurements, taken on Plato `ba30bc7e` and plato-brep `32bd4c8eb`. [How to repeat](#how-to-repeat-the-measurements) says how.
Counts marked *prototype* come from the [prototype report](../reports/module-check-prototype-2026-12-28.md), which tried the check on 32 folders of plato-brep at `bdc17a91`.

## Summary

A folder may hold one declaration that names it and lists the modules it uses:

```plato
module Ara3D.MeshJudge
    uses Plato.Foundation, Ara3D.DrawnFace, Ara3D.MeshGrading
    laws use Ara3D.TestModels;
```

Names stay global and nothing is hidden. The compiler chooses functions as it does now, then refuses a choice that lies in a module the folder
does not list. Laws move into a `laws` block, which shipping code may not call. A law that must ship stays in a `library` block.

Four results of the measurements matter most:

- The three shipping folders of the standard library already obey every rule below that I could count. The mesher's program in plato-brep breaks two: its
  shipping code calls into law files, and five references close two dependency circles.
- The interpreter and the generated C# still disagree on one kind of call. **The C# answer itself depends on whether the
  optimizer inlined the function.** This is a defect with or without modules ([rule 6](#6-both-engines-choose-the-same-function)).
- One rule was missing from the earlier proposal: a module may not override another module's general function with a more specific one
  ([rule 5](#5-no-overriding-another-modules-function)). No shipping code does this across folders today.
- Laws are the expensive part. In the mesher's program, shipping code calls into law files 1,263 times. Some of these calls are intended: plato-brep checks a user's file by running laws on it, so a law must be able to ship ([rule 7](#7-laws)).

## Words

| Word | Meaning |
|---|---|
| library | a named `library X { ... }` block of functions |
| module | a folder with a name and the list of modules it uses |
| package | modules that are versioned together; declared outside Plato |
| program | the modules compiled together |
| shipping code | everything outside `laws` blocks |
| undeclared folder | a folder of Plato files with no module declaration |
| to *list* a module | to name it after `uses`; for code in a `laws` block, after `uses` or `laws use` |
| law | a function named `Law_...` that returns a Boolean and must be true for every argument |
| witness, generator | functions named `Witness_...` and `Generate_...` that give the law runner values of a type to test with |
| the mesher | the largest Plato program, in plato-brep; it turns STEP files into meshes |

"Rule 3" below means the rule of section 3, and so on. The rules start strict. Relaxing a rule later breaks no program; tightening one does.

The error codes `MOD001` to `MOD006` are those of the prototype being built beside this document. `MOD007` and `MOD008` are new here.

## 1. The declaration

### Grammar

In the notation of `PlatoGrammar.cs`:

```csharp
ModuleName          => Identifier + (Sym(".") + Identifier).ZeroOrMore();
ModuleNames         => ModuleName + (Sym(",") + ModuleName).ZeroOrMore();
UsesClause          => Optional(Keyword("uses") + ModuleNames);
LawsUseClause       => Optional(Keyword("laws") + Keyword("use") + ModuleNames);
Module              => Keyword("module") + ModuleName + UsesClause + LawsUseClause + EOS;

Laws                => Keyword("laws") + Identifier + Braced(MethodDeclaration.ZeroOrMore());
TopLevelDeclaration => Module | Library | Laws | Concept | Type;
```

`uses` comes before `laws use`. A list has at least one name and no trailing comma. `module Plato.Foundation;` is legal and lists nothing.
The existing helper `List(...)` accepts an empty list, so it must not be used here.

Dots are part of the name and nothing more. `Plato.Geometry` is not inside `Plato`, and listing one says nothing about the other. Module names have
a table of their own, so a module may share its name with a type or a library.

### Where it stands

- **One per folder.** It speaks for every `.plato` file directly in that folder. A subfolder is a different folder, as it is for the command line now.
- **Alone in its file.** Anything else in the file is an error. The standard library already keeps one kind of declaration per file. `module.plato` is the
  recommended file name; the compiler does not check it.
- **A folder given twice** counts once, as now.
- **Source without a path**, such as a test string, belongs to no folder and is undeclared.

A second declaration in a folder is an error, even if the two agree. So is a second folder with the same module name: a module is one folder.
A module may not list itself or list a name twice. A module named after `uses` must be in the program. One named after `laws use` must be there only when those laws are compiled ([rule 7](#7-laws)), so a misspelt name there is
reported only then.

```text
projects/mesh-judge/other.plato:1: error MOD006: this folder is already module Ara3D.MeshJudge, declared in module.plato
projects/mesh-judge/module.plato:2: error MOD006: module Ara3D.MeshJudge uses Ara3D.MeshGrading, which no folder of this program declares
projects/mesh-judge/module.plato:5: error MOD006: a module declaration must be alone in its file; move library Judging to another file
```

The compiler never looks for folders. The host, meaning the command line or a build tool, says which folders make up the program.

### A folder without a declaration

It behaves as today: it may use everything, and nobody checks it. All undeclared folders of a program count as one unnamed module.

**A declared module may not use an undeclared folder**, because there is no name to list:

```text
projects/mesh-judge/judge.library.plato:14: error MOD001: Ara3D.MeshJudge uses function Grading.LookOf(DrawnFace), but its folder library/mesh-grading declares no module
```

Declarations are therefore added from the bottom up, starting with `stdlib/foundation`.

A program with no declarations at all compiles exactly as today, apart from the engine fix in rule 6. When a declared
module and an undeclared folder meet, rules 3, 4 and 5 apply to the pair: an old folder may not repeat, override or re-implement what a declared module says. Otherwise the
promise made to the declared module would hold only until somebody added an old folder. For rule 3, all undeclared folders together count as the "module" of what they declare.

## 2. The dependency check

**Every type or function that code of a module names must be declared in that module or in one it lists.** For a function, this means the
overload the compiler chose, not every overload the name could mean.

```plato
// module Ara3D.MeshJudge uses Plato.Foundation, Ara3D.DrawnFace;
library Judging {
    IsWorse(a: DrawnFace, b: DrawnFace): Boolean => a.LookOf > b.LookOf;
}
```

```text
judge.library.plato:3: error MOD001: Ara3D.MeshJudge does not list Ara3D.MeshGrading, which declares function Grading.LookOf(DrawnFace)
```

Here `LookOf` returns a `Number`, so everything else in the line is listed.

What counts as naming:

| In the source | What is checked |
|---|---|
| a type in a field, signature, `implements`, `inherits`, `where` or type argument, or as a receiver (`Number.Pi`) | its module |
| a call, an operator, an index `x[i]`, a constant, or a function passed as a value | the module of the chosen function |
| reading a field, building a value, `match`, a sum case, `default` | the module of the type |
| a tuple or an array literal | the module of `Tuple2` and its siblings, or of `Array` |
| a conversion the compiler inserts, for an argument or a result | the module of the conversion function |
| a tuple that becomes a struct, as an argument or a result | the module of the struct |
| `==` on two values of a type that declares no `Equals` | nothing: the compiler makes the comparison |

A type that is only inferred is not checked. If `b.Make` returns a type of module `A`, a module that lists only `B` may
hold the value and pass it on. To read a field of it, the module must list `A`.

**`uses` is not transitive.** Suppose the judge lists only `Ara3D.MeshGrading`, which in turn lists `Ara3D.DrawnFace`. The judge must still list `Ara3D.DrawnFace` to name something in it.
The message says what the module was reached through:

```text
error MOD001: Ara3D.MeshJudge does not list Ara3D.DrawnFace, which declares type DrawnFace; it is reached only through Ara3D.MeshGrading
```

**A missing name is reported once for each pair of modules**, separately for shipping code (add it to `uses`) and for `laws` blocks (add it to `laws use`), with the number of uses and the place of the first. One forgotten line can otherwise give thousands of errors:

```text
judge.library.plato:3: error MOD001: Ara3D.MeshJudge does not list Plato.Foundation, which declares interface IArithmetic; 412 more uses of that module are not shown
```

A switch shows every use, for when the right repair is to remove them. A function that was "chosen over" another, as in the message further down, is always reported by itself, because listing its module may be the wrong repair.

`lint` should also print the `uses` clause that a folder needs, because writing one by hand is tedious. *Prototype:* plato-brep's dependency table names only the nearest libraries, in 35 entries. Read as `uses` lists, it gives 118,062 warnings, but for only 154 pairs of modules.
The complete lists need at most 189 entries. With everything reachable allowed, 14 uses remain that break the table.

There is no exception for `Number` or `Array`. Nearly every module lists `Plato.Foundation`, and that line stays true if the foundation is split later.

**Measured:** no reference from `foundation` reaches `geometry` or `graphics`, and none from `geometry` reaches `graphics`. The declarations
would be `module Plato.Foundation;`, `module Plato.Geometry uses Plato.Foundation;` and `module Plato.Graphics uses Plato.Foundation, Plato.Geometry;`.

### What this promises

Loading a module that the caller does not list can stop the caller from compiling. It cannot silently change the caller's answer: every function that a call reaches is either
in a listed module, or an interface implementation whose place rules 3, 4 and 5 fix.

Three limits remain:

- A module that *is* listed can still change an answer by adding a better-fitting overload, as in most languages with overloading.
- Two modules that are each correct alone can fail together, even if neither knows the other. Rules 4 and 5 do this when they share a function name: one `Describe(x: $T)` anywhere keeps
  every other module from declaring `Describe` for its own type.
- A call can meet the same fate. Take a caller that passes an `Integer` to `Scale(x: Number)`, and an unlisted module that adds
  `Scale(x: Integer)`. The new overload fits better, so the call is refused. The message names both, since either side may be the one to change:

```text
error MOD001: Base does not list Ext, which declares function Scaling.Scale(Integer); it was chosen over Sizes.Scale(Number) of Base
```

If the third limit proves troublesome between independent authors, the compiler can later leave out unlisted functions *before* choosing. That accepts
programs that are errors now and changes no program that compiles, so it can wait.

### Calls the checker does not settle

Three kinds of call have no recorded choice, but their target is known: a sum case without a payload, a function stored in a field, and compiler-made equality.
The table above covers them. Any other call without a choice is an error if one of the functions it could mean is in an unlisted module and is not an
interface implementation, which rule 3 always finds. The checker leaves some calls in generic code open until the types are known (`CHK204`); the final choice is then checked, as rule 6 says.

The checker may also find several equally good overloads with one return type and take the first (`CHK202`). In a declared module this is
an error when the overloads come from different modules, because the order of the folders would decide.

```text
error MOD008: 'Bounds' could mean Shapes.Bounds(IPointSet3D) of Plato.Geometry or Clouds.Bounds(IScan) of Ara3D.Scans, and neither fits better
```

`CHK202` is reported on 252 calls in the standard library and its laws. How many of these ties span two modules is **uncounted**; it takes a change in the solver to list the
overloads that tied. The prototype should report it before this becomes an error.

### Cycles

`uses` may not form a circle, whatever its length:

```text
library/mesh/module.plato:1: error MOD004: modules use each other in a circle: Ara3D.Mesh -> Ara3D.Step -> Ara3D.Mesh
```

`laws use` may point back. Shipping code cannot call into a `laws` block, so these blocks are compiled after all the shipping code of the program, and nothing waits for them:

```plato
module Ara3D.Brep       uses Plato.Foundation  laws use Ara3D.TestModels;
module Ara3D.TestModels uses Plato.Foundation, Ara3D.Brep;                    // allowed
```

The rule is: draw an arrow for each `uses`, ignore `laws use`, and there must be no circle.

**Measured:** the standard library has no circle. The mesher's program has two, leaving laws aside. `discretization` refers to `face-meshing` four times, for example from `AskerSamples` to `UvRegions.FaceEdges`,
and `face-meshing` is built on `discretization`. In plato-brep's `foundation`, one function, `ToSense`, names the type `EdgeOrientation` of `topology`, which closes a circle through `diagnostics` and `geometry` too.

## 3. Interface implementations

A sort must find `LessThanOrEquals` for a type it has never heard of. So **a function that implements an interface member is always found**: a call may
choose it when the caller lists the module of the *interface*, whether or not it lists the module that holds the function. Only the function is excused: a
conversion of one of its arguments is still checked by rule 2.

In return, **the function must be declared in the module of its receiver type or in the module of the interface.**

```plato
// module Shapes uses Plato.Foundation;    type Disc implements IOrderable { Radius: Number; }
// module Extras uses Plato.Foundation, Shapes;
library DiscOrder {
    LessThanOrEquals(a: Disc, b: Disc): Boolean => a.Radius <= b.Radius;
}
```

```text
disc-order.library.plato:4: error MOD002: function DiscOrder.LessThanOrEquals(Disc, Disc) implements IOrderable of Plato.Foundation for Disc of Shapes, but is declared in Extras; it belongs in one of those two modules
```

This keeps the answer fixed. Whoever can name the type and the interface has both possible homes in the program already, so no further module
can add or replace an implementation.

The receiver type is the type that stands where the interface member says `Self`, including the type of a `_` parameter. It may itself be an interface: `Area(x: IPolygonal)` may
implement `IShape.Area` in the module that declares `IPolygonal`.

**Measured.** I counted each pair of a type and an interface member that a library function fulfils.

| Program | Pairs | In the type's module | In the interface's | In neither |
|---|---:|---:|---:|---:|
| `foundation`, `geometry`, `graphics` and their laws | 2,926 | 2,193 | 733 | **0** |
| The mesher: 14 library folders and most of the standard library | 3,047 | 2,229 | 818 | **0** |

So nothing breaks with today's folders as modules. The rule would constrain a finer split. If every group of files with one stem (`matrices.*`, `transforms.*`) were a
module, 173 functions would be in neither place; `Transforms.Multiply(Matrix3x3)` is one.

## 4. Duplicates

**Two functions with the same name and parameter types are an error if either is in a declared module**, whether they are in different modules or the same one. This includes the functions of `laws` blocks
that are compiled together.
The return type, the `where` clause and the names of type variables do not make a difference, so `F(x: $A)` repeats `F(x: $B)`. A field
counts as a function of its type: `Radius(d: Disc)` repeats the field `Radius` of `Disc`. A bodiless declaration counts too.

```text
bspline-witnesses.library.plato:88: error MOD003: Ara3D.Pipeline declares UnitFraction(Number), which Plato.Geometry also declares, in library Sampling
```

**Two types with one name** are already an error everywhere, as are two libraries with one name. That stays, and a `laws` block shares the
libraries' table. Only the message improves:

```text
error: type Report is declared twice: in Ara3D.MeshJudge (judge.types.plato:4) and in Ara3D.CadRepair (repair.types.plato:11)
```

Types that a package means others to use therefore need distinctive names, such as `BrepFace`. Namespaces would lift this, and are [rejected for now](#11-alternatives-rejected).

**Measured:** there are no duplicate functions in shipping code in either program, and none that repeats a field. Among the laws there is one:
`Law_ParseNumberRoundTripsNumberToShortestString` is in both `BytesLaws` and `TextLaws` of `stdlib/tests`.
*Prototype:* over all of plato-brep there is one in shipping code. `mesh-judge` and `step` both declare `DistinctSorted(Array<Integer>)`. When they are compiled together, the judge's five calls run `step`'s copy.

## 5. No overriding another module's function

Rule 4 catches equal signatures. This rule catches a signature that is *more specific*: every parameter type is the same or narrower, and
at least one is narrower. A type is narrower than an interface it implements, an interface is narrower than one it inherits, and a type is narrower than a type variable. The comparison also looks inside type arguments, so
`Array<Number>` is narrower than `Array<$T>`.

**A function may not be more specific than a function of the same name in another module, unless both implement the same interface member.** An implementation is of course
more specific than the member's own declaration; that is rule 3's business. A field counts as a function, as in rule 4. Either module being declared is enough.

Two relations are left to rule 2, which catches them at the call: conversions such as `Integer` to `Number`, and an interface against a type variable. For the second, today's checker prefers the type variable.

```plato
// module Base uses Plato.Foundation;
library BaseLib {
    Describe(x: IArithmetic): Integer => 1;
    DescribeAny(x: IArithmetic): Integer => x.Describe;
}
// module Ext uses Plato.Foundation, Base;
library ExtLib { Describe(x: Number): Integer => 2; }
```

```text
ext.library.plato:2: error MOD007: function ExtLib.Describe(Number) overrides BaseLib.Describe(IArithmetic) of Base for some types; rename it, or make Describe an interface member
```

Rule 2 alone would report this late and in the wrong place. `DescribeAny` calls `BaseLib.Describe`, which is in its own module, so its call is fine as written. The override
only appears when `x` becomes a `Number`, perhaps in a third module. Reporting it at the declaration blames the module that caused it.

When types need their own versions, Plato has a form for that: an interface member. Rule 3 then keeps the versions in order.

**Measured:** 135 pairs of functions in the standard library stand in this relation, all inside one folder. Across folders there are none, there or in the
mesher's program. The rule costs nothing now and would be hard to add later.

## 6. Both engines choose the same function

### The defect

I ran the example of rule 5 on today's compiler, as undeclared folders. I also ran a variant whose `Describe` contains a loop, with an override for `Vector2D`:

| Call | Without `Ext` | With `Ext`, interpreter | With `Ext`, C# |
|---|---:|---:|---:|
| `3.0.DescribeAny` | 1 | **2** | **1** |
| `Vector2D(1.0, 2.0).DescribeAny(3)`, with the loop | 3 | 6 | 6 |

The first row is the disagreement that the older proposal reported, and it still reproduces: `differential: 1 mismatch(es)`. The second row is new. It shows that "do what the compiled
code does" is not a rule, because the compiled code has no single answer:

- The type checker chooses `BaseLib.Describe` for the call in `DescribeAny`. The monomorphizer, the pass that makes a copy of a function for each concrete type, chooses again only for *interface members*.
- If the optimizer inlines that choice, the result is `BaseLib`'s.
- If not, the C# writer prints `x.Describe(n)`, and the C# compiler chooses again, by its own rules. It finds `ExtLib`'s.
- The interpreter chooses again whenever the first choice has a parameter typed by an interface or a type variable. It looks at the types of the values and moves only to a function that fits strictly better (`Redispatch` in `Dispatch.cs`).

### The rule

**The function a call runs depends only on the program and on the concrete types of the call. One shared piece of the compiler decides it, before any optimization. The interpreter
and every writer use that decision and never choose again.**

It decides in two steps:

1. The type checker chooses from the types written at the call, as `SEMANTICS.md` section 6 says.
2. Some types become concrete only later, when a generic function is used. The checker's comparison is then made again, with the concrete types and the same costs.
   - The first choice stays unless another function is better.
   - If the first choice is an interface member, it moves to the implementation for the concrete type.
   - A function whose result does not fit the type found in step 1 is not considered, since the code around the call was checked for that type.

**Rule 2 applies to the choice of both steps**, for the module that holds the call. In a declared module, a second choice that lies in an unlisted module is therefore an error. Rule 5 reports nearly
every such case earlier, at the declaration:

```text
base.library.plato:9: error MOD001: Base does not list Ext, which declares function Boxes.Fit(Number, $T); it was chosen over Sizes.Fit(IArithmetic, IArithmetic) of Base for (Number, Number)
```

The interpreter works out each function only when it runs, so it reports a wrong second choice when it reaches the call. A full compile finds all of them.

Under this rule `3.0.DescribeAny` is 2 in both engines, the same as `3.0.Describe`.

I first considered the opposite: keep the choice of step 1, and let only interface members move. The older proposal leaned that way. It is simpler to state, but it is worse here:

- `x.Describe` would give one answer in a generic function and another where the type is known. (The recommended rule still allows this for a function with a different result type. The standard library has two such
  pairs, for example `Compose(Motor3D, Motor3D)`, which returns a `Motor3D`, and `Compose(IRigid3D, IRigid3D)`, which returns a `Pose3D`.)
- The standard library relies on step 2. It has 65 calls in generic functions, to 21 different functions, for which a more specific version exists in the same folder. For example, `Algebra.AlmostEqual`
  calls the general `Abs(IReal)`, and `Primitives` has its own `Abs(Number)`.
- The C# writer would have to print copies that it now leaves out. In the second row above it writes no `Describe(Vector2D)` for `BaseLib` at all.

### What must change

- **Monomorphizer:** apply step 2 to library functions as well as interface members, before inlining.
- **Interpreter:** use the same comparison for step 2. Today it has costs of its own: 0, 1, 2 and 3 for exact, type variable, interface and conversion, where the checker uses 0, 2, 3 and 5. The sums can
  rank two functions differently. It must also use the types from the checked program where a value cannot tell its own type; an empty array is the case I expect (*inferred, not tested*).
- **Writers:** a printed call must reach the decided function. Where the target language could choose another overload, print a qualified or distinct name.

This applies to every program, declared or not. It can change an answer where the engines or the optimizer settings can disagree today, and where the interpreter and the C# compiler agree on a function that the checker's costs would not
pick. Running the laws in both engines before and after will show whether any exist.

## 7. Laws

### The block

```plato
laws JudgingLaws {
    Law_WorseIsNotSymmetric(a: DrawnFace, b: DrawnFace): Boolean => !(a.IsWorse(b) && b.IsWorse(a));
}
```

A `laws` block has the form of a `library` block and holds only functions. The naming conventions stay: `Law_`, `Witness_`, `Generate_`, `Measure_` and `Premise_`.
A function without such a prefix is a helper. No law changes its name. Recorded verdicts and filters use the block's name too, as in `Part21ReadingLaws.Law_InstanceIdsPositive`, so they stay valid where the block keeps its name.

The rules:

- **(a)** **Shipping code never sees a `laws` block.** Its functions are not candidates when shipping code is compiled, so a law file cannot change what ships. If a name
   is found nowhere else, the error says where it is.
- **(b)** **A `laws` block is private to the laws of its own module.** Helpers that several modules' laws need go into a `library` block, usually in a module made for it and listed under `laws use`.
- **(c)** Code in a `laws` block may use its own module's code, the modules after `uses`, and the modules after `laws use`.
- **(d)** A function in a `laws` block may not implement an interface member, act as a conversion, or override shipping code. Any of these would make code behave differently under test.
- **(e)** **A law may also stand in a `library` block. It is then shipping code**, and follows the rules for shipping code: it may be called, and it may use only the modules after `uses`. The law runner still runs it.

So the block says what ships, and the prefix `Law_` says what the runner runs.

```text
validation.library.plato:40: error MOD005: function BrepGeometryLaws.SampleIn(...) is declared in a laws block of Ara3D.Brep; shipping code may not call it
```

### Laws that check a user's data

plato-brep's `validation-checks-*` files hold functions named `Check_...`. Each runs one law on the model a user has loaded and reports where it fails. This is a product feature, and point (e) is there for it:

```plato
library Part21Rules {          // now in step-part21.laws.plato
    Law_InstanceIdsPositive(f: Part21File, i: Integer): Boolean
        => !f.IsInstancePosition(i) || f.Instances[i].Id.Value >= 1;
}
```

The law keeps its name and its text; it only moves to a `library` block, with the helpers it calls. The move has costs:

- If the old block also holds laws that need not ship, one of the two groups gets a new block name. Its recorded verdicts and filters must be updated.
- The law and its helpers become shipping code, so `MOD003` or `MOD007` may report a clash of names. Renaming settles it.
- A helper that reaches a module under `laws use` cannot move as it is. Split it, or list that module under `uses` if this makes no circle.

The runner still tries such a law on witnesses that should satisfy it. The `Check_` function reports where a user's model does not.

Two other answers were considered:

- *An ordinary function that both the law and the check call.* This is good style where the property has a natural name, and needs no rule. As a requirement it would add a second name for every such law.
- *Letting a module run the `laws` blocks of a module it lists.* Laws would then ship without saying so, along with whatever they reach through `laws use`. They could also form a circle with the code.

### Which laws are compiled

The host names the modules under test. The runner runs their laws, in both kinds of block. Their `laws` blocks are compiled, and their `laws use` modules must be in the program. The `laws` blocks of other modules
are parsed and set aside. Without this, using `Ara3D.Brep` would require `Ara3D.TestModels` as well. Code generation sets all of them aside unless the compiled law
backend asks for them.

The law runner is part of the host, so rule 2 does not bind it. Two of its habits need a rule:

- **Where values come from.** For each type it must build, including the types of fields, it uses the witnesses and generators in the `library` blocks of the module that declares the type, in the modules that the module under test lists after `uses` or `laws use`, and in the `laws` blocks of the
  module under test. This holds for laws in both kinds of block: a law that ships is still tested on values from a test module, though its own code cannot name that module. A generator exists because values built field by field may be invalid. One that the laws of *other* modules need must therefore be in a `library` block, which is allowed.
- **Which types it tries.** A law over an interface runs on every type that implements it. That must mean the types in the module under test and in the modules it lists after `uses` or `laws use`. Otherwise a verdict would
  depend on what else is loaded, above all in the law server.

### Migration

Undeclared folders may hold `laws` blocks too; for point (b) they count as one module. Nothing depends on the `.laws.plato` file ending.

So the change can go file by file. The compiler finds shipping code that calls into a `laws` block. It does not find a law file that nobody converted, since a law in a `library` block is legal; `lint` should list each such law that no shipping code calls.

*Prototype:* over 32 folders of plato-brep, 1,289 uses outside law files name something declared in one. They fall into three groups:

| Files | Uses | What to do |
|---|---:|---|
| `*witness*`: models with known answers | 626 | These are test material. A witness that only its own module's laws need goes into a `laws` block, with its helpers. One that other modules' laws need goes into a `library` block of a test module, which they list after `laws use`. |
| `validation-checks-*` | 401, of which 298 run a law | Move the laws that are run, and their helpers, to `library` blocks. |
| others | 262, of which 62 run a law | Case by case. Some are slips, such as shipping code that calls the sample function `TriCriteria`. |

What is left in a law file then changes the word `library` to `laws`. My own counts are of calls only, over a smaller program. For the mesher the prototype has 1,227 uses, counting a name once per line, where I have 1,263 calls:

| | Standard library | Mesher's program |
|---|---:|---:|
| `Law_` functions | 429 | 2,825 |
| Calls from shipping code into law files | 0 | 1,263, to 471 functions |
| Calls from laws into another folder's law files | 0 | 529 |
| `Witness_` and `Generate_` functions; of these in law files | 0 | 578; 280 |

None of the 553 `.laws.plato` files in plato-brep declares a type, so a block of functions is enough. Some witness files come with a `.types.plato` file; those types go to a test module, or stay in shipping code. `stdlib/tests` declares one type, which would move to a file of its own.

## 8. Sealed types

`sealed by CheckMesh` lets every function named `CheckMesh` that returns the type construct it. With modules this leaves a gap: any module could add an overload. **For a type in a declared module, only
functions in shipping code of the same module count.** Anything else is the existing error:

```text
error CHK311: 'CheckedMesh' is sealed by CheckMesh of Ara3D.Mesh; 'CheckMesh' of Ara3D.Tooling may not construct it (constructor call)
```

## 9. Words that stay ordinary names

None of the new words can be reserved. Counting lines of code, without comments and strings, on 2026-12-28:

| Word | plato-brep | Plato |
|---|---:|---:|
| `uses` | 227 | 0 |
| `module` | 8 | 0 |
| `use` | 7 | 13 |
| `laws` | 0 | 0 |

(An earlier count gave 169 lines for `uses` and 8 for `laws`. The repository has changed since, and the method may differ.)

They need no reservation. At the top level of a file, only a declaration can start, so `module` and `laws` are unambiguous there. `uses` and `laws use` have meaning only between `module` and the semicolon. I tried
the grammar above on a copy of the parser. It accepts `module uses uses uses;`, and a function with parameters named `uses`, `laws`, `use` and `module`. It refuses `module A uses ;`, `module A uses B, ;`, `module A.;` and
`module A uses B laws C;`.

An older compiler reports a parse error on a file with a `module` or `laws` declaration. A repository must therefore update its Plato version before it adds one.

## 10. What is left out

### For later, without breaking source

| Addition | Why it can wait |
|---|---|
| `exports A, B` after the other clauses | Without it everything is visible, as now. A module that adds it narrows only itself. |
| `uses X as Y` | Optional, inside a declaration that already exists. |
| `Y::F(x)` | `::` is not a token today. The dot is taken: `Samples.ValueAt(s)` means `ValueAt(Samples, s)`. Useful only if duplicates are allowed. |
| passing on a listed module | Not being transitive is the strict choice; a marked exception only accepts more. |
| choosing among listed modules only | Accepts programs that rule 2 refuses. |
| `entry F, G`, the functions a host calls | It would replace the root flags of the C++ writer. It says nothing about dependencies. |

### Never in the language

Versions, folder paths, repository addresses, download locations and package manifests stay outside. A version in source would need an edit in every module at each release. A path would tie the
source to one checkout. A package manifest says which modules belong together, at which version, and where they come from. The host reads it and gives the compiler a list of folders. The compiler reads only
`module` declarations, and reports a missing one by name.

## 11. Alternatives rejected

| Alternative | Why not |
|---|---|
| Names private to a module | Plato excludes visibility on purpose. At least 84% of layer functions in plato-brep are never named outside their layer, so the lists would be long (older proposal, section 5). |
| Names scoped to a module | Every writer and tool that takes a bare name would change. It also gives up "one name, one meaning", which makes searching easy. Worth another look if independent authors publish Plato libraries. |
| Imports in each file | Many lists to maintain where one per folder is enough. The folder is the unit that is reused, not the file. |
| Versions in `uses` | See section 10. |
| A table outside the language only | It works in one repository, and plato-brep has one. It cannot travel with a library, and it cannot see which overload was chosen. |
| `uses` that is transitive | A module could drop a dependency and break modules that never listed it. |
| An automatic `uses Plato.Foundation` | A hidden dependency, wrong as soon as the foundation is split. |
| Hierarchical names, where `A` includes `A.B` | The list would no longer say what is used. |
| Treating `*.laws.plato` files as law code | The meaning of code would depend on a file name. Files given as text have none. |

## 12. Edits `SEMANTICS.md` would need

| Section | Edit |
|---|---|
| 1, The model | "Declaration order never matters" is untrue where `CHK202` takes the first overload; say so. Five kinds of declaration, not three. Replace "There are no modules, imports, or namespaces" with: names are global, and a folder may be a module whose dependencies are checked. "Compiled together from a folder" becomes "from the folders the host gives". |
| 2, Sealed types | Only functions of the type's own module count (section 8 here). |
| 3, `library` | Add the `laws` block and who may call it. "Functions from all libraries ... form one global overload group" gains: a `laws` block's functions are left out for shipping code. |
| 4, `interface` | Where an implementation may be declared, and that it is always found. |
| 5, Generics | "A program's meaning never depends on monomorphization" needs the second step of rule 6: the choice is made again for the concrete types. |
| 6, Overload and name resolution | Rules 2, 4, 5 and 6, and the fact that a type variable is preferred to an interface, which rule 5 does not follow. Correct "ambiguity is never silently resolved": `CHK202` does resolve it silently today, except in declared modules under this proposal. |
| 8, Not in the language | Remove "modules" from the last item. Add: private names, namespaces, file imports, versions and paths. |

`docs/plato-overview.md`, `docs/interpreter.md` (dispatch and the law runner) and `docs/reference/` repeat some of these statements and would follow.

## 13. Effect on the tools

| Part | Change |
|---|---|
| Parser | Two grammar rules, in the separate `parakeet` repository, so one commit there and one here to use it. |
| Checker | One pass over choices it already records, one over declarations, and the cycle check. |
| Interpreter | Rule 6. It also skips the laws that are set aside. |
| C# writer | No change to types, classes or names; a module is not a C# namespace. Calls must reach the decided function (rule 6). |
| C++, CUDA, GLSL, WGSL, Rust, TypeScript writers | No new output. Rule 6 can change which function some generic calls reach. The output for the 65 calls must be compared before and after; I ran only the interpreter and C#. |
| Generated file order | Unchanged: still the order of the folders. That order no longer affects an answer in declared modules. |
| Navigation index | Learns two declarations. "Go to definition" on a module name opens its declaration, and "find references" lists the modules that use it. It still offers every overload of a call; only the checker knows the chosen one. |
| `plato_check` | Reports the `MOD` codes. Editing a `module` declaration needs a full compile, not the quick update for function bodies. |
| Law runner | Finds `Law_` functions in both kinds of block. |
| Law server | May keep every module loaded without hiding a missing dependency, since the check reads the lists. It can run only the laws of the modules that an edit reaches. |
| `lint` | Prints the `uses` clause a folder needs. Lists each `Law_` in a `library` block that no shipping code calls. Could warn about a listed module that is not used. |

## 14. Order of work

Each step works by itself.

1. **Rule 6**, in the monomorphizer, the interpreter and the C# writer, with both rows of its table as tests. It is a defect today.
2. **Grammar and binding.** Every tool accepts the two declarations. No check yet.
3. **The checks as warnings**, on request, reported once for each pair of modules, with the `uses` clause a folder needs. The prototype gives the warnings for `MOD001` to `MOD006`, but does not yet group them or print the clause.
4. **Declare the standard library:** three shipping folders, then `future`. Count the ties of `MOD008`. Then make the checks errors.
5. **`laws` blocks** in `stdlib/tests`, and its `module` declaration.
6. **plato-brep**, once it uses a Plato version with step 4: `laws` blocks file by file, then declarations from the lowest library up. `library/libraries.tsv` names each library's
   nearest dependencies and allows whatever they reach. The first declarations can be generated from it, and need up to 154 more entries. While both exist, a script should compare them; afterwards the table keeps only what is not in Plato, such as which project owns a folder.

`SEMANTICS.md` changes in the same commit as each rule it describes.

## 15. Decisions for the owner

| # | Decision | Recommended |
|---|---|---|
| 1 | Does Plato get a checked `module` declaration? This reverses "modules ... out of scope by design". | Yes, before the first library moves to another repository. |
| 2 | May a declared module use an undeclared folder? | No. Declare from the bottom up. |
| 3 | Do rules 3, 4 and 5 also bind an undeclared folder that meets a declared module? This is the one place where an old folder can stop compiling. | Yes. Rules 3 and 4 affect one function in plato-brep today, `DistinctSorted`, and only when `mesh-judge` and `step` are compiled together. Rule 5 affects none in the standard library or the mesher's program. |
| 4 | Must every module list the foundation? | Yes, no automatic entry. |
| 5 | May a module override another module's general function? | No, except through an interface (rule 5). |
| 6 | When a generic function reaches a concrete type, does the best function for that type run, or the one chosen when the generic function was checked? | The best for the concrete type, in both engines. The older proposal leaned the other way. Fix this whatever happens to modules. |
| 7 | May laws call helpers in another module's `laws` block? | No. It means moving the helpers behind 529 calls in plato-brep, into the planned test-models library. |
| 8 | May a law ship, so that code can run it on a user's data? | Yes, if it stands in a `library` block (rule 7 (e)). |
| 9 | Do `laws` blocks come with modules, or later? | With them, but as their own step. The calls from shipping code into law files are most of the work. |

## What was not checked

- Ties between modules (`MOD008`) are uncounted.
- C++ and the other writers were not run on the examples of rule 6.
- The counts come from calls whose choice the checker recorded. 116 calls in the standard library and its laws have none, and 4,867 in the mesher's program; many of those are sum cases without a payload. Constants named without a call were not counted.
- The effect of step 2 of rule 6 on existing laws is not measured; it needs the engine change.
- `stdlib/future`, the legacy library, and the plato-brep libraries outside the mesher's program were not part of my counts. The prototype covers the last, but not for rule 5.
- The excuse for interface implementations was tried only in a wider form, which does not ask the caller to list the interface's module. *Prototype:* with complete lists nothing needs it, so today's code does not show whether it is too wide.
- Only the grammar was tried in code. The messages above are drafts.

## How to repeat the measurements

- **The disagreement.** Put the two libraries of rule 5 in folders `base` and `ext`, and in a third folder the law `Law_AnyIsOne(n: Integer): Boolean => 3.0.DescribeAny == 1;`. Run
  `Plato.CLI run stdlib/foundation base ext laws --laws --filter=Law_AnyIsOne --differential`. For the second row, give `Describe` a second parameter `n` and a `while` loop that counts to `n`, by ones in `base` and by twos in `ext`.
- **Counts.** A small program over `Plato.Compiler` compiled each set of folders once and read `Compilation.TypeCheckResults` (chosen functions), `ConcreteType.ImplementationFor` (rule 3) and the library functions' signatures (rules 4 and 5).
  "Law file" means a `.laws.plato` file or a file in `stdlib/tests`. The first program was `foundation`, `geometry`, `graphics` and `tests`. The second was the list in plato-brep's `library/tools/shipped-program.txt`.
- **Words.** Tracked `.plato` files, comments and string literals removed, lines that contain the whole word.
