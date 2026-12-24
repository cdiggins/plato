// Finds functions that repeat the constructor of the type they are named after.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.Compiler.Symbols
{
    /// <summary>
    /// A function may share its name with a type (`Angle(s: String): Angle`), but not the argument types
    /// of that type's constructor too: `Angle(x)` would name both, and inside the function it would call
    /// the function again without end. The fields give a type its constructor; a type of two or more fields
    /// also has one that takes them as a single tuple.
    ///
    /// Type variables are compared by position, so `Box(x: $A)` repeats the constructor of
    /// `Box&lt;T&gt; { Value: T; }` while `Box(x: Number)` does not.
    /// </summary>
    public static class ConstructorDuplicates
    {
        /// <summary>Every written function that repeats a constructor, with the type it belongs to.</summary>
        public static IEnumerable<(FunctionDef Function, TypeDef Type)> Find(IReadOnlyList<TypeDef> typeDefs)
        {
            var constructors = typeDefs
                .Where(t => t.IsConcrete() && t.Fields.Count > 0)
                .SelectMany(t => t.CompilerGeneratedFunctions
                    .Where(f => f.FunctionType == FunctionType.Constructor && f.Parameters.Count > 0)
                    .Select(f => (Key: Key(f), Type: t)))
                .GroupBy(x => x.Key, x => x.Type)
                .ToDictionary(g => g.Key, g => g.First());

            return typeDefs
                .SelectMany(t => t.Methods.Select(m => m.Function))
                .Where(f => f != null && constructors.ContainsKey(Key(f)))
                .Select(f => (f, constructors[Key(f)]));
        }

        /// <summary>A function's name and argument types, with type variables numbered by first appearance.</summary>
        private static string Key(FunctionDef f)
        {
            var numbers = new Dictionary<string, int>();

            string Render(TypeExpression t)
            {
                if (t?.Def == null)
                    return "?";
                if (t.Def.Kind == TypeKind.TypeParameter || t.Def.IsTypeVariable())
                {
                    if (!numbers.TryGetValue(t.Name, out var number))
                        numbers.Add(t.Name, number = numbers.Count);
                    return $"#{number}";
                }
                return $"{t.Name}<{string.Join(",", t.TypeArgs.Select(Render))}>";
            }

            return $"{f.Name}({string.Join(",", f.Parameters.Select(p => Render(p.Type)))})";
        }
    }
}
