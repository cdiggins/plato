// Checks that a sum's case is built by its qualified constructor, never by the bare case name.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Compiler.Checking
{
    /// <summary>
    /// Refuses a case constructor written without its sum: <c>QuadShape(q)</c> for
    /// <c>ElementShape.QuadShape(q)</c>, and <c>Dot</c> for <c>Shape.Dot</c>. The language has only the qualified form
    /// (docs/SEMANTICS.md, §2). Name resolution finds the bare name, because each case has a compiler-made function,
    /// but no writer emits it.
    ///
    /// It runs per function, after the solver, so a bare name that means a library function is not refused.
    ///
    /// Diagnostics:
    ///   CHK312 a case is constructed without naming its sum type
    /// </summary>
    public static class CaseConstruction
    {
        public const string Code = "CHK312";

        /// <summary>The bare case constructions in one checked function.</summary>
        public static IEnumerable<CheckDiagnostic> Check(ConstraintSystem system, Solver solver)
        {
            foreach (var rc in solver.ResolvedCalls.Values)
                if (rc.Callee.FunctionType == FunctionType.SumFactory && SumCaseAccess.ResolvePayload(rc.Call, rc.Callee.Name) == null)
                    yield return Error(rc.Callee, rc.Call);

            // A case without fields is no call when it is written alone, so nothing was resolved: its type tells which it is.
            foreach (var kv in system.ExprTypes)
                if (kv.Key is FunctionGroupRefSymbol g && CaseMeant(g, solver.Zonk(kv.Value)?.Def) is FunctionDef factory)
                    yield return Error(factory, g);
        }

        /// <summary>The case that a name written alone stands for, or null: the one of the sum the name has as its type, unless
        /// a function without parameters gives that type too, and any one when the name is nothing but cases.</summary>
        private static FunctionDef CaseMeant(FunctionGroupRefSymbol g, TypeDef type)
        {
            var functions = g.Def?.Functions ?? Enumerable.Empty<FunctionDef>();
            var constants = functions.Where(f => f.NumParameters == 0).ToList();
            var cases = constants.Where(f => f.FunctionType == FunctionType.SumFactory).ToList();
            if (constants.Any(f => f.FunctionType != FunctionType.SumFactory && f.ReturnType?.Def == type))
                return null;
            return cases.FirstOrDefault(f => f.OwnerType == type)
                ?? (functions.All(f => f.FunctionType == FunctionType.SumFactory) ? cases.FirstOrDefault() : null);
        }

        private static CheckDiagnostic Error(FunctionDef factory, Symbol origin)
        {
            var qualified = $"{factory.OwnerType.Name}.{factory.Name}";
            if (factory.NumParameters > 0)
                qualified += $"({string.Join(", ", factory.Parameters.Select(p => p.Name))})";
            return new CheckDiagnostic(DiagnosticSeverity.Error, Code,
                $"'{factory.Name}' is a case of '{factory.OwnerType.Name}' and is constructed as {qualified}", origin);
        }
    }
}
