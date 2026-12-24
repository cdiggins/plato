// Determines C# function signatures, receiver placement, and generic parameter spelling.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Analysis;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Utils;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.CSharpWriter
{
    public class CSharpFunctionInfo : ITypeToCSharp
    {
        public CSharpFunctionInfo(FunctionInstance fi, TypeDef owner, ITypeToCSharp typeToCSharp)
        {
            Function = fi;
            OwnerType = owner;
            TypeToCSharp = typeToCSharp;

            ReturnType = this.ToCSharpType(fi.ReturnType);
            ParameterTypes = Function.ParameterTypes.Select(this.ToCSharpType).ToList();
            Generics = fi.TypeVariables;
            TypeGenerics = owner?.TypeParameters.Select(tp => tp.Name).ToList() ?? [];
            RebindReceiverTypeVariables();
            ReadInheritedBounds();
            AllGenerics = Generics.Concat(TypeGenerics).Distinct().ToList();
            if (ParameterNames.Count != ParameterTypes.Count)
                throw new Exception("Parameter names and types must have the same length");
        }

        public List<string> AllGenerics { get; }

        private IReadOnlyDictionary<string, string> _receiverBindings;

        // The body uses the same type parameter names as the rebound member signature.
        internal string MemberTypeParameter(string name)
            => _receiverBindings != null && _receiverBindings.TryGetValue(name, out var bound) ? bound : name;

        /// <summary>
        /// A library function over a GENERIC concrete type arrives with its OWN free type
        /// variable where the type's parameter belongs: <c>Count(self: Array2D&lt;$T&gt;)</c>
        /// renders as <c>Integer Count&lt;_T0&gt;</c> on <c>Array2D&lt;T&gt;</c>, which is not
        /// valid C# for a property and does not discharge <c>Countable.Count</c>. When the
        /// receiver reads exactly <c>Owner&lt;a1..an&gt;</c> and some <c>ai</c> is one of this
        /// function's own type variables, that variable IS the owner's parameter in position i,
        /// so rebind it and drop it from the member's generic list. Positions that are not the
        /// function's own variables (Map's result element) are left alone.
        /// </summary>
        private void RebindReceiverTypeVariables()
        {
            if (OwnerType == null || Generics.Count == 0 || TypeGenerics.Count == 0 || ParameterTypes.Count == 0)
                return;

            var recv = ParameterTypes[0];
            var prefix = OwnerType.Name + "<";
            if (!recv.StartsWith(prefix) || !recv.EndsWith(">"))
                return;

            var args = recv.Substring(prefix.Length, recv.Length - prefix.Length - 1).Split(',').Select(a => a.Trim()).ToList();
            if (args.Count != TypeGenerics.Count)
                return;

            var rebinds = new Dictionary<string, string>();
            for (var i = 0; i < args.Count; i++)
                if (Generics.Contains(args[i]))
                    rebinds[args[i]] = TypeGenerics[i];
            if (rebinds.Count == 0)
                return;

            string Rebind(string t)
            {
                foreach (var kv in rebinds)
                    t = System.Text.RegularExpressions.Regex.Replace(t, $@"\b{System.Text.RegularExpressions.Regex.Escape(kv.Key)}\b", kv.Value);
                return t;
            }

            _receiverBindings = rebinds;
            ReturnType = Rebind(ReturnType);
            ParameterTypes = ParameterTypes.Select(Rebind).ToList();
            Generics = Generics.Where(g => !rebinds.ContainsKey(g)).ToList();
        }


        /// <summary>Re-declares the receiver of an interface-typed function on a runtime type
        /// with the same type arguments (IIndexable&lt;_T0&gt; becomes IReadOnlyList&lt;_T0&gt;), so
        /// the body, which only uses the interface's members, is emitted as an extension on
        /// the runtime type.</summary>
        public void RetargetReceiver(string fromGenericName, string toGenericName)
        {
            var recv = ParameterTypes[0];
            if (recv.StartsWith(fromGenericName + "<"))
                ParameterTypes = ParameterTypes.Skip(1)
                    .Prepend(toGenericName + recv.Substring(fromGenericName.Length)).ToList();
        }

        public ITypeToCSharp TypeToCSharp { get; }
        public FunctionInstance Function { get; }
        public string Name => Function.Name;

        public string ReturnType { get; private set; }
        public TypeDef OwnerType { get; }
        public Symbol Body => Function.Implementation.Body;
        public bool IsImplicit => Function.IsImplicitCast;
        public IReadOnlyList<string> Generics { get; private set; }
        public IReadOnlyList<string> TypeGenerics { get; }
        public int NumParameters => ParameterNames.Count;
        // C# identifiers: a parameter spelled like a C# keyword is escaped (plato-457).
        public IReadOnlyList<string> ParameterNames
            => _parameterNames ??= Function.ParameterNames.Select(CSharpTypeWriter.Identifier).ToList();
        private IReadOnlyList<string> _parameterNames;
        public string FirstParameterName => ParameterNames[0];
        public IReadOnlyList<string> ParameterTypes { get; private set; }
        public IEnumerable<string> MethodParameterNames => ParameterNames.Skip(1);
        public IEnumerable<string> MethodParameterTypes => ParameterTypes.Skip(1);
        public IEnumerable<string> Parameters => ParameterNames.Zip(ParameterTypes, (n, t) => $"{t} {n}")
            .Select((p, i) => ParameterModifiers != null && i < ParameterModifiers.Count ? ParameterModifiers[i] + p : p);

        // --in-params (TKT-1066, see LargeStructPassing): "in " per parameter passed by reference,
        // and whether the member returns `ref readonly`. Set only on moved extension members.
        public IReadOnlyList<string> ParameterModifiers { get; set; }
        public bool ReturnsRef { get; set; }
        private string ExtensionReturnType => ReturnsRef ? $"ref readonly {ReturnType}" : ReturnType;
        /// <summary>--span-params: the C# parameter types of the span twin of this function, where <paramref name="borrowed"/>
        /// marks the parameters taken as <c>ReadOnlySpan&lt;T&gt;</c> in place of <c>IReadOnlyList&lt;T&gt;</c>. Null when a
        /// borrowed parameter is not spelled <c>IReadOnlyList&lt;T&gt;</c>, so no twin can be written.</summary>
        public IReadOnlyList<string> TwinParameterTypes(IReadOnlyList<bool> borrowed)
        {
            const string list = "IReadOnlyList<";
            var types = new List<string>(ParameterTypes.Count);
            for (var i = 0; i < ParameterTypes.Count; i++)
            {
                var type = ParameterTypes[i];
                if (i >= borrowed.Count || !borrowed[i])
                    types.Add(type);
                else if (type.StartsWith(list, StringComparison.Ordinal) && type.EndsWith(">", StringComparison.Ordinal))
                    types.Add($"System.ReadOnlySpan<{type.Substring(list.Length, type.Length - list.Length - 1)}>");
                else
                    return null;
            }
            return types;
        }

        /// <summary>--span-params: the declaration of the span twin named <paramref name="twinName"/>, a plain static method
        /// (never an extension) with the original's return type and, except for the borrowed parameters, its parameters and
        /// <c>in</c> modifiers. Null when <see cref="TwinParameterTypes"/> is.</summary>
        public string TwinSignature(string twinName, IReadOnlyList<bool> borrowed)
        {
            var types = TwinParameterTypes(borrowed);
            if (types == null)
                return null;
            var parameters = ParameterNames.Select((name, i) =>
                (ParameterModifiers != null && i < ParameterModifiers.Count && !(i < borrowed.Count && borrowed[i]) ? ParameterModifiers[i] : "")
                + $"{types[i]} {name}");
            return $"{Annotation}public static {ReturnType} {twinName}({parameters.JoinStringsWithComma()})";
        }

        public IEnumerable<string> MethodParameters => MethodParameterNames.Zip(MethodParameterTypes, (n, t) => $"{t} {n}");
        public string GenericsString => Generics.Count > 0 ? $"<{Generics.JoinStringsWithComma()}>" : "";
        public string StaticParametersString => NumParameters > 0 ? $"({Parameters.JoinStringsWithComma()})" : EmitAsMethod ? "()" : "";
        public string ExtensionParametersString => NumParameters > 0 ? $"(this {Parameters.JoinStringsWithComma()})" : "";
        public string MethodParametersString => NumParameters > 1 ? $"({MethodParameters.JoinStringsWithComma()})" : IsProperty ? "" : "()";
        public string StaticSignature => $"{FunctionAnnotation}public static {ReturnType} {Name}{GenericsString}{StaticParametersString}{Constraints}";
        
        public string ExtensionGenericsString => AllGenerics.Count > 0 ? $"<{AllGenerics.JoinStringsWithComma()}>" : "";
        public string ExtensionSignature => $"{Annotation}public static {ExtensionReturnType} {Name}{ExtensionGenericsString}{ExtensionParametersString}{Constraints}";

        // TODO: this used to be a way to signal static methods.
        public bool IsStatic => ParameterNames.Count == 0 || ParameterNames[0] == "_";

        // A no-arg member that would read as a property emits as a METHOD, unless its name is on
        // the struct surface (a field, a primitive pseudo-field, or Count — see
        // CSharpWriter.StructSurfacePropertyNames, the uniform rendering rule).
        // Interface DECLARATIONS are always methods (struct-surface obligations are satisfied by
        // explicit interface implementations forwarding to the property/field).
        public bool EmitAsMethod => !IsIndexer
            && ((Function.Kind == FunctionInstanceKind.InterfaceDeclared && OwnerType == null)
                || !((TypeToCSharp as CSharpTypeWriter) is CSharpTypeWriter tw
                     && (tw.Writer?.IsStructSurfaceProperty(tw.TypeDef?.Name, Name) ?? false)));

        public string StaticKeyword => IsStatic ? "static " : "";
        // A C# property cannot be generic, so a no-arg member that still carries a type
        // variable (Array2D.Count<T>) must render as a METHOD however the recipe is configured.
        public bool IsProperty => ParameterNames.Count <= 1 && !EmitAsMethod && Generics.Count == 0;
        public static string Annotation => "[MethodImpl(AggressiveInlining)] ";
        public string FunctionAnnotation => IsProperty ? "" : Annotation;
        public string Constraints
            => Function.ConstrainedTypeVariables.Select(ConstraintString).JoinStrings("")
               + InheritedConstraints
               + string.Concat(_parameterConstraints);

        private readonly List<string> _parameterConstraints = new List<string>();

        /// <summary>Turns each non-receiver parameter typed by <paramref name="interfaceName"/>
        /// into a type parameter constrained to it. A typed index (BrepFaceIndex) both implements
        /// IIndex and converts to Integer, so overloads on Integer and IIndex are ambiguous in C#
        /// (CS0121) unless the IIndex one binds the argument's own type.</summary>
        public void GenericizeInterfaceParameters(string interfaceName)
        {
            var types = ParameterTypes.ToList();
            for (var i = 1; i < types.Count; i++)
            {
                if (types[i] != interfaceName)
                    continue;
                var name = $"_TI{i}";
                types[i] = name;
                AllGenerics.Add(name);
                _parameterConstraints.Add($" where {name} : {interfaceName}");
            }
            ParameterTypes = types;
        }

        /// <summary>
        /// plato-382: the `where` clauses this function's own type variables INHERIT from the
        /// declared bounds of the constructed types its signature mentions —
        /// <c>Sample(x: Tween&lt;$T&gt;, t: Number): $T</c> over
        /// <c>type Tween&lt;T&gt; where T: Interpolatable</c> emits
        /// <c>Sample&lt;_T0&gt;(...) where _T0 : Interpolatable&lt;_T0&gt;</c>. Without this the
        /// emitted body's <c>Lerp</c> on a bare <c>_T0</c> would not compile.
        ///
        /// Only variables that are still the FUNCTION's own generic parameters get a clause. A
        /// variable that <see cref="RebindReceiverTypeVariables"/> folded into the owning type's
        /// parameter (the ordinary case for a member of a generic type) is declared by the STRUCT,
        /// which carries the clause itself (see CSharpConcreteTypeWriter.WhereClauses) — restating
        /// it on the member would be CS0460.
        /// </summary>
        public string InheritedConstraints
            => _inheritedBounds
                .Where(b => Generics.Contains(b.Name) && !HasOwnConstraint(b.Name))
                .Select(b => CSharpBoundWriter.WhereClause(b.Name, b.Bounds, this))
                .JoinStrings("");

        /// <summary>Whether <see cref="ConstraintString"/> already writes a clause for this
        /// variable; a second one for the same variable would be a duplicate `where`.</summary>
        private bool HasOwnConstraint(string name)
            => Function.ConstrainedTypeVariables.Any(ctv => ctv?.Constraint != null && ctv.Name == name);

        // (emitted type-variable name, the bounds it inherits). Computed once in the constructor:
        // reading it needs the FunctionDef and the symbol-level variable names, neither of which
        // survives into the rendered signature strings.
        private readonly List<(string Name, IReadOnlyList<TypeExpression> Bounds)> _inheritedBounds
            = new List<(string, IReadOnlyList<TypeExpression>)>();

        private void ReadInheritedBounds()
        {
            var fd = Function?.Implementation;
            if (fd == null)
                return;
            // Only bounds whose DECLARATION also carries a C# where clause: a clause on a callee is
            // discharged at the call site by the clause on the type being constructed there.
            var inherited = TypeConstraints.InheritedBounds(fd, TypeConstraints.EmittedToCSharp);
            foreach (var ctv in Function.ConstrainedTypeVariables)
                if (ctv?.SourceType?.Name != null
                    && inherited.TryGetValue(ctv.SourceType.Name, out var bounds))
                    _inheritedBounds.Add((ctv.Name, bounds));
        }

        public string MethodSignature => $"{FunctionAnnotation}public {StaticKeyword}{ReturnType} {Name}{GenericsString}{MethodParametersString}{Constraints}";
        public string StaticArgsString => NumParameters > 0 ? $"({ParameterNames.JoinStringsWithComma()})" : "";
        public string MethodArgsString => NumParameters > 1 ? $"({ParameterNames.Skip(1).JoinStringsWithComma()})" : IsProperty ? "" : "()";
        public string IntrinsicsArgsString => NumParameters > 0 ? $"({ParameterNames.Skip(1).Prepend("this").JoinStringsWithComma()})" : "";
        public bool IsMethodOf(string typeName) => ParameterTypes.Count > 0 && ParameterTypes[0] == typeName;

        public bool IsMember => OwnerType != null;

        public string OperatorName
        {
            get
            {
                var op = ParameterNames.Count == 1 ? Operators.NameToUnaryOperator(Name) :
                    ParameterNames.Count == 2 ? Operators.NameToBinaryOperator(Name) : null;
                // NOTE: this is because in C#, the "||" and "&&" operators cannot be overridden.
                if (op == "&&") op = "&";
                if (op == "||") op = "|";
                return op;
            }
        }

        public string ConstraintString(ConstrainedTypeVariable ctv)
        {
            if (ctv?.Constraint == null) return "";
            var constraint = ctv.Constraint;
            if (constraint.Args.Count == 1 || constraint.IsSelfConstrained)
            {
                Debug.Assert(constraint.Def.IsInterface());
                return $" where {ctv.Name} : {constraint.Def.Name}<{ctv.Name}>";
            }

            if (constraint.Args.Count == 0)
            {
                return $" where {ctv.Name} : {constraint.Def.Name}";
            }

            throw new NotImplementedException();
        }

        // C# indexers cannot be generic, so a generic `At<T>(T index)` (the `Index`-constrained
        // overload in collections-indexable) has no indexer companion - emitting one produced a
        // `this[_T0 index]` referencing a type parameter that is not in scope (CS0246).
        public bool IsIndexer => Name == "At" && Generics.Count == 0;
        public string IndexerSig => $"public {ReturnType} this[{MethodParameters.JoinStringsWithComma()}]";
        public string IndexerImpl => $"{IndexerSig} {{ {Annotation} get => {Name}{MethodArgsString}; }}";
        public string IndexerInterface => $"{ReturnType} this[{MethodParameters.JoinStringsWithComma()}] {{ get; }}";

        public string ImplicitImpl => $"{Annotation} public static implicit operator {ReturnType}{StaticParametersString} => {FirstParameterName}.{Name}{MethodArgsString};";

        public bool IsOperator => OperatorName != null;
        public string OperatorImpl => $"{Annotation} public static {ReturnType} operator {OperatorName}{StaticParametersString} => {FirstParameterName}.{Name}{MethodArgsString};";

        // C# requires the comparison operators in pairs (<= with >=, < with >). When the library
        // declares only one side (e.g. an interface with just LessThanOrEquals), the missing partner
        // is synthesized by swapping the operands: a >= b  ==  b <= a.
        public static readonly Dictionary<string, string> ComparisonPartners = new Dictionary<string, string>
        {
            { "<=", ">=" }, { ">=", "<=" }, { "<", ">" }, { ">", "<" },
        };

        public string PairedOperatorImpl
            => ComparisonPartners.TryGetValue(OperatorName ?? "", out var partner) && ParameterNames.Count == 2
                ? $"{Annotation} public static {ReturnType} operator {partner}{StaticParametersString} => {ParameterNames[1]}.{Name}({ParameterNames[0]});"
                : null;

        // The Plato function name whose operator pairs with this one (null when not a comparison).
        public string PartnerFunctionName
            => ComparisonPartners.TryGetValue(OperatorName ?? "", out var partner)
                ? Operators.BinaryOperatorToName(partner)
                : null;

        public string MethodInterface => $"{ReturnType} {Name}{MethodParametersString}" + (NumParameters > 1 || EmitAsMethod ? ";" : " { get; }");

        // --static-abstract: the interface declaration for a `_`-receiver (type-level) interface
        // member. The ignored receiver disappears exactly as `this` does for an instance member,
        // so the parameters are the tail. Always METHOD form, never a property: implementors emit
        // `public static T Name(...)`, and a `static abstract` property would demand `{ get; }`
        // on both sides. Mirrors System.Numerics.INumberBase<TSelf>.
        public string StaticAbstractInterface
            => $"static abstract {ReturnType} {Name}{GenericsString}({MethodParameters.JoinStringsWithComma()});";

        // TODO: should we not be taking into account the function type replacements?  
        public TypeDef GroundingOwner => TypeToCSharp.GroundingOwner;

        public string ToCSharpTypeName(TypeInstance ti)
        {
            return TypeToCSharp.ToCSharpTypeName(ti);
        }
    }
}