// Chooses the function that a call runs once the types of its arguments are known.
using System;
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.Compiler.Checking
{
    /// <summary>A function that fits a list of arguments, and how well each argument fits (see <see cref="OverloadChoice.MatchCost"/>).</summary>
    public sealed record OverloadMatch(FunctionDef Function, IReadOnlyList<int> Costs)
    {
        public int Cost { get; } = Costs.Sum();

        /// <summary>Whether this argument must be converted to the type of the parameter.</summary>
        public bool Converts(int argument) => Costs[argument] == OverloadChoice.ConversionCost;
    }

    /// <summary>
    /// The rule by which a call finds its function when the types of the arguments are known. The checker chooses inside a
    /// generic body, where an argument is only an <c>IShape</c>; a function for a <c>Circle</c> may fit the call better once the
    /// argument is one. The interpreter asks for the types of the values, the monomorphizer and the inliner for the types
    /// that specialization or inlining made concrete, so that they agree. Safe for several threads.
    /// </summary>
    public sealed class OverloadChoice
    {
        internal const int ConversionCost = 3;

        private readonly ILookup<string, FunctionDef> _byName;

        /// <param name="functions">All functions of the program. Their order decides between equal matches.</param>
        public OverloadChoice(IEnumerable<FunctionDef> functions)
            => _byName = functions.ToLookup(f => f.Name, StringComparer.Ordinal);

        // --- choosing ------------------------------------------------------------

        /// <summary>The function of this name that fits best, by the sum of its costs, or null. Between equal sums an
        /// implementation goes before an interface declaration, then a function with a body before one without, then the
        /// first declared.</summary>
        /// <param name="admits">Leaves out the functions it refuses.</param>
        public OverloadMatch Best(string name, IReadOnlyList<TypeExpression> arguments, bool allowInterfaceDeclarations, Func<FunctionDef, bool> admits = null)
        {
            OverloadMatch best = null;
            foreach (var f in _byName[name])
                if ((admits == null || admits(f)) && (allowInterfaceDeclarations || f.FunctionType != FunctionType.Interface) && Match(f, arguments) is { } match
                    && (best == null || match.Cost < best.Cost || match.Cost == best.Cost && Rank(f) < Rank(best.Function)))
                    best = match;
            return best;
        }

        private static int Rank(FunctionDef f)
            => f.FunctionType == FunctionType.Interface ? 2 : f.Body == null && f.FunctionType == FunctionType.Library ? 1 : 0;

        /// <summary>The function that a call of <paramref name="callee"/> runs instead of it for arguments of these types, or
        /// null if it runs the callee. Only a library function with an abstract parameter is chosen again: any other fits
        /// exactly already. A function must fit strictly better to replace a callee that fits.</summary>
        public OverloadMatch Closer(FunctionDef callee, IReadOnlyList<TypeExpression> arguments)
            => Closer(callee, arguments, null);

        /// <summary>As <see cref="Closer(FunctionDef, IReadOnlyList{TypeExpression})"/>, but where an argument is open, only a
        /// function that declares the same as the callee there, up to the names of variables: it is closer for every type the open arguments can have.
        /// Another may be closer still for some of them.</summary>
        public OverloadMatch CloserForAll(FunctionDef callee, IReadOnlyList<TypeExpression> arguments)
            => Closer(callee, arguments, f => f.Parameters.Count == arguments.Count && Enumerable.Range(0, arguments.Count).All(i =>
                IsSettled(arguments[i]) || DeclaresAs(f, callee, i)));

        // A variable that ties the parameter to another one must tie the callee's too.
        private static bool DeclaresAs(FunctionDef f, FunctionDef callee, int i)
        {
            var names = new Dictionary<string, string>();
            return IsRenamed(f.Parameters[i].Type, callee.Parameters[i].Type, names) && names.All(n =>
                Enumerable.Range(0, f.Parameters.Count).All(j => j == i || !Mentions(f.Parameters[j].Type, n.Key) || Mentions(callee.Parameters[j].Type, n.Value)));
        }

        private static bool IsRenamed(TypeExpression a, TypeExpression b, Dictionary<string, string> names)
            => a.IsTypeVariable && b.IsTypeVariable ? names.TryAdd(a.Name, b.Name) || names[a.Name] == b.Name
                : a.Def.Name == b.Def.Name && a.TypeArgs.Count == b.TypeArgs.Count && a.TypeArgs.Zip(b.TypeArgs, (x, y) => IsRenamed(x, y, names)).All(same => same);

        private OverloadMatch Closer(FunctionDef callee, IReadOnlyList<TypeExpression> arguments, Func<FunctionDef, bool> admits)
            => ChoosesAgain(callee) && Best(callee.Name, arguments, false, admits) is { } best && best.Function != callee
                && (Match(callee, arguments) is not { } own || best.Cost < own.Cost) ? best : null;

        /// <summary>Whether the arguments can decide for another function than <paramref name="callee"/> at all.</summary>
        public static bool ChoosesAgain(FunctionDef callee)
            => callee.FunctionType == FunctionType.Library && callee.Parameters.Any(p => IsAbstract(p.Type));

        /// <summary>As <see cref="Closer"/>, for types that a compiler knows. An argument may still be a variable or an interface;
        /// if its concrete type could decide for another function, the answer is false, and nothing may be put in the
        /// place of the call yet.</summary>
        public bool TryCloser(FunctionDef callee, IReadOnlyList<TypeExpression> arguments, out OverloadMatch closer)
        {
            closer = null;
            if (!ChoosesAgain(callee))
                return true;
            if (!arguments.All(IsSettled))
                return !MayHaveCloser(callee, arguments);
            closer = Closer(callee, arguments);
            return true;
        }

        private bool MayHaveCloser(FunctionDef callee, IReadOnlyList<TypeExpression> arguments)
        {
            var own = SurelyFits(callee, arguments) ? MostCost(callee, Match(callee, arguments)) : int.MaxValue;
            return _byName[callee.Name].Any(f => f != callee && f.FunctionType != FunctionType.Interface && f.Parameters.Count == arguments.Count
                && f.Parameters.Sum(p => LeastCost(p.Type)) < own
                && f.Parameters.Zip(arguments, (p, a) => IsAbstract(a) || MatchCost(p.Type, a) != null).All(fits => fits));
        }

        // Whatever an open argument turns out to be, it fits a variable that no other parameter mentions, or an interface
        // that its own type is or inherits; but an Array<RedInk> is no Array<IInk>.
        private bool SurelyFits(FunctionDef f, IReadOnlyList<TypeExpression> arguments)
            => Match(f, arguments) != null && Enumerable.Range(0, arguments.Count).All(i => IsSettled(arguments[i])
                || TakesAll(f.Parameters[i].Type, arguments[i]) && !f.Parameters.Where((_, j) => j != i).Any(q => SharesVariable(q.Type, f.Parameters[i].Type)));

        private static bool TakesAll(TypeExpression parameter, TypeExpression open)
            => parameter.TypeArgs.All(p => p.IsTypeVariable) || parameter.Def.Name == open.Def.Name && SameArguments(parameter, open);

        private static bool SameArguments(TypeExpression parameter, TypeExpression open)
            => parameter.TypeArgs.Count == open.TypeArgs.Count && parameter.TypeArgs.Zip(open.TypeArgs, (p, a) => p.IsTypeVariable || IsSettled(a)
                || !IsAbstract(a) && a.TypeArgs.Count > 0 && SameArguments(p, a)).All(same => same);

        private static bool SharesVariable(TypeExpression a, TypeExpression b)
            => b != null && (b.IsTypeVariable && Mentions(a, b.Name) || b.TypeArgs.Any(t => SharesVariable(a, t)));

        /// <summary>Whether a type is known in full: it is concrete, and so are its type arguments.</summary>
        public static bool IsSettled(TypeExpression t)
            => !IsAbstract(t) && t.TypeArgs.All(IsSettled);

        private static int LeastCost(TypeExpression parameter)
            => !IsAbstract(parameter) ? 0 : parameter?.Def != null && parameter.Def.IsInterface() ? 2 : 1;

        // A variable that a parameter before bound costs as much as its binding, which can be a conversion.
        private static int MostCost(FunctionDef f, OverloadMatch match)
            => f.Parameters.Select((p, i) => (p.Type?.IsTypeVariable ?? false) && f.Parameters.Take(i).Any(q => Mentions(q.Type, p.Type.Name))
                ? ConversionCost : match.Costs[i]).Sum();

        private static bool Mentions(TypeExpression t, string variable)
            => t != null && (t.Name == variable || t.TypeArgs.Any(a => Mentions(a, variable)));

        // --- matching ------------------------------------------------------------

        /// <summary>How well arguments of these types fit the parameters of a function, or null if one does not.</summary>
        public OverloadMatch Match(FunctionDef f, IReadOnlyList<TypeExpression> arguments)
        {
            if (f.Parameters.Count != arguments.Count)
                return null;
            var bindings = new Dictionary<string, TypeExpression>();
            var costs = new int[arguments.Count];
            for (var i = 0; i < costs.Length; i++)
            {
                if (MatchCost(f.Parameters[i].Type, arguments[i], bindings) is not { } cost)
                    return null;
                costs[i] = cost;
            }
            return new OverloadMatch(f, costs);
        }

        /// <summary>How well the type of an argument fits a declared parameter type, by the checker's
        /// tiers: 0 exact, 1 generic, 2 interface, 3 conversion; null when it does not fit.</summary>
        public int? MatchCost(TypeExpression param, TypeExpression arg)
            => MatchCost(param, arg, new Dictionary<string, TypeExpression>());

        /// <summary>As <see cref="MatchCost(TypeExpression, TypeExpression)"/>, with the type variables
        /// one parameter list shares: the first argument that mentions a variable (directly, or through
        /// the type arguments of the interface instance it implements) binds it, and a later argument
        /// must fit the binding. <c>Subtract(x: IDifference&lt;$D&gt;, delta: $D)</c> on two Point2D
        /// values does not fit, because Point2D binds $D to Vector2D.</summary>
        private int? MatchCost(TypeExpression param, TypeExpression arg, Dictionary<string, TypeExpression> bindings)
        {
            if (param?.Def == null)
                return 1;
            if (param.IsTypeVariable || param.IsTypeParameter)
            {
                if (bindings.TryGetValue(param.Name, out var bound) && IsBindable(bound))
                {
                    if (bound.Def.Name == arg?.Def?.Name)
                        return MayBeSame(bound, arg) ? 1 : null;
                    var inner = MatchCost(bound, arg);
                    return inner == null ? null : Math.Max(1, inner.Value);
                }
                if (IsBindable(arg))
                    bindings[param.Name] = arg;
                return 1;
            }
            if (param.Name == "Self" || param.Name == "Any")
                return 1;
            if (arg?.Def == null)
                return null;
            if (param.Def.IsInterface())
                return Implements(arg, param, bindings) ? 2 : null;
            if (arg.Def.Name == param.Def.Name)
                return Unify(param, arg, bindings) ? 0 : null;
            if (arg.Def.Name == "Integer" && param.Def.Name == "Number")
                return ConversionCost;
            if (HasConversion(arg, param))
                return ConversionCost;
            return null;
        }

        /// <summary>A type that can stand as a binding: concrete, not a variable, parameter or Any.</summary>
        private static bool IsBindable(TypeExpression t)
            => t?.Def != null && !t.IsTypeVariable && !t.IsTypeParameter && t.Name != "Self" && t.Name != "Any";

        /// <summary>Matches the type arguments of a parameter's type against those of a value's, binding the
        /// type variables the parameter mentions; false when they differ. As for the checker, a
        /// <c>Pair&lt;Integer&gt;</c> is no <c>Pair&lt;Number&gt;</c> (compiler-676). What a value does not know about
        /// its own type (a variable, Any), or knows only as an interface, matches.</summary>
        private static bool Unify(TypeExpression param, TypeExpression arg, Dictionary<string, TypeExpression> bindings)
        {
            var n = Math.Min(param.TypeArgs.Count, arg.TypeArgs.Count);
            for (var i = 0; i < n; i++)
            {
                var p = param.TypeArgs[i];
                var a = arg.TypeArgs[i];
                if (p?.Def == null || p.Name == "Self" || p.Name == "Any" || !IsBindable(a))
                    continue;
                if (p.IsTypeVariable || p.IsTypeParameter)
                {
                    if (!bindings.TryGetValue(p.Name, out var bound))
                        bindings[p.Name] = a;
                    else if (!MayBeSame(bound, a))
                        return false;
                }
                else if (p.Def.Name == a.Def.Name ? !Unify(p, a, bindings) : !a.Def.IsInterface())
                    return false;
            }
            return true;
        }

        /// <summary>Whether a result of one type can be a value of the other without a conversion. An interface stands for a
        /// type that implements it, a variable for any.</summary>
        public static bool MayStandFor(TypeExpression result, TypeExpression expected)
            => result?.Def == null || expected?.Def == null
                || MayBeSame(result, expected) && (!result.Def.IsInterface() || IsAbstract(expected) || ConceptClosure.FindInstance(expected, result.Def.Name) != null);

        /// <summary>Whether two types can be one type. A variable in either is unknown: it belongs to the
        /// body that made a value or to a declaration, not to the parameter list being matched, and is never
        /// looked up in the bindings.</summary>
        public static bool MayBeSame(TypeExpression a, TypeExpression b)
        {
            if (IsAbstract(a) || IsAbstract(b))
                return true;
            if (a.Def.Name != b.Def.Name)
                return false;
            for (var i = 0; i < Math.Min(a.TypeArgs.Count, b.TypeArgs.Count); i++)
                if (!MayBeSame(a.TypeArgs[i], b.TypeArgs[i]))
                    return false;
            return true;
        }

        /// <summary>Whether a type is, or implements, an instance of an interface that matches the
        /// parameter's. A type may implement two instances of one interface, so each is tried; only the
        /// one that matches binds variables.</summary>
        private static bool Implements(TypeExpression arg, TypeExpression param, Dictionary<string, TypeExpression> bindings)
        {
            foreach (var instance in ConceptClosure.InstancesOf(arg).Prepend(arg))
            {
                if (instance?.Def?.Name != param.Def.Name)
                    continue;
                var tried = new Dictionary<string, TypeExpression>(bindings);
                if (!Unify(param, instance, tried))
                    continue;
                foreach (var (name, type) in tried)
                    bindings[name] = type;
                return true;
            }
            return false;
        }

        /// <summary>Whether a function is a user conversion to a type: it has one parameter, and the type is both its name
        /// and what it returns. A function that only shares a type's name, such as <c>Sign(x: Number): Integer</c>
        /// beside the type <c>Sign</c>, converts nothing (compiler-712).</summary>
        public static bool IsConversionTo(FunctionDef f, TypeDef to)
            => f.Parameters.Count == 1 && f.FunctionType != FunctionType.Constructor
               && f.Name == to.Name && f.ReturnType?.Def?.Name == to.Name;

        /// <summary>A user conversion that takes the source type (<see cref="IsConversionTo"/>) or the compiler's
        /// single-field cast exists from one type to another.</summary>
        private bool HasConversion(TypeExpression from, TypeExpression to)
        {
            foreach (var f in _byName[to.Def.Name])
                if (IsConversionTo(f, to.Def) && f.Parameters[0].Type?.Def?.Name == from.Def.Name)
                    return true;
            return from.Def.IsConcrete() && from.Def.Fields.Count == 1
                   && from.Def.Fields[0].Type?.Def?.Name == to.Def.Name;
        }

        /// <summary>Whether a type says too little to choose by: it is a variable, an interface, or unknown.</summary>
        private static bool IsAbstract(TypeExpression t)
            => t?.Def == null || t.IsTypeVariable || t.IsTypeParameter || t.Name == "Self" || t.Name == "Any" || t.Def.IsInterface();
    }
}
