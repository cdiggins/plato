// Decides which functions implement an interface for a type.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.Compiler.Modules
{
    /// <summary>A function gives <paramref name="Type"/> what <paramref name="Interface"/> asks of it. Type is itself an
    /// interface when the function serves every type that has that interface.</summary>
    public readonly record struct Fulfilment(TypeDef Type, TypeDef Interface);

    /// <summary>Finds the interface functions a function implements, by name and parameter types with <c>Self</c> read as the
    /// type. The return type is not compared. Remembers each answer; for use on one thread.</summary>
    public sealed class InterfaceFulfilment
    {
        private readonly Dictionary<FunctionDef, IReadOnlyList<Fulfilment>> _ofFunction = new();
        private readonly Dictionary<TypeDef, ILookup<string, (TypeExpression Interface, FunctionDef Function)>> _askedOf = new();

        /// <summary>Every interface function that <paramref name="f"/> implements, each with the type it does so for; empty for
        /// a function that an interface declares.</summary>
        public IReadOnlyList<Fulfilment> Of(FunctionDef f)
        {
            if (!_ofFunction.TryGetValue(f, out var result))
                _ofFunction.Add(f, result = Compute(f).Distinct().ToList());
            return result;
        }

        private IEnumerable<Fulfilment> Compute(FunctionDef f)
            => f.OwnerType == null || f.OwnerType.IsInterface()
                ? Enumerable.Empty<Fulfilment>()
                : from type in f.Parameters.Select(p => p.Type?.Def).Distinct()
                  where type != null && (type.IsConcrete() || type.IsInterface())
                  from asked in AskedOf(type)[f.Name]
                  where Implements(f, asked, type)
                  select new Fulfilment(type, asked.Interface.Def);

        /// <summary>The functions that the interfaces of a type declare, those of the type itself included when it is one.
        /// Each comes with its interface as the type has it, such as <c>IShift&lt;Integer&gt;</c>.</summary>
        private ILookup<string, (TypeExpression Interface, FunctionDef Function)> AskedOf(TypeDef type)
        {
            if (!_askedOf.TryGetValue(type, out var asked))
            {
                var interfaces = new HashSet<TypeExpression>();
                AddInterfaces(new TypeExpression(type), interfaces);
                _askedOf.Add(type, asked = interfaces
                    .SelectMany(i => i.Def.Methods.Select(m => (i, m.Function)))
                    .ToLookup(m => m.Function.Name));
            }
            return asked;
        }

        private static void AddInterfaces(TypeExpression type, HashSet<TypeExpression> found)
        {
            if (type.Def.IsInterface() && !found.Add(type))
                return;
            foreach (var next in type.Def.Implements.Concat(type.Def.Inherits))
                if (next?.Def != null)
                    AddInterfaces(Solver.Instantiate(next, type), found);
        }

        private static bool Implements(FunctionDef f, (TypeExpression Interface, FunctionDef Function) asked, TypeDef self)
            => f.NumParameters == asked.Function.NumParameters
               && asked.Function.Parameters.Any(p => p.Type.UsesSelfType())
               && f.Parameters.Zip(asked.Function.Parameters)
                   .All(p => Matches(p.First.Type, Solver.Instantiate(p.Second.Type, asked.Interface), self));

        // A type parameter that is still open, or a variable on either side, stands for whatever the implementation chose.
        private static bool Matches(TypeExpression given, TypeExpression asked, TypeDef self)
            => asked.IsSelfType() ? given.Def.Equals(self)
                : asked.IsTypeParameter || asked.IsTypeVariable || given.IsTypeVariable
                || given.Def.Equals(asked.Def)
                && given.TypeArgs.Count == asked.TypeArgs.Count
                && given.TypeArgs.Zip(asked.TypeArgs).All(a => Matches(a.First, a.Second, self));
    }
}
