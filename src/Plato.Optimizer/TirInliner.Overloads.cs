// Chooses the function that a call runs from the types its arguments have in the caller.
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.Optimizer;

public static partial class TirInliner
{
    /// <summary>The call with the function it runs, or null while the types of its arguments do not decide
    /// or decide for one that returns another type. Inlining gives a
    /// call other arguments than the checker saw, so this is asked before each expansion.</summary>
    private static TirCall ChooseAgain(TirCall call, TirFunction callerTir, ITirInlineHost host, string ownerTypeName)
    {
        if (!OverloadChoice.ChoosesAgain(call.Callee))
            return call;
        var types = call.Args.Select(a => KnownType(a, callerTir, host, ownerTypeName)).ToList();
        return host.Compilation.Overloads.ChooseAgain(call, types) is { } chosen && !TirCallChoice.ChangesType(call, chosen, types, call.Type) ? chosen : null;
    }

    /// <summary>The body to put in the place of a call, or null: that of the instance for the type of the receiver, if the
    /// arguments fit the instance. Otherwise the unspecialized body, whose calls are chosen again once the arguments are in
    /// it; only its parameters may then have a type that is not concrete.</summary>
    private static TirFunction BodyFor(TirCall call, string receiverTypeName, TirFunction callerTir, ITirInlineHost host, string ownerTypeName)
        => receiverTypeName == null || host.Compilation.GetTypeDef(receiverTypeName) is not { } receiver || !receiver.IsConcrete()
            || FitsInstance(call, receiverTypeName, callerTir, host, ownerTypeName)
            ? host.TryGetGroundTirByTypeName(call.Callee, receiverTypeName)
            : host.TryGetStaticTir(call.Callee) is { Body: not null } general
                && general.AllNodes.All(n => IsParameter(n) || OverloadChoice.IsSettled(n.Type)) ? general : null;

    private static bool IsParameter(TirNode n)
        => n is TirParameter || n is TirCoerce c && IsParameter(c.Inner);

    /// <summary>Whether the arguments have the types that the instance of the callee for this receiver was made for. The
    /// instance is found by the type of the receiver alone, and takes that type for each parameter that is declared as the
    /// first one is: the body for <c>Same(x: IShape, y: IShape)</c> on Circle has chosen its overloads for two circles.</summary>
    private static bool FitsInstance(TirCall call, string receiverTypeName, TirFunction callerTir, ITirInlineHost host, string ownerTypeName)
    {
        var first = call.Callee.Parameters[0].Type;
        return !(first?.Def?.IsInterface() ?? false) || call.Callee.Parameters.Zip(call.Args).Skip(1).All(x
            => !x.First.Type.Equals(first) || KnownType(x.Second, callerTir, host, ownerTypeName)?.Name == receiverTypeName);
    }

    // The name that TrustedTypeName gives decides, unless only the node knows a concrete type.
    private static TypeExpression KnownType(TirNode argument, TirFunction callerTir, ITirInlineHost host, string ownerTypeName)
    {
        var own = TirCallChoice.KnownType(argument);
        var name = TrustedTypeName(callerTir, argument, host, ownerTypeName);
        return own?.Name == name || host.Compilation.GetTypeDef(name) is not { } trusted || !trusted.IsConcrete() ? own : trusted.ToTypeExpression();
    }
}
