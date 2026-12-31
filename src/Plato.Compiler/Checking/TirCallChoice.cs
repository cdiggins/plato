// Chooses the callee of a typed call again when the types of its arguments have become concrete.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.Compiler.Checking
{
    public static class TirCallChoice
    {
        /// <summary>The call with the function it runs for arguments of these types: the call itself if that is its callee, and
        /// null if the types do not decide yet (<see cref="OverloadChoice.TryCloser"/>).</summary>
        public static TirCall ChooseAgain(this OverloadChoice overloads, TirCall call, IReadOnlyList<TypeExpression> argumentTypes)
        {
            if (overloads == null || call.Callee == null)
                return call;
            if (!overloads.TryCloser(call.Callee, argumentTypes, out var closer))
                return null;
            return closer == null ? call : call.WithCallee(closer, argumentTypes);
        }

        /// <summary>Whether the function chosen for a call gives another type than the body around the call was checked for. The
        /// interpreter goes on with that value; compiled code would convert it, so it must refuse the call.</summary>
        public static bool ChangesType(TirCall call, TirCall chosen, IReadOnlyList<TypeExpression> argumentTypes, TypeExpression expected)
            => chosen.Callee != call.Callee && !OverloadChoice.MayStandFor(ResultType(chosen.Callee, argumentTypes), expected);

        /// <summary>The type of what a function returns for arguments of these types. A variable that they do not decide, and an
        /// interface, stay as they are.</summary>
        public static TypeExpression ResultType(FunctionDef f, IReadOnlyList<TypeExpression> argumentTypes)
        {
            // As in an instance, the interface of the first parameter stands for the type of the first argument in the result.
            var returns = f.ReturnType;
            return returns != null && returns.Def.IsInterface() && returns.Equals(f.Parameters[0].Type) ? argumentTypes[0]
                : Substitution(f, argumentTypes).Apply(returns);
        }

        private static TypeSubstitution Substitution(FunctionDef f, IReadOnlyList<TypeExpression> argumentTypes)
            => TypeSubstitution.FromSignature(f.Parameters.Select(p => p.Type).ToList(), null, argumentTypes, null).WithSelf(argumentTypes.FirstOrDefault());

        /// <summary>What is known of the type of an argument: of a value passed as an interface, its own type.</summary>
        public static TypeExpression KnownType(TirNode argument)
            => argument is TirCoerce { ToType: { } to } coerce && to.Def.IsInterface() ? KnownType(coerce.Inner) : argument?.Type;

        private static TirCall WithCallee(this TirCall call, OverloadMatch match, IReadOnlyList<TypeExpression> argumentTypes)
        {
            var parameters = Substitution(match.Function, argumentTypes).ApplyAll(match.Function.Parameters.Select(p => p.Type).ToList());
            var result = ResultType(match.Function, argumentTypes);
            var known = OverloadChoice.IsSettled(result);
            var args = call.Args.Select((a, i) => match.Converts(i) ? new TirCoerce(a, argumentTypes[i], parameters[i], null, a.Origin) : a).ToList();
            return new TirCall(match.Function, call.EmissionKind, parameters, known ? result : call.ReturnType, args, known ? result : call.Type, call.Origin, call.Name);
        }
    }
}
