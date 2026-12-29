// Recognizes, in the typed intermediate representation, the building and testing of a case that carries no data.
using System.Linq;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Compiler.Checking
{
    /// <summary>
    /// The two calls that a writer renders by a case number when it represents a
    /// <see cref="TypeDef.IsEnum"/> type as an integer: <c>Look.Gold</c>, and the test that
    /// <c>match</c> becomes.
    /// </summary>
    public static class TirEnumCases
    {
        /// <summary>The case that a call builds, or null when it does something else.</summary>
        public static SumCaseDef Built(TirCall call, out TypeDef type)
        {
            type = call.Args.Count switch
            {
                0 when call.Callee?.FunctionType == FunctionType.SumFactory => call.Callee.OwnerType,
                1 when call.Callee == null && call.EmissionKind == EmissionKind.StaticMethod => (call.Args[0] as TirTypeRef)?.TypeDef,
                _ => null,
            };
            return type?.IsEnum == true ? type.Cases.FirstOrDefault(c => c.Name == call.Name) : null;
        }

        /// <summary>
        /// The case that a call written by <c>match</c> tests its only argument for, or null. A library
        /// may define a function with the same name, so the name alone does not decide.
        /// </summary>
        public static SumCaseDef Tested(TirCall call)
            => call.Callee == null && call.Origin is MatchExpression { SumType: { IsEnum: true } sum }
                ? sum.Cases.FirstOrDefault(c => c.PredicateName == call.Name)
                : null;
    }
}
