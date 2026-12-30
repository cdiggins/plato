// Reports calls whose named arguments fit no function, or could mean two things.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.Compiler.Checking
{
    /// <summary>
    /// Diagnostics:
    ///   CHK207 no function of that name has a parameter with this name
    ///   CHK208 a parameter is given twice, by position and by name or by name twice
    ///   CHK209 an argument by position follows a named one (<see cref="ConstraintGenerator"/>)
    ///   CHK210 a parameter is given no argument
    ///   CHK211 the call means several functions, which put the names in different places or cannot be told apart yet
    ///   CHK214 a more specific function, which can take over the call, has one of the names in another place or not at all
    /// </summary>
    public partial class Solver
    {
        /// <summary>Reports a call with named arguments that no candidate accepts.</summary>
        private void ReportNamedMismatch(OverloadConstraint oc, IReadOnlyList<TypeExpression> args)
        {
            var fits = oc.Candidates.Select(f => (Function: f, Order: ArgumentOrder.Of(ArgumentOrder.NamesOf(f), oc.ArgNames))).ToList();
            if (fits.Any(f => f.Order.Fits) || fits.Count == 0)
            {
                var given = args.Select((a, i) => oc.ArgNames[i] == null ? $"{a}" : $"{oc.ArgNames[i]}: {a}");
                Report(DiagnosticSeverity.Error, "CHK201",
                    $"No overload of '{oc.Name}' matches argument types ({string.Join(", ", given)})", oc.Origin);
                return;
            }

            // The functions that know every name say more about the mistake than those that do not, and one whose
            // parameters the compiler made up says nothing.
            var (closest, order) = fits[0];
            var least = int.MaxValue;
            foreach (var (function, fit) in fits)
            {
                var distance = System.Math.Abs(function.NumParameters - args.Count)
                    + (fit.UnknownName != null ? 10000 : 0)
                    + (ArgumentOrder.NamesOf(function).Any(n => n != null) ? 0 : 1000);
                if (distance < least)
                    (closest, order, least) = (function, fit, distance);
            }
            ReportMisfit(oc.Name, order, ArgumentOrder.NamesOf(closest), Diagnostics, oc.Origin);
        }

        /// <summary>Reports why arguments do not fit a list of parameters.</summary>
        internal static void ReportMisfit(string name, ArgumentOrder order, IReadOnlyList<string> parameters,
            List<CheckDiagnostic> diagnostics, Symbol origin)
        {
            var (code, message) =
                order.UnknownName != null ? ("CHK207", $"'{name}' has no parameter '{order.UnknownName}' to name; "
                    + (parameters.Any(p => p != null) ? $"it has {string.Join(", ", parameters.Where(p => p != null))}" : "its parameters have no names"))
                : order.RepeatedName != null ? ("CHK208", $"'{name}' is given '{order.RepeatedName}' twice")
                : order.MissingName != null ? ("CHK210", $"'{name}' needs '{order.MissingName}'")
                : ("CHK201", $"'{name}' takes {parameters.Count} arguments");
            diagnostics.Add(new CheckDiagnostic(DiagnosticSeverity.Error, code, message, origin));
        }

        /// <summary>
        /// Reports a named call to <paramref name="cand"/> that a more specific function could take over with one of the
        /// names in another place. The checker chooses by name, but the engines look again by type once the arguments are
        /// known, and by then the arguments are in the order of the function chosen here. So <c>s.Fit(low: 1.0, high: 2.0)</c>
        /// on an interface would give <c>Fit(c: Circle, high, low)</c> its arguments swapped.
        /// A function that fulfils an interface may call its parameters something else, so only a name that moved counts
        /// there; between library functions a name that the other does not have counts too.
        /// </summary>
        /// <param name="given">The type of each argument, in the order of the parameters, after any conversion.</param>
        private void ReportNamesThatCouldMove(OverloadConstraint oc, Candidate cand, IReadOnlyList<TypeExpression> given)
        {
            var f = cand.Function;
            if (f.FunctionType == FunctionType.Constructor)
                return; // a construction stays one
            var mayRename = f.OwnerType?.IsInterface() == true;
            foreach (var other in oc.Candidates.Where(o => !ReferenceEquals(o, f) && CouldTakeOver(o, f, given)))
            {
                var names = ArgumentOrder.NamesOf(other);
                for (var p = 0; p < given.Count; p++)
                {
                    var name = oc.ArgNames[cand.ArgumentAt(p)];
                    var elsewhere = name == null ? p : names.IndexOf(name);
                    if (elsewhere == p || elsewhere < 0 && mayRename)
                        continue;
                    Report(DiagnosticSeverity.Error, "CHK214",
                        $"'{name}' is parameter {p + 1} of {Signature(f)} but "
                        + (elsewhere < 0 ? "no parameter" : $"parameter {elsewhere + 1}")
                        + $" of {Signature(other)}, which can take over this call; give the arguments by position", oc.Origin);
                    return;
                }
            }
        }

        /// <summary>Whether <paramref name="other"/> could be the better choice than <paramref name="chosen"/> once the types
        /// of the arguments are known exactly: it accepts them, asks for a more specific type somewhere, and needs no more
        /// conversions than that is worth. A declaration of an interface never is: the function that fulfils it has its own
        /// entry.</summary>
        private bool CouldTakeOver(FunctionDef other, FunctionDef chosen, IReadOnlyList<TypeExpression> given)
            => other.NumParameters == given.Count && other.OwnerType?.IsInterface() != true
                && other.FunctionType != FunctionType.SumFactory
                && Enumerable.Range(0, given.Count).Any(i => IsNarrower(other.Parameters[i].Type, chosen.Parameters[i].Type))
                && Enumerable.Range(0, given.Count).All(i => CouldAccept(other.Parameters[i].Type, given[i]))
                && LeastCost(other, given) <= LeastCost(chosen, given);

        /// <summary>The cost of the arguments as <see cref="MatchArg"/> counts it, where a type not known yet turns out to be
        /// the one asked for.</summary>
        private static int LeastCost(FunctionDef f, IReadOnlyList<TypeExpression> given)
            => f.Parameters.Zip(given, (p, arg) => p.Type?.Def == null || arg?.Def == null ? ExactCost
                : StandsForAny(p.Type) ? GenericCost
                : p.Type.Def.IsInterface() ? ConceptCost
                : p.Type.Def.Name == arg.Def.Name || StandsForAny(arg) || arg.Def.IsInterface() ? ExactCost
                : ConversionCost).Sum();

        private static bool IsNarrower(TypeExpression a, TypeExpression b)
        {
            if (a?.Def == null || b?.Def == null || StandsForAny(a))
                return false;
            if (StandsForAny(b))
                return true;
            if (a.Def.Name == b.Def.Name)
                return a.TypeArgs.Count == b.TypeArgs.Count
                    && Enumerable.Range(0, a.TypeArgs.Count).Any(i => IsNarrower(a.TypeArgs[i], b.TypeArgs[i]));
            return b.Def.IsInterface() && ConceptClosure.FindInstance(a, b.Def.Name) != null;
        }

        /// <summary>Whether an argument of the type <paramref name="arg"/> could turn out to be one that
        /// <paramref name="parameter"/> takes, as itself or, unless it is a type argument, converted.</summary>
        private bool CouldAccept(TypeExpression parameter, TypeExpression arg, bool isTypeArgument = false)
        {
            if (parameter?.Def == null || arg?.Def == null || StandsForAny(parameter) || arg.Name == "Self")
                return true;
            if (IsHole(arg))
                return parameter.Def.IsInterface()
                    || BoundsOf(arg).All(b => ConceptClosure.FindInstance(parameter, b.Def.Name) != null);
            if (parameter.Def.Name == arg.Def.Name)
                return parameter.TypeArgs.Count != arg.TypeArgs.Count
                    || Enumerable.Range(0, arg.TypeArgs.Count).All(i => CouldAccept(parameter.TypeArgs[i], arg.TypeArgs[i], isTypeArgument: true));
            if (arg.Def.IsInterface()) // some type may implement both interfaces
                return parameter.Def.IsInterface() || ConceptClosure.FindInstance(parameter, arg.Def.Name) != null;
            return !isTypeArgument && (parameter.Def.IsInterface()
                ? ConceptClosure.FindInstance(arg, parameter.Def.Name) != null
                : HasConversion(arg, parameter));
        }

        /// <summary>A type variable or `Self`.</summary>
        private static bool StandsForAny(TypeExpression t) => IsHole(t) || t.Name == "Self";

        private static string Signature(FunctionDef f)
            => $"{f.Name}({string.Join(", ", f.Parameters.Select(p => $"{p.Name}: {p.Type}"))})";
    }
}
