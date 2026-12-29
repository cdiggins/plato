// Warns where a program does not keep to its module declarations.
using System;
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.Compiler.Modules
{
    /// <summary>
    /// The module check. It reads what overload resolution chose and changes nothing: names stay global, and a program
    /// means the same with and without it. A declaration in a folder without a module is never part of a warning.
    ///
    /// A use is a type written in the source, the sum type of a match, or a function the type checker chose for a call, for a
    /// function passed as a value, or for a conversion it inserted. A tuple converted to a type is a use of that type, and of
    /// the conversions of its elements. In a generic function the choice is the one made for the function as written, not one
    /// made again later for a concrete type. The functions the compiler makes for the cases of a sum are not compared for
    /// duplicates.
    /// </summary>
    public sealed class ModuleChecker
    {
        /// <summary>The ending of the files that hold a module's laws.</summary>
        public const string LawFileSuffix = ".laws.plato";

        // A type or a library lies in one file, so a function lies where its owner does.
        private readonly record struct Place(ModuleDeclaration Module, bool InLaws);

        private readonly Compilation _compilation;
        private readonly ModuleGraph _modules;
        private readonly InterfaceFulfilment _fulfilment = new();
        private readonly Dictionary<TypeDef, Place> _places = new();
        private readonly HashSet<ModuleFinding> _findings = new();
        private int _exempt;
        private int _unsettled;

        private ModuleChecker(Compilation compilation, ModuleGraph modules)
            => (_compilation, _modules) = (compilation, modules);

        /// <summary>Checks a completed compilation. Reads <see cref="Compilation.TypeCheckResults"/>, which costs a type check
        /// of the whole program unless the caller has already asked for it.</summary>
        public static ModuleCheckResult Check(Compilation compilation, ModuleGraph modules)
        {
            var checker = new ModuleChecker(compilation, modules);
            checker._findings.UnionWith(modules.Findings);
            if (modules.Count > 0)
            {
                checker.CheckTypeNames();
                foreach (var result in compilation.TypeCheckResults)
                    checker.CheckBody(result);
                checker.CheckImplementations();
                checker.CheckDuplicates();
            }
            return new ModuleCheckResult(
                checker._findings.OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Line)
                    .ThenBy(f => f.Code, StringComparer.Ordinal).ThenBy(f => f.Message, StringComparer.Ordinal).ToList(),
                checker._exempt, checker._unsettled);
        }

        private void CheckTypeNames()
        {
            foreach (var reference in _compilation.SymbolFactory.TypeReferences)
                if (reference.Node?.GetRange() is { } range)
                    CheckUse(PlaceOf(range.FilePath), reference.Type.Def, null, () => reference.Node);
        }

        private void CheckBody(TypeCheckResult result)
        {
            var from = PlaceOf(result.Function.OwnerType);
            if (from.Module == null)
                return;

            foreach (var expression in result.System.ExprTypes.Keys)
            {
                if (expression is FunctionGroupRefSymbol { Def.Functions: { } named } value)
                {
                    // A function passed by name became a lambda, so what is left here is a constant or stayed unresolved.
                    if (named.Count == 1)
                        CheckUse(from, named[0].OwnerType, named[0], () => _compilation.GetAstNode(value));
                    else if (named.Any(f => IsUnlisted(from, f)))
                        _unsettled++;
                }
                else if (expression is MatchExpression { SumType: { } sum } match)
                    CheckUse(from, sum, null, () => NodeOf(match, result));
                else if (expression is FunctionCall { Function: FunctionGroupRefSymbol group } call)
                {
                    AstNode Where() => NodeOf(call, result);

                    // `Axis.X`: a type named as the receiver is no type reference of the symbol factory.
                    foreach (var argument in call.Args)
                        if (((argument as TypeRefSymbol)?.Def ?? (argument as TypeExpression)?.Def) is { } type)
                            CheckUse(from, type, null, Where);

                    if (result.ResolvedCalls.TryGetValue(call, out var chosen))
                    {
                        CheckUse(from, chosen.Callee.OwnerType, chosen.Callee, Where);
                        for (var i = 0; i < chosen.ArgKinds.Count; i++)
                            if (chosen.ArgKinds[i] == ArgMatchKind.Conversion)
                            {
                                // `Sum.Case(x)` names its type as a first argument, which the chosen function does not take.
                                var argument = chosen.Call.Args[^(chosen.ArgKinds.Count - i)];
                                CheckConversion(from, result.Solver, result.TypeOf(argument), chosen.ParameterTypes[i], () => NodeOf(argument, result, call));
                            }
                    }
                    else if (SumCaseAccess.Resolve(call, group.Name) == null)
                    {
                        var stored = group.Def.Functions.Where(f => MayGiveCalledFunction(f, call, result)).ToList();
                        if (stored.Count == 1)
                            CheckUse(from, stored[0].OwnerType, stored[0], Where);
                        else if (stored.Concat(group.Def.Functions.Where(f => f.NumParameters == call.Args.Count)).Any(f => IsUnlisted(from, f)))
                            _unsettled++;
                    }
                }
            }

            foreach (var coercion in result.System.Coercions)
                if (coercion.Origin is Expression value)
                    CheckConversion(from, result.Solver, result.TypeOf(value), coercion.To, () => NodeOf(value, result));
        }

        // `h.Eval(3)`, where Eval gives a function that is then called with 3: the checker accepts it and records no choice.
        private static bool MayGiveCalledFunction(FunctionDef f, FunctionCall call, TypeCheckResult result)
        {
            var applied = call.Args.Count - f.NumParameters;
            if (f.NumParameters == 0 || applied <= 0 || f.ReturnType == null || f.Parameters[0].Type is not { } parameter)
                return false;
            var given = result.TypeOf(call.Args[0]);
            if (parameter.Def.IsConcrete() && given != null && !given.Def.Equals(parameter.Def))
                return false;
            var stored = f.FunctionType == FunctionType.Field && given != null ? Solver.Instantiate(f.ReturnType, given) : f.ReturnType;
            return stored.Def.Name == $"Function{applied}";
        }

        // Follows the solver, which converts a tuple to a type by converting each element to the type of its field.
        private void CheckConversion(Place from, Solver solver, TypeExpression given, TypeExpression to, Func<AstNode> where)
        {
            (given, to) = (solver.Zonk(given), solver.Zonk(to));
            if (given?.Def == null || to?.Def == null)
                return;
            var isSameType = given.Def.Equals(to.Def);
            if (!isSameType && solver.FindConversion(given, to) is ReifiedFunction conversion)
                CheckUse(from, conversion.OwnerType, conversion.Original, where);
            else if (to.Def.IsConcrete() && SealedConstruction.IsTuple(solver, given) && to.Def.Fields.Count == given.TypeArgs.Count)
            {
                if (!isSameType)
                    CheckUse(from, to.Def, null, where);
                for (var i = 0; i < given.TypeArgs.Count; i++)
                    CheckConversion(from, solver, given.TypeArgs[i], Solver.Instantiate(to.Def.Fields[i].Type, to), where);
            }
        }

        /// <summary>Records a use of a type, or of a function that <paramref name="owner"/> declares.</summary>
        private void CheckUse(Place from, TypeDef owner, FunctionDef function, Func<AstNode> where)
        {
            var to = PlaceOf(owner);
            if (from.Module == null || to.Module == null)
                return;

            if (to.InLaws && !from.InLaws)
                Report(ModuleCodes.LawFileUse, where(),
                    $"{Describe(owner, function)} is declared in a law file of {to.Module.Name}, and this file of {from.Module.Name} is not a law file");

            if (from.Module.MayUse(to.Module.Name, from.InLaws))
                return;
            if (function != null && _fulfilment.Of(function).Count > 0)
            {
                _exempt++;
                return;
            }
            Report(ModuleCodes.UnlistedUse, where(),
                $"{from.Module.Name} does not list {to.Module.Name}, which declares {Describe(owner, function)}{Reason(from.Module, to.Module)}");
        }

        private string Reason(ModuleDeclaration from, ModuleDeclaration to)
            => from.LawsUse.Contains(to.Name) ? "; only its laws may use it"
                : _modules.Path(from.Name, to.Name) is { } path ? $"; it is reached only through {string.Join(", ", path.Skip(1).SkipLast(1))}"
                : "";

        private bool IsUnlisted(Place from, FunctionDef f)
            => PlaceOf(f.OwnerType).Module is { } to && !from.Module.MayUse(to.Name, from.InLaws) && _fulfilment.Of(f).Count == 0;

        private void CheckImplementations()
        {
            foreach (var f in LibraryFunctions())
            {
                var place = PlaceOf(f.OwnerType);
                if (place.Module == null)
                    continue;
                foreach (var ofType in _fulfilment.Of(f).GroupBy(i => i.Type))
                {
                    var type = PlaceOf(ofType.Key).Module;
                    var interfaces = ofType.Select(i => (i.Interface, PlaceOf(i.Interface).Module)).ToList();
                    if (type == null || type.Name == place.Module.Name
                        || interfaces.Any(i => i.Module == null || i.Module.Name == place.Module.Name))
                        continue;
                    var (asked, askedIn) = interfaces[0];
                    Report(ModuleCodes.OrphanImplementation, NodeOf(f),
                        $"{Describe(f.OwnerType, f)} implements {asked.Name} of {askedIn.Name} for {ofType.Key.Name} of {type.Name}, "
                        + $"but is declared in {place.Module.Name}; it belongs in one of those two modules");
                }
            }
        }

        // Fields count, because reading a field and calling a function of the same name are written alike.
        private void CheckDuplicates()
        {
            var same = LibraryFunctions()
                .Concat(_compilation.TypeDefinitions.SelectMany(t => t.Fields).Select(f => f.Function))
                .Select(f => (Function: f, PlaceOf(f.OwnerType).Module))
                .Where(f => f.Module != null)
                .GroupBy(f => Signature(f.Function));
            foreach (var group in same)
            {
                var first = group.First();
                foreach (var (function, module) in group.Where(f => f.Module.Name != first.Module.Name))
                    Report(ModuleCodes.DuplicateSignature, NodeOf(function),
                        $"{module.Name} declares {group.Key}, which {first.Module.Name} also declares, in {first.Function.OwnerType.Name}");
            }
        }

        private IEnumerable<FunctionDef> LibraryFunctions()
            => _compilation.LibraryDefinitionsByName.Values.SelectMany(l => l.Methods).Select(m => m.Function);

        /// <summary>The name and parameter types, with type variables and parameters numbered by first appearance, since
        /// their names do not tell two functions apart.</summary>
        private static string Signature(FunctionDef f)
        {
            var variables = new List<string>();
            string Text(TypeExpression t)
            {
                if (t.IsTypeVariable || t.IsTypeParameter)
                {
                    if (!variables.Contains(t.Name))
                        variables.Add(t.Name);
                    return $"${variables.IndexOf(t.Name) + 1}";
                }
                return t.TypeArgs.Count == 0 ? t.Name : $"{t.Name}<{string.Join(", ", t.TypeArgs.Select(Text))}>";
            }
            return $"{f.Name}({string.Join(", ", f.Parameters.Select(p => Text(p.Type)))})";
        }

        private static string Describe(TypeDef owner, FunctionDef f)
            => f == null || f.FunctionType == FunctionType.Constructor ? $"type {owner.Name}"
                : f.FunctionType == FunctionType.Field ? $"field {owner.Name}.{f.Name}"
                : $"function {owner.Name}.{Signature(f)}";

        private Place PlaceOf(TypeDef type)
        {
            if (type == null)
                return default;
            if (!_places.TryGetValue(type, out var place))
                _places.Add(type, place = PlaceOf(_compilation.GetAstNode(type)?.GetRange()?.FilePath));
            return place;
        }

        private Place PlaceOf(string file)
            => new(_modules.ModuleOf(file), file?.EndsWith(LawFileSuffix, StringComparison.OrdinalIgnoreCase) == true);

        // The syntax of a method is recorded for its definition, not for the function made from it.
        private static Symbol MethodOf(FunctionDef f)
            => (Symbol)f.OwnerType.Members.FirstOrDefault(m => m.Function == f) ?? f.OwnerType;

        private AstNode NodeOf(FunctionDef f)
            => _compilation.GetAstNode(MethodOf(f));

        // The checker works on a rebuilt body, in which a call or a conditional has lost its syntax but the names in it have
        // not. A literal has no position at all, so the expression around it stands in.
        private AstNode NodeOf(Expression e, TypeCheckResult result, Expression around = null)
            => Located(e) ?? (around == null ? null : Located(around)) ?? NodeOf(result.Function);

        private AstNode Located(Expression e)
            => (e is FunctionCall { Function: FunctionGroupRefSymbol group } ? _compilation.GetAstNode(group) : null) is { } name && name.GetRange() != null ? name
                : _compilation.GetAstNode(e) is { } node && node.GetRange() != null ? node
                : PartsOf(e).Select(Located).FirstOrDefault(n => n != null);

        // Equal types share one recorded position, so a type inside an expression does not say where the expression is.
        private static IEnumerable<Expression> PartsOf(Expression e)
            => (e is ArrayLiteral array ? array.Expressions // it does not list them as its children
                    : e is Lambda { Function.Body: Expression body } ? new[] { body }
                    : e.GetChildSymbols().OfType<Expression>())
                .Where(c => c is not (null or TypeExpression));

        private void Report(string code, AstNode node, string message)
        {
            var range = node?.GetRange();
            _findings.Add(new ModuleFinding(code, range?.FilePath.ToString() ?? "", range == null ? 0 : range.BeginLineIndex + 1, message));
        }
    }
}
