// What the sum layouts ask of the writer: which cases may share storage, where a field is read, and the JSON members.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Ara3D.Geometry.Compiler.Analysis;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Utils;

namespace Ara3D.Geometry.CppWriter
{
    public partial class CppWriter
    {
        private Dictionary<string, ConcreteType> _concreteByName;

        private ConcreteType ConcreteNamed(string name)
        {
            _concreteByName ??= Compilation.ConcreteTypes.GroupBy(c => c.TypeDef.Name).ToDictionary(g => g.Key, g => g.First());
            return _concreteByName.TryGetValue(name, out var c) ? c : null;
        }

        /// <summary>The type parameters of the generic sum each case belongs to; a case of any other sum is absent.</summary>
        private Dictionary<SumCaseDef, HashSet<string>> _sumParametersOf;

        private bool IsNamedLikeSumParameter(SumCaseDef c, SumCaseField f)
        {
            _sumParametersOf ??= Compilation.ConcreteTypes.Select(t => t.TypeDef).Distinct()
                .Where(t => t.IsSum && t.TypeParameters.Count > 0)
                .SelectMany(t => t.Cases.Select(k => (Case: k, Names: t.TypeParameters.Select(p => p.Name).ToHashSet())))
                .ToDictionary(x => x.Case, x => x.Names);
            return _sumParametersOf.TryGetValue(c, out var names) && names.Contains(f.Name);
        }

        /// <summary>
        /// True when every field of <paramref name="c"/> is trivially copyable and trivially destructible (what a union member
        /// needs) and no field is named like a type parameter of the sum (a nested struct may not declare one again) or like a
        /// type the case spells without one (a member may not change the meaning of a name already used; where the type names
        /// a parameter, the struct qualifies it instead). Arrays and Strings are views and Bytes
        /// a pointer and a count; a function value or any record holding one is not. A type parameter counts as safe: the
        /// layout asserts it in the C++ for each instance.
        /// </summary>
        private bool MayShareSumStorage(SumCaseDef c)
        {
            if (c.Fields.Count == 0)
                return false;
            var spelled = new HashSet<string>();
            foreach (var f in c.Fields)
            {
                var type = TypeInstance.Create(f.Type);
                if (IsNamedLikeSumParameter(c, f) || !IsUnionSafe(type, new HashSet<string>()))
                    return false;
                if (!NamesTypeParameter(type))
                    spelled.Add(CppTypeNameOrNull(type));
            }
            return c.Fields.All(f => !spelled.Contains(EscapeName(f.Name)));
        }

        /// <summary>True for T, Array&lt;T&gt; and Pair&lt;T, Number&gt;, where T is a type parameter.</summary>
        internal static bool NamesTypeParameter(TypeInstance ti)
            => ti.Def.Kind == Ara3D.Geometry.AST.TypeKind.TypeParameter || ti.Args.Any(NamesTypeParameter);

        private bool IsUnionSafe(TypeInstance ti, HashSet<string> visiting)
        {
            if (ti.Def.Kind == Ara3D.Geometry.AST.TypeKind.TypeParameter)
                return true; // asserted in the C++
            if (ti.Name == "Array" || ti.Name == "IArray")
                return true; // a view whatever its element
            // A type that names a type parameter is not spelled: that would add the parameter to the function being written.
            if (!NamesTypeParameter(ti))
            {
                var cpp = CppTypeNameOrNull(ti);
                if (cpp == null)
                    return false;
                if (IsScalarCpp(cpp) || cpp == "Angle" || cpp == "Bytes" || cpp == "String" || cpp.StartsWith("Array<"))
                    return true;
            }
            var c = StructNames.Contains(ti.Name) ? ConcreteNamed(ti.Name) : null;
            if (c == null)
                return false;
            if (!ti.Args.All(a => IsUnionSafe(a, visiting)))
                return false;
            if (!visiting.Add(ti.Name))
                return true;
            try
            {
                var types = c.TypeDef.IsSum ? c.TypeDef.Cases.SelectMany(k => k.Fields).Select(f => f.Type) : c.TypeDef.Fields.Select(f => f.Type);
                return types.All(t => IsUnionSafe(TypeInstance.Create(t), visiting));
            }
            finally
            {
                visiting.Remove(ti.Name);
            }
        }

        private Dictionary<string, Dictionary<string, string>> _sumAccess;

        /// <summary>The member path of a flattened sum field (<c>Circle_Radius</c>) on a value of the named sum type.</summary>
        private bool TryGetSumFieldAccess(string platoType, string flatName, out string access)
        {
            access = null;
            if (platoType == null)
                return false;
            _sumAccess ??= new Dictionary<string, Dictionary<string, string>>();
            if (!_sumAccess.TryGetValue(platoType, out var map))
            {
                var cases = SumCasesOf(platoType);
                if (cases == null)
                {
                    var generic = ConcreteNamed(platoType);
                    cases = generic != null && generic.TypeDef.IsSum ? generic.TypeDef.Cases : null;
                }
                map = cases?.SelectMany(c => c.Fields.Select(f => (f.FlatName, Path: Sums.FieldAccess(c, f)))).ToDictionary(x => x.FlatName, x => x.Path);
                _sumAccess[platoType] = map;
            }
            return map != null && map.TryGetValue(flatName, out access);
        }

        private string JsonReadMembers((string Name, List<CppField> Fields, ConcreteType Type) s)
            => s.Type != null && s.Type.TypeDef.IsSum
                ? Sums.JsonRead(SelfTypeName(s.Name, s.Type), s.Type.TypeDef.Cases)
                : string.Concat(s.Fields.Select(f => $"    from_json_member(j, \"{f.Name}\", v.{EscapeName(f.Name)});\n"));

        private string JsonWriteMembers((string Name, List<CppField> Fields, ConcreteType Type) s)
            => s.Type != null && s.Type.TypeDef.IsSum
                ? Sums.JsonWrite(SelfTypeName(s.Name, s.Type), s.Type.TypeDef.Cases)
                : string.Concat(s.Fields.Select(f => $"    j.set(\"{f.Name}\", to_json(v.{EscapeName(f.Name)}));\n"));
    }
}
