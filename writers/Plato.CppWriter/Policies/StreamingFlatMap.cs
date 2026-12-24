// Writes a FlatMap that keeps or drops one element per input into one growing buffer (--cpp-stream-flatmap).
using System.Linq;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Optimizer;

namespace Ara3D.Geometry.CppWriter.Policies
{
    /// <summary>
    /// The callback chooses between a singleton and an empty array, in either order, or is itself such a
    /// FlatMap whose whole result it returns. The kept elements go to a <c>std::vector</c> in source order and are copied to the
    /// arena once, instead of one arena array per input. The predicate runs once per element either way.
    /// </summary>
    internal static class StreamingFlatMap
    {
        public static bool TryEmit(LoopEmission e)
        {
            if (!e.Writer.CpuOptions.StreamFlatMap || !Accepts(e.Loop, e.Writer.Compilation))
                return false;
            var k = e.Loop.Id;
            var elem = e.ElementType();
            var sink = e.Sink ?? $"_hits{k}";
            e.ArrayCount = $"_total{k}";
            e.ResultArray = $"_fa{k}";
            if (e.Sink == null)
            {
                e.WriteLine($"{elem}* {e.ResultArray};");
                e.WriteLine($"int32_t {e.ArrayCount};");
                e.StartBlock();
                e.WriteLine($"std::vector<{elem}> {sink};");
            }
            e.WriteLine($"int32_t {e.Count} = {e.SourceCount};");
            e.For(e.Count, () => WriteCallback(e, sink, elem));
            if (e.Sink == null)
            {
                e.WriteLine($"{e.ArrayCount} = static_cast<int32_t>({sink}.size());");
                e.WriteLine($"{e.ResultArray} = plato::arena_alloc<{elem}>({e.ArrayCount});");
                e.For(e.ArrayCount, () => e.WriteLine($"{e.ResultArray}[{e.Index}] = {sink}[{e.Index}];"));
                e.EndBlock();
            }
            return true;
        }

        private static void WriteCallback(LoopEmission e, string sink, string elem)
        {
            var lambda = (TirLambda)TirRewrite.StripCoerce(e.Loop.Fn);
            var parameter = lambda.Parameters[0];
            var source = e.BaseElement();
            e.WriteLine($"{e.ElementBinding(parameter, source)} {e.ParameterName(parameter)} = {source};");
            if (lambda.Body is TirBlock block)
            {
                e.WriteLoopInto((TirLoweredLoop)block.Statements[0], sink);
                return;
            }
            var test = (TirConditional)lambda.Body;
            var inverted = IsEmpty(test.IfTrue, e.Writer.Compilation);
            var kept = (TirArray)(inverted ? test.IfFalse : test.IfTrue);
            e.Write(inverted ? "if (!(" : "if (");
            e.WriteNode(test.Condition);
            e.WriteLine(inverted ? "))" : ")");
            e.StartBlock();
            e.WriteLine($"if ({sink}.size() >= INT32_MAX) std::abort();");
            e.Write($"{sink}.push_back(");
            e.WriteElement(kept.Elements[0]);
            e.WriteLine(");");
            e.EndBlock();
        }

        // A nested loop can share the sink only if its entire result goes straight to the parent.
        private static bool Accepts(TirLoweredLoop loop, Compilation compilation)
        {
            if (loop.Kind != "FlatMap"
                || !TirIntrinsicIdentity.IsIntrinsic(loop.SourceFunction, compilation, "FlatMap")
                || TirRewrite.StripCoerce(loop.Fn) is not TirLambda { Parameters.Count: 1 } lambda)
                return false;
            return lambda.Body switch
            {
                TirBlock { Statements: [TirLoweredLoop inner, TirReturn { Value: TirTempRef result }] }
                    => result.Name == inner.TempName && Accepts(inner, compilation),
                TirConditional test => test.IfTrue is TirArray { Elements.Count: 1 } && IsEmpty(test.IfFalse, compilation)
                    || test.IfFalse is TirArray { Elements.Count: 1 } && IsEmpty(test.IfTrue, compilation),
                _ => false
            };
        }

        // Take evaluates its arguments eagerly, so only literal trees are dropped, never calls or indexing.
        private static bool IsEmpty(TirNode node, Compilation compilation)
        {
            static bool Inert(TirNode value)
                => value is TirLiteral || value is TirArray array && array.Elements.All(Inert);

            return node is TirArray { Elements.Count: 0 }
                || node is TirCall { Name: "Take", Callee: { } take, Args: [TirArray source, TirLiteral count] }
                && compilation.LibraryDefinitionsByName.TryGetValue("Primitives", out var primitives)
                && ReferenceEquals(take.OwnerType, primitives)
                && count.Type?.Name == "Integer" && count.Value?.ToString() == "0" && Inert(source);
        }
    }
}
