// Converts abstract syntax nodes into scoped, resolved compiler symbols.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Logging;
using Ara3D.Utils;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.Compiler.Symbols
{
    /// <summary>
    /// Used primarily to figure out what each name means, and what the type of each expression is.
    /// This allows us to figure out which methods will get called at run-time.
    /// </summary>
    public partial class SymbolFactory
    {
        public SymbolFactory(ILogger logger)
        {
            Logger = logger;

            // Create and bind Primitives type-defs
            var td = new TypeDef(null, TypeKind.Primitive, "Any");
            BindType(td);
        }

        public ILogger Logger { get; }
        public List<ResolutionError> Errors { get; } = new List<ResolutionError>();
        public Scope ValueBindingsScope { get; set; } = new Scope(null);
        public Scope TypeBindingsScope { get; set; } = new Scope(null);

        public readonly Dictionary<Symbol, AstNode> SymbolsToNodes = new Dictionary<Symbol, AstNode>();

        /// <summary>Every resolved type-name occurrence, in resolution order (Plato.Navigation,
        /// plato-236). Deliberately NOT stored in <see cref="SymbolsToNodes"/>: TypeExpression
        /// overrides Equals/GetHashCode by value, so a dictionary keyed by symbol collapses every
        /// occurrence of the same type into a single entry — which erases exactly the per-site
        /// information find-refs needs. Purely additive: the compiler does not read it, except for the module check.</summary>
        public readonly List<TypeReference> TypeReferences = new List<TypeReference>();

        public List<TypeDef> TypeDefs { get; } = new List<TypeDef>();

        public T BindValue<T>(string name, T value) where T : Symbol
        {
            ValueBindingsScope = ValueBindingsScope.Bind(name, value);
            return value;
        }

        public TypeDef BindType(TypeDef value)
        {
            return BindType(value.Name, value);
        }

        public TypeDef BindType(string name, TypeDef value)
        {
            TypeBindingsScope = TypeBindingsScope.Bind(name, value);
            return value;
        }

        public FunctionGroupDef CreateOrLookupGroupDefinition(MemberDef member)
            => CreateOrLookupGroupDefinition(member.Name);

        public FunctionGroupDef CreateOrLookupGroupDefinition(string name)
        {
            var val = ValueBindingsScope.GetValue(name);
            if (val is FunctionGroupDef group)
                return group;

            var fgs = new FunctionGroupDef(ValueBindingsScope, CreateAny(), Array.Empty<FunctionDef>(), name);
            return BindValue(name, fgs);
        }

        public void AddToGroupDefinitionAndCreateIfNeeded(FunctionDef function)
        {
            CreateOrLookupGroupDefinition(function.Name).Add(function);
            function.GroupJoinOrder = _groupJoins++;
        }

        // How many functions have joined a group so far; see FunctionDef.GroupJoinOrder.
        private int _groupJoins;

        // While ReplaceBodies resolves a body again: the join order of that body's own function, so a group
        // shows only the functions it held when the body was first resolved. int.MaxValue otherwise.
        private int _groupHorizon = int.MaxValue;

        public FunctionGroupDef AddToGroupDefinition(FunctionDef function)
        {
            var name = function.Name;
            var val = ValueBindingsScope.GetValue(name);
            if (val == null)
                throw new Exception($"Could not find function group {function.Name}");

            if (val is FunctionGroupDef group)
                group.Add(function);
            else
                throw new Exception($"Expected a group definition but got a {val}");
            function.GroupJoinOrder = _groupJoins++;
            return group;
        }

        public RefSymbol GetValue(string name, AstNode node)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                LogResolutionError("Invalid variable name", node);
                return null;
            }

            var sym = ValueBindingsScope.GetValue(name);
            if (sym == null)
            {
                var td = GetTypeDefinition(name);
                if (td == null)
                {
                    if (name == "default")
                        return KeywordRefSymbol.Default;

                    LogResolutionError($"Could not find symbol {name}", node);
                    return null;
                }

                return td.ToReference();
            }

            if (sym is DefSymbol def)
            {
                return def.ToReference();
            }

            LogResolutionError($"Could not properly resolve symbol {name}", node);
            return null;
        }

        public void LogResolutionError(string message, AstNode node)
        {
            // TODO: break if you want to catch every isngle 
            //Debugger.Break();
            Errors.Add(new ResolutionError(message, node));
        }

        public TypeDef GetTypeDefinition(string name)
        {
            return TypeBindingsScope.GetValue(name) as TypeDef;
        }

        public TypeExpression ResolveType(AstTypeNode astTypeNode)
        {
            if (astTypeNode == null)
            {
                //LogError("Missing type", astTypeNode);
                //return null;
                return CreateAny();
            }
            var name = astTypeNode.Name.Text.Trim();
            if (name == "var")
            {
                // NOTE: maybe this might be 
                return CreateAny();
            }
            if (string.IsNullOrWhiteSpace(name))
            {
                LogResolutionError("Invalid variable name", astTypeNode);
                return null;
            }

            // Is it a Type Variable
            if (name.StartsWith("$"))
            {
                var typeVar = TypeExpression.CreateTypeVar(TypeBindingsScope, name);
                TypeReferences.Add(new TypeReference(astTypeNode, typeVar));
                return typeVar;
            }

            var sym = TypeBindingsScope.GetValue(name);
            if (sym == null)
            {
                // A generic type's parameter name outside its declaration is the common slip
                // (`o: Maybe<T>` in a library): name the `$T` spelling a signature needs.
                var hint = TypeDefs.Any(td => td.TypeParameters.Any(tp => tp.Name == name))
                    ? $"; a type variable in a signature is spelled ${name}"
                    : "";
                LogResolutionError($"Could not find type {name}{hint}", astTypeNode);
                return null;
            }
            var tds = sym as TypeDef;
            if (tds == null)
            {
                LogResolutionError($"Could not resolve type {name} instead got {sym}", astTypeNode);
                return null;
            }

            // TODO: maybe the symbols should contain the ast nodes instead of using dictionaries everywhere.
            var args = astTypeNode.TypeArguments.Select(ResolveType).ToArray();
            var result = new TypeExpression(tds, args);
            TypeReferences.Add(new TypeReference(astTypeNode, result));
            return result;
        }

        public ParameterDef Resolve(AstParameterDeclaration astParameterDeclaration)
        {
            var result = BindValue(astParameterDeclaration.Name,
                new ParameterDef(ValueBindingsScope, astParameterDeclaration.Name,
                    ResolveType(astParameterDeclaration.Type), astParameterDeclaration.Index));
            SymbolsToNodes[result] = astParameterDeclaration;
            return result;
        }

        public Expression ResolveExpr(AstNode node)
        {
            var r = Resolve(node);
            if (r == null) return null;
            if (r is Expression x) return x;
            if (r is TypeExpression tx) return new TypeRefSymbol(tx.Def);
            var msg = $"Expected an expression not {r}";
            LogResolutionError(msg, node);
            throw new Exception(msg);
        }

        public Symbol Resolve(AstNode node)
        {
            var r = InternalResolve(node);
            if (r != null)
                SymbolsToNodes[r] = node;
            return r;
        }

        public AstNode ReduceFunctionToLoop(AstInvoke invoke)
        {
            // NOTE: I need a generalized way to convert an expression into a statement when needed. 
            // Perhaps in the AST a block can have a value, and if it is expressed as a value ... then the whole function body 
            // needs to be written as a block? I can imagine function bodies being written in a "block/statement" form, or an "expression" form
            // depdning on theneeds.
            // I don't want to use block form always because it is very verbose, and might be slow because of the extra things that are introduced.
            // However, I can't just always use "function" form, because it is VERY slow, when lambdas are involved. 

            var f = invoke.Function;
            if (f is AstIdentifier ident && ident.Text == "Reduce")
            {
                if (invoke.Arguments.Count != 3)
                    throw new Exception("Reduce expression must have three arguments");

                var collection = invoke.Arguments[0];
                var initialValue = invoke.Arguments[1];
                var func = invoke.Arguments[2] as AstLambda;
                if (func == null)
                    throw new Exception("Expected third argument to be a lambda");

                // TODO : use AstBuilder 
                /*
                var result = new AstVarDef(null, new AstIdentifier(null, "__result"), initialValue, null);
                var loopVar = new AstVarDef(null, new AstIdentifier(null, "__i"), 0, new AstTypeNode(null, "Integer"));
                var forLoop = new AstLoop(null, null, null);
                var forBody = func.Body;
                */
                // create a for-loop, and a variable. 

            }

            throw new NotImplementedException();
        }

        /// <summary>Resolve a match expression (wave-2, plato-232). The subject's resolved type
        /// (a sum type in a well-formed match) determines each arm's binder types: a binder is a
        /// local typed by the case's field in declaration order. Well-formedness (exhaustiveness,
        /// unknown/duplicate case, binder arity, non-sum subject) is validated by SumTypeChecker;
        /// this method stays total and best-effort so the checker can produce located diagnostics
        /// (binders past a case's field count, or on a non-sum subject, are typed <c>Any</c>).</summary>
        public Symbol ResolveMatch(AstMatch astMatch)
        {
            var scrutinee = ResolveExpr(astMatch.Scrutinee);
            // A var still carries Any here. Consult its initializer for the case layout
            // only, leaving type argument inference to the checker.
            var subjectDef = scrutinee switch
            {
                VariableRefSymbol { Type.Def.Name: "Any", Def.Value: FunctionCall call }
                    => SumTypeOfCall(call, requireAgreement: true),
                RefSymbol reference => reference.Type?.Def,
                FunctionCall call => SumTypeOfCall(call),
                _ => null
            };
            if (subjectDef == null || subjectDef.Name == "Any")
                subjectDef = SumTypeOfCases(astMatch.Arms.Select(a => a.CaseName.Text)) ?? subjectDef;

            var arms = new List<MatchArm>();
            foreach (var astArm in astMatch.Arms)
            {
                ValueBindingsScope = ValueBindingsScope.Push();
                var caseName = astArm.CaseName.Text;
                var caseDef = subjectDef?.Cases?.FirstOrDefault(c => c.Name == caseName);
                var binders = new List<VariableDef>();
                for (var i = 0; i < astArm.Binders.Count; i++)
                {
                    var bName = astArm.Binders[i].Text;
                    var bType = caseDef != null && i < caseDef.Fields.Count ? caseDef.Fields[i].Type : CreateAny();
                    binders.Add(BindValue(bName, new VariableDef(ValueBindingsScope, bName, bType, null)));
                }
                var body = ResolveExpr(astArm.Body);
                ValueBindingsScope = ValueBindingsScope.Pop();
                arms.Add(new MatchArm(caseName, binders, body));
            }

            var match = new MatchExpression(scrutinee, subjectDef, arms);
            // Registered so a CHK3xx diagnostic on this match carries a source location
            // (InternalResolve only maps symbols returned through Resolve).
            SymbolsToNodes[match] = astMatch;
            return match;
        }

        /// <summary>The one sum type that declares every one of these cases, or null when none or several do. It answers for a
        /// subject whose type only inference knows: a local bound to a conditional or to an array element, or a parameter of
        /// a lambda. The checker then holds the subject to the answer.</summary>
        private TypeDef SumTypeOfCases(IEnumerable<string> names)
        {
            var wanted = names.ToHashSet();
            var sums = TypeDefs.Where(t => t.IsSum && wanted.All(n => t.Cases.Any(c => c.Name == n))).Take(2).ToList();
            return wanted.Count > 0 && sums.Count == 1 ? sums[0] : null;
        }

        /// <summary>The sum type a call-shaped match scrutinee (`u.Orientation`,
        /// `p.RelationTo(pl, tol)`) evaluates to. Resolution runs before type checking, so this
        /// reads declared signatures only: a one-argument access on a typed receiver is looked up
        /// as a FIELD of the receiver's type (accessor functions join their group too late in the
        /// declaration walk to consult), and any other call is answered by its function group when
        /// every arity-matching overload that returns a sum agrees on WHICH sum. For an inferred
        /// local even a non-sum overload must participate, or a same-named function could make
        /// an invalid match appear valid. CHK304 reports ambiguous and non-sum subjects.</summary>
        private TypeDef SumTypeOfCall(FunctionCall call, bool requireAgreement = false)
        {
            if (call.Args.Count == 1 && call.Args[0] is RefSymbol receiverRef)
            {
                var field = receiverRef.Def?.Type?.Def?.Fields?
                    .FirstOrDefault(f => f.Name == call.Function?.Name);
                if (field?.Type?.Def is TypeDef fieldType && (requireAgreement || fieldType.IsSum))
                    return fieldType;
            }

            if (!(call.Function is FunctionGroupRefSymbol fg) || fg.Def?.Functions == null)
                return null;
            // The group holds only the functions of types resolved so far: a body in a file that
            // sorts before the callee's file sees an empty group (TKT-410: `match
            // (m.Geometry.CurveAt(c))` in discretization-*.plato before geometry.library.plato
            // emitted a throwing stub). Declared methods' return types are resolved before any
            // body, so they answer for the rest.
            var declared = _declaredReturnTypes.TryGetValue((fg.Def.Name, call.Args.Count), out var returns)
                ? returns
                : Enumerable.Empty<TypeExpression>();
            var candidates = fg.Def.Functions
                .Where(f => f.NumParameters == call.Args.Count && f.GroupJoinOrder < _groupHorizon)
                .Select(f => f.ReturnType)
                .Concat(declared)
                .Select(t => t?.Def)
                .Where(d => requireAgreement || d != null && d.IsSum)
                .Distinct()
                .ToList();
            return candidates.Count == 1 ? candidates[0] : null;
        }

        // Declared return types of every library and type method, by (name, parameter count),
        // filled in the declaration pass before any body is resolved; SumTypeOfCall reads it.
        private readonly Dictionary<(string, int), List<TypeExpression>> _declaredReturnTypes
            = new Dictionary<(string, int), List<TypeExpression>>();

        public Symbol NewExpression(AstNew astNew)
        {
            var args = astNew.Arguments.Select(ResolveExpr).ToArray();
            var type = ResolveType(astNew.Type);
            return new NewExpression(type, NameTexts(astNew.ArgumentNames), args);
        }

        private static IReadOnlyList<string> NameTexts(IReadOnlyList<AstIdentifier> names)
            => names?.Select(n => n?.Text).ToList();

        public Symbol ResolveFunctionCall(AstInvoke astInvoke)
        {
            var args = astInvoke.Arguments.Select(ResolveExpr).ToArray();

            // "AstNew" is parsed  as if it is a function.
            if (astInvoke.Function is AstNew astNew)
            {
                throw new InvalidOperationException();
                //var type = ResolveType(astNew.Type);
                //return new NewExpression(type, args);
            }

            var funcRef = ResolveExpr(astInvoke.Function);

            if (funcRef == null)
            {
                var msg = $"Could not find function {astInvoke.Function}";
                LogResolutionError(msg, astInvoke);
                throw new Exception(msg);
            }

            if (args.Length > 0 && args[0] is FunctionGroupRefSymbol fgr)
            {
                var typeSym = TypeBindingsScope.GetValue(fgr.Name);
                if (typeSym != null)
                {
                    var td = typeSym as TypeDef;
                    if (td == null)
                        throw new Exception("Expected a TypeDef");
                    args[0] = td.ToTypeExpression();
                }
            }

            return new FunctionCall(funcRef, astInvoke.HasArgList, NameTexts(astInvoke.ArgumentNames), args);
        }

        public Symbol InternalResolve(AstNode node)
        {
            try
            {
                if (node == null)
                    return null;

                switch (node)
                {
                    case AstTypeNode astTypeNode:
                        return ResolveType(astTypeNode);

                    case AstAssign astAssign:
                        // An assignment must NOT rebind the name in the current scope (studio-096).
                        // It resolves its target to the single existing declaration and leaves the
                        // binding alone. Rebinding it to this Assignment (an Expression, not a
                        // DefSymbol) meant a later GetValue from a more-deeply-nested loop body found
                        // the Assignment instead of the VariableDef and failed with "Could not
                        // properly resolve symbol" — which is exactly why a var written at two
                        // loop-nesting depths broke. Shadowing (a nested `var d`) still goes through
                        // the AstVarDef case, which binds a fresh VariableDef, so it is unaffected.
                        var target = ResolveExpr(astAssign.Var);
                        if (target is VariableRefSymbol { Def: { IsReadOnly: true } })
                            LogResolutionError($"The foreach variable {astAssign.Var.Text} cannot be assigned", astAssign);
                        return new Assignment(target, ResolveExpr(astAssign.Value));

                    case AstBlock astBlock:
                        {
                            // TODO: the value bindings scope should be in a "using" block.
                            ValueBindingsScope = ValueBindingsScope.Push();
                            var r = new BlockStatement(
                                astBlock.Statements.Select(Resolve).ToArray());
                            ValueBindingsScope = ValueBindingsScope.Pop();
                            return r;
                        }
                
                    case AstMulti astMulti:
                        {
                            if (astMulti.Nodes.Count == 0)
                                return null;
                            if (astMulti.Nodes.Count > 1)
                            {
                                return new MultiStatement(
                                    astMulti.Nodes.Select(Resolve).ToArray()
                                );
                            }

                            return Resolve(astMulti.Nodes[0]);
                        }

                    case AstParenthesized astParenthesized:
                        return Resolve(astParenthesized.Inner);

                    case AstReturn astReturn:
                        return new ReturnStatement(Resolve(astReturn.Value));

                    case AstConditional astConditional:
                        return Scoped(() => new ConditionalExpression(
                            ResolveExpr(astConditional.Condition),
                            ResolveExpr(astConditional.IfTrue),
                            ResolveExpr(astConditional.IfFalse)));

                    case AstIfStatement astIf:
                        return new IfStatement(
                            ResolveExpr(astIf.Condition),
                            Resolve(astIf.IfTrue),
                            Resolve(astIf.IfFalse));

                    case AstConstant astConstant1:
                        return new Literal(astConstant1.TypeEnum, astConstant1.Value);

                    case AstExpressionStatement astExpressionStatement:
                        return Scoped(() => new ExpressionStatement(
                            ResolveExpr(astExpressionStatement.Expression)));

                    case AstIdentifier astIdentifier:
                        return GetValue(astIdentifier.Text, astIdentifier);

                    case AstInvoke astInvoke:
                        return ResolveFunctionCall(astInvoke);

                    case AstNew astNew:
                        return NewExpression(astNew);

                    case AstLambda astLambda:
                    {
                        var outerScope = ValueBindingsScope;
                            ValueBindingsScope = ValueBindingsScope.Push();
                            var ps = astLambda.Parameters.Select(Resolve).ToArray();
                            // A lambda body is usually an expression (`i => expr`), but Plato also
                            // allows a compound-statement body (`i => { var x = ..; return ..; }`).
                            // ResolveExpr rejects a statement, so bind a block body with Resolve
                            // (FunctionDef.Body is a Symbol, exactly as for a normal block-bodied
                            // function). Expression bodies keep the ResolveExpr path unchanged.
                            var body = astLambda.Body is AstBlock
                                ? Resolve(astLambda.Body)
                                : (Symbol)ResolveExpr(astLambda.Body);
                            var r = new Lambda(new FunctionDef(outerScope, $"_lambda_{System.Threading.Interlocked.Increment(ref NextLambdaId) - 1}", null, 
                                CreateLambdaType(ps.Length), body, ps));
                            ValueBindingsScope = ValueBindingsScope.Pop();
                            return r;
                        }

                    case AstVarDef astVarDef:
                        return BindValue(astVarDef.Name,
                            new VariableDef(ValueBindingsScope, astVarDef.Name, ResolveType(astVarDef.Type), ResolveExpr(astVarDef.Value)));

                    case AstForEach forEach:
                        return ResolveForEach(forEach);

                    case AstLoop astLoop:
                        return new LoopStatement(Resolve(astLoop.Condition), Resolve(astLoop.Body));

                    case AstBinaryOp astBinaryOp:
                        return InternalResolve(astBinaryOp.ToInvocation());

                    case AstArrayLiteral astArray:
                        return new ArrayLiteral(astArray.Nodes.Select(ResolveExpr).ToArray());

                    case AstMatch astMatch:
                        return ResolveMatch(astMatch);
                }

                LogResolutionError($"Node can't be evaluated", node);
                return null;
            }
            catch (Exception e)
            {
                LogResolutionError($"Exception occurred {e}", node);
                return null;
            }
        }

        // Unique also when several compilations resolve at once (the warm law server).
        public static int NextLambdaId = 0;

        /// <summary>Phase times of <see cref="CreateTypeDefs"/> (profiling; TKT-1261). The owner may share its own log.</summary>
        public Utilities.PhaseLog Phases { get; set; } = new Utilities.PhaseLog();

        /// <summary>Time spent resolving the parameters and bodies of each type's or library's methods, in
        /// declaration order (profiling; TKT-1261).</summary>
        public List<(TypeDef Type, double Ms)> BodyResolveTimes { get; } = new List<(TypeDef Type, double Ms)>();

        public IEnumerable<TypeDef> CreateTypeDefs(IEnumerable<AstTypeDeclaration> types)
        {
            _rootValueScope = ValueBindingsScope;
            _rootTypeScope = TypeBindingsScope;

            // First, we bind the libraries 
            foreach (var astTypeDeclaration in types)
            {
                if (astTypeDeclaration.Kind == TypeKind.Library)
                {
                    var typeDef = new TypeDef(TypeBindingsScope, astTypeDeclaration.Kind, astTypeDeclaration.Name);
                    typeDef.Doc = DocComment.Extract(astTypeDeclaration);
                    SymbolsToNodes.Add(typeDef, astTypeDeclaration);
                    BindType(typeDef);
                    TypeDefs.Add(typeDef);
                }
            }

            // Now we bind the types (might be overlap in names)
            foreach (var astTypeDeclaration in types)
            {
                if (astTypeDeclaration.Kind != TypeKind.Library)
                {
                    var typeDef = new TypeDef(TypeBindingsScope, astTypeDeclaration.Kind, astTypeDeclaration.Name);
                    typeDef.Doc = DocComment.Extract(astTypeDeclaration);

                    // Affine-type modifier (roadmap Phase 6): only the intrinsic builder
                    // types may be declared unique. Hard-reject anything else: the error
                    // halts compilation (SymbolFactory.Errors is checked by Compilation).
                    typeDef.IsUnique = astTypeDeclaration.IsUnique;

                    // Primitive-type keyword (plato-367): recorded, nothing else changes.
                    typeDef.IsPrimitiveDeclaration = astTypeDeclaration.IsPrimitiveDeclaration;

                    // "sealed by F, G" (TKT-444); the names are checked in CheckSealedBy, once every
                    // function exists.
                    typeDef.SealedBy.AddRange(astTypeDeclaration.SealedBy.Select(f => f.Text));

                    if (typeDef.IsUnique && !UniqueTypes.IsUniqueTypeName(typeDef.Name))
                        LogResolutionError(
                            $"The 'unique' modifier is not allowed on type '{typeDef.Name}': only the intrinsic " +
                            $"builder types ({string.Join(", ", UniqueTypes.Names)}) may be declared unique",
                            astTypeDeclaration);

                    SymbolsToNodes.Add(typeDef, astTypeDeclaration);
                    BindType(typeDef);
                    TypeDefs.Add(typeDef);

                    // Sum types (wave-2) get per-case factories, not a product constructor.
                    if (astTypeDeclaration.Kind == TypeKind.ConcreteType && astTypeDeclaration.Cases.Count == 0)
                    {
                        // Add a global constructor function
                        var ctor = new FunctionDef(ValueBindingsScope, typeDef.Name, typeDef,
                            typeDef.ToTypeExpression(), null,
                            typeDef.Fields.Select((f, i) => new ParameterDef(ValueBindingsScope, f.Name, f.Type, i))
                                .ToArray());
                        AddCompilerGeneratedFunction(typeDef, ctor);
                    }
                }
            }

            BindType(SelfType.Instance);
            Phases.Mark("resolve: declare type and library names");

            foreach (var typeDef in TypeDefs)
            {
                var astTypeDeclaration = SymbolsToNodes[typeDef] as AstTypeDeclaration;
                TypeBindingsScope = TypeBindingsScope.Push();
                        
                var typeParameterDefs = new List<TypeParameterDef>();
                foreach (var tp in astTypeDeclaration.TypeParameters)
                {
                    var tpd = new TypeParameterDef(TypeBindingsScope, tp.Name);
                    SymbolsToNodes[tpd] = tp;
                    BindType(tpd.Name, tpd);
                    typeDef.TypeParameters.Add(tpd);
                    typeParameterDefs.Add(tpd);
                }

                // Declared bounds (plato-382) are resolved only once EVERY parameter of this
                // declaration is bound, because a bound may name a sibling parameter — as in
                // `IBounds<TValue, TDelta> where TValue: IDifference<TDelta>`. Bounds are matched to
                // their parameter by identifier TEXT: AstIdentifier has no value equality, so the
                // former node comparison never matched and every bound was silently discarded.
                foreach (var tpd in typeParameterDefs)
                    tpd.DeclareBounds(astTypeDeclaration.Constraints
                        .Where(c => c.Name.Text == tpd.Name)
                        .Select(c => ResolveType(c.Constraint)));

                foreach (var m in astTypeDeclaration.Members)
                {
                    if (m is AstFieldDeclaration fd)
                    {
                        var fDef = new FieldDef(ValueBindingsScope, typeDef, ResolveType(fd.Type), fd.Name.Text);
                        fDef.Doc = DocComment.Extract(fd);
                        typeDef.Fields.Add(fDef);
                        SymbolsToNodes.Add(fDef, fd);
                        CreateOrLookupGroupDefinition(fDef);
                    }
                    else if (m is AstMethodDeclaration md)
                    {
                        var mDef = new MethodDef(ValueBindingsScope, typeDef, ResolveType(md.Type), md.Name.Text);
                        mDef.Doc = DocComment.Extract(md);
                        typeDef.Methods.Add(mDef);
                        SymbolsToNodes.Add(mDef, md);
                        CreateOrLookupGroupDefinition(mDef);
                        if (!_declaredReturnTypes.TryGetValue((mDef.Name, md.Parameters.Count), out var returns))
                            _declaredReturnTypes[(mDef.Name, md.Parameters.Count)] = returns = new List<TypeExpression>();
                        returns.Add(mDef.Type);
                    }
                    else
                    {
                        LogResolutionError($"MemberDefSymbol not recognized", m);
                        return null;
                    }
                }

                // Sum-type cases (wave-2, plato-232): resolve each case's fields here, with the
                // type parameters (for a generic sum) in scope. Case-field names may repeat across
                // cases; the flattened struct disambiguates them by the "Case_" prefix.
                for (var ci = 0; ci < astTypeDeclaration.Cases.Count; ci++)
                {
                    var astCase = astTypeDeclaration.Cases[ci];
                    var fields = astCase.Fields
                        .Select(fd => new SumCaseField(astCase.Name.Text, fd.Name.Text, ResolveType(fd.Type)))
                        .ToList();
                    typeDef.Cases.Add(new SumCaseDef(astCase.Name.Text, ci, fields));
                }

                // Per-case static factories (wave-2): PathSegment2D.Move(p). Created HERE — before
                // any function body is resolved — so a qualified case-constructor call in any
                // library resolves regardless of declaration order. One per DISTINCT case name (a
                // duplicate is diagnosed CHK305; a second same-signature factory would trip
                // FunctionGroupDef.Validate).
                if (typeDef.IsSum)
                {
                    var seenCases = new HashSet<string>();
                    foreach (var caseDef in typeDef.Cases)
                    {
                        if (!seenCases.Add(caseDef.Name))
                            continue;
                        var ps = caseDef.Fields
                            .Select((f, i) => new ParameterDef(ValueBindingsScope, f.Name, f.Type, i))
                            .ToArray();
                        AddCompilerGeneratedFunction(typeDef,
                            new FunctionDef(ValueBindingsScope, caseDef.Name, typeDef,
                                typeDef.ToTypeExpression(), null, ps));
                    }

                    // Structural equality (stdlib-402): the tagged struct the writer emits
                    // defines Equals/NotEquals, so declare both here and `a == b` between two
                    // sum values resolves like any overload. Skipped in a self-contained
                    // fixture that declares no Boolean.
                    var booleanType = GetTypeDefinition("Boolean")?.ToTypeExpression();
                    if (booleanType != null)
                    {
                        foreach (var eqName in new[] { "Equals", "NotEquals" })
                            AddCompilerGeneratedFunction(typeDef,
                                new FunctionDef(ValueBindingsScope, eqName, typeDef, booleanType, null,
                                    new ParameterDef(ValueBindingsScope, "a", typeDef.ToTypeExpression(), 0),
                                    new ParameterDef(ValueBindingsScope, "b", typeDef.ToTypeExpression(), 1)));
                    }
                }

                TypeBindingsScope = TypeBindingsScope.Pop();
            }

            Phases.Mark("resolve: type parameters, fields, method signatures, sum cases");

            // For each type 
            foreach (var typeDef in TypeDefs)
            {
                var bodyStart = System.Diagnostics.Stopwatch.GetTimestamp();
                ValueBindingsScope = ValueBindingsScope.Push();
                TypeBindingsScope = TypeBindingsScope.Push();

                foreach (var tpd in typeDef.TypeParameters)
                    BindType(tpd.Name, tpd);
                
                var astTypeDecl = SymbolsToNodes[typeDef] as AstTypeDeclaration;

                // Resolve the inherits and implemented type declarations
                foreach (var inheritedType in astTypeDecl.Inherits)
                {
                    if (inheritedType == null)
                        throw new Exception($"Null inherited type declaration in {typeDef}");
                    typeDef.Inherits.Add(ResolveType(inheritedType));
                }

                foreach (var implementedType in astTypeDecl.Implements)
                {
                    if (implementedType == null)
                        throw new Exception($"Null implemented type declaration in {typeDef}");
                    typeDef.Implements.Add(ResolveType(implementedType));
                }

                // For each method in the type create a function, and add it to a function group 
                foreach (var m in typeDef.Methods)
                {
                    // Create the function 

                    // NOTE: I haven't really tested whether this makes sense. 
                    // It looks like we are creating a new scope for each function here,
                    // I have a hard time understanding how that would work for constructors. 

                    ValueBindingsScope = ValueBindingsScope.Push();
                    var location = SymbolsToNodes[m] as AstMethodDeclaration;
                    if (location == null) throw new Exception($"Missing AstMethodDeclaration at {location}");
                    var list = new List<ParameterDef>();
                    foreach (var p in location.Parameters)
                    {
                        var pValue = Resolve(p);
                        list.Add(pValue);
                    }

                    var body = Resolve(location.Body);
                    if (body == null && location.Body != null)
                    {
                        LogResolutionError("Unexpected missing body", location.Body);
                        continue;
                    }

                    
                    var f = new FunctionDef(ValueBindingsScope, m.Name, typeDef, m.Type, body, list.ToArray());

                    // Bounds this function DECLARES on its own signature variables (plato-393):
                    // `DeCasteljau(xs: Array<$T>, t: Number): $T where $T: Interpolatable`. Resolved
                    // here, where the owner's type parameters are in scope; the target is kept as
                    // WRITTEN ($T), because that is the name the checker's substitution uses. A
                    // target naming nothing in the signature is reported by LINT002, not dropped
                    // silently.
                    foreach (var c in location.Constraints)
                    {
                        var bound = ResolveType(c.Constraint);
                        if (bound != null)
                            f.DeclareBound(new DeclaredFunctionBound(c.Name.Text, bound));
                    }

                    Debug.Assert(m.Function == null);
                    m.Function = f;

                    AddToGroupDefinition(f);
                        
                    // Check if this is a static method, but not on a library. 
                    if (!typeDef.IsLibrary() && f.Parameters.Count == 0)
                    {
                        Verifier.Assert(list.Count == 0);

                        // We create a second version of the function that accepts a member of the given type
                        // This is something that C# does not support, but is convenient in generic code. (e.g., x += x.One). 
                        
                        // TEMP:
                        //var f2 = new FunctionDefinition(m.Name, typeDef, m.Type, body, new ParameterDefinition("_", typeDef.ToTypeExpression()));
                        //AddCompilerGeneratedFunction(typeDef, f2);
                    }

                    ValueBindingsScope = ValueBindingsScope.Pop();
                }

                // For each field take the function, and add it to the function group 
                foreach (var f in typeDef.Fields)
                {
                    AddToGroupDefinition(f.Function);
                }

                // If there is at least one field, add a constructor function
                if (typeDef.Fields.Count > 0)
                {
                    var ctor = new FunctionDef(ValueBindingsScope, typeDef.Name, typeDef, typeDef.ToTypeExpression(), null,
                        typeDef.Fields.Select((f, i) => new ParameterDef(ValueBindingsScope, f.Name, f.Type, i)).ToArray());
                    AddCompilerGeneratedFunction(typeDef, ctor);
                }

                // If there is exactly one field, add a "ToX" implicit cast function for that field 
                if (typeDef.Fields.Count == 1)
                {
                    var field = typeDef.Fields[0];
                    var cast = new FunctionDef(ValueBindingsScope, field.Type.Name, typeDef, field.Type, null,
                        new ParameterDef(ValueBindingsScope, "arg", typeDef.ToTypeExpression(), 0));
                    AddCompilerGeneratedFunction(typeDef, cast);
                }

                // If there are more than one fields, Add a tuple constructor and a ToTuple implicit cast function.
                // Guard on the TupleN type existing: the production stdlib always declares Tuple2..Tuple10,
                // but a self-contained fixture (e.g. plato-test-sum) may declare a multi-field product type
                // without them — skip the tuple ctor there rather than crash.
                if (typeDef.Fields.Count > 1 && GetTypeDefinition($"Tuple{typeDef.Fields.Count}") != null)
                {
                    var tupleType = CreateTuple(typeDef.Fields.Select(f => f.Type).ToArray());
                    var ctor = new FunctionDef(ValueBindingsScope, typeDef.Name, typeDef, typeDef.ToTypeExpression(), null, 
                        new ParameterDef(ValueBindingsScope, "arg", tupleType, 0));
                    AddCompilerGeneratedFunction(typeDef, ctor);

                    /*
                    TODO: not sure what to do here. Is it really required?  
                    var tupleCast = new FunctionDef(ValueBindingsScope, "Tuple", typeDef, tupleType, null, 
                        new ParameterDef(ValueBindingsScope, "self", typeDef.ToTypeExpression(), 0));
                    AddCompilerGeneratedFunction(typeDef, tupleCast);
                    */
                }

                ValueBindingsScope = ValueBindingsScope.Pop();
                TypeBindingsScope = TypeBindingsScope.Pop();
                BodyResolveTimes.Add((typeDef, (System.Diagnostics.Stopwatch.GetTimestamp() - bodyStart) * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            }
            Phases.Mark("resolve: inherits, parameters, bodies, function groups");

            CheckSealedBy();
            Phases.Mark("resolve: sealed-by check");

            CheckConstructorDuplicates();
            Phases.Mark("resolve: constructor-duplicate check");
            return TypeDefs;
        }

        // The scopes CreateTypeDefs started from: every type and library name, and every function group that
        // exists before the first body is resolved. Bodies bind nothing in them.
        private Scope _rootValueScope;
        private Scope _rootTypeScope;

        /// <summary>Resolves again the bodies of one type or library from an edited declaration whose signatures
        /// are those of the declaration it replaces (the caller has compared them: <see cref="DeclarationShape"/>),
        /// and swaps each into its existing function (TKT-1273). The declaration's symbols keep their identity and
        /// take the new syntax nodes and doc comments. Each body is resolved in the scopes CreateTypeDefs gave it:
        /// the root names, the type's parameters, the function's own parameters, and function groups as they
        /// stood when the function joined its group. Returns the bodied functions, or null when a resolution
        /// error was logged or a count did not match; the factory is then in an unknown state and its
        /// compilation must be discarded.</summary>
        public IReadOnlyList<FunctionDef> ReplaceBodies(TypeDef typeDef, AstTypeDeclaration declaration)
        {
            var errors = Errors.Count;
            if (declaration.TypeParameters.Count != typeDef.TypeParameters.Count)
                return null;
            var fields = declaration.Members.OfType<AstFieldDeclaration>().ToList();
            var methods = declaration.Members.OfType<AstMethodDeclaration>().ToList();
            if (fields.Count != typeDef.Fields.Count || methods.Count != typeDef.Methods.Count)
                return null;

            ForgetNodesOfBodies(typeDef);
            SymbolsToNodes[typeDef] = declaration;
            typeDef.Doc = DocComment.Extract(declaration);
            for (var i = 0; i < fields.Count; i++)
            {
                SymbolsToNodes[typeDef.Fields[i]] = fields[i];
                typeDef.Fields[i].Doc = DocComment.Extract(fields[i]);
            }

            var outerValues = ValueBindingsScope;
            var outerTypes = TypeBindingsScope;
            var replaced = new List<FunctionDef>();
            try
            {
                ValueBindingsScope = _rootValueScope.Push();
                TypeBindingsScope = _rootTypeScope.Push();
                for (var i = 0; i < typeDef.TypeParameters.Count; i++)
                {
                    var tpd = typeDef.TypeParameters[i];
                    SymbolsToNodes[tpd] = declaration.TypeParameters[i];
                    BindType(tpd.Name, tpd);
                }

                for (var i = 0; i < methods.Count; i++)
                {
                    var m = typeDef.Methods[i];
                    var f = m.Function;
                    var location = methods[i];
                    if (f == null || location.Parameters.Count != f.Parameters.Count || (location.Body == null) != (f.Body == null))
                        return null;
                    SymbolsToNodes[m] = location;
                    m.Doc = DocComment.Extract(location);

                    ValueBindingsScope = ValueBindingsScope.Push();
                    for (var j = 0; j < f.Parameters.Count; j++)
                    {
                        BindValue(f.Parameters[j].Name, f.Parameters[j]);
                        SymbolsToNodes[f.Parameters[j]] = location.Parameters[j];
                    }
                    _groupHorizon = f.GroupJoinOrder;
                    var body = Resolve(location.Body);
                    _groupHorizon = int.MaxValue;
                    ValueBindingsScope = ValueBindingsScope.Pop();

                    if (Errors.Count != errors || (body == null && location.Body != null))
                        return null;
                    if (body != null)
                    {
                        f.ReplaceBody(body);
                        replaced.Add(f);
                    }
                }
                return replaced;
            }
            finally
            {
                _groupHorizon = int.MaxValue;
                ValueBindingsScope = outerValues;
                TypeBindingsScope = outerTypes;
            }
        }

        // Type expressions compare by value, so one key serves every occurrence of a type in the program and
        // stays; every other symbol of a body is its own key.
        private void ForgetNodesOfBodies(TypeDef typeDef)
        {
            foreach (var m in typeDef.Methods)
                if (m.Function?.Body != null)
                    foreach (var s in m.Function.Body.GetSymbolTree())
                        if (!(s is TypeExpression))
                            SymbolsToNodes.Remove(s);
        }

        /// <summary>Every name in a "sealed by" clause must be a function that returns the sealed type
        /// (TKT-444): a name that is not would leave the type with fewer constructors than its
        /// declaration says, silently. Halts compilation like any resolution error.</summary>
        private void CheckSealedBy()
        {
            var functions = TypeDefs.SelectMany(td => td.Functions).ToList();
            foreach (var typeDef in TypeDefs.Where(td => td.IsSealed))
                foreach (var name in typeDef.SealedBy.Where(n => !functions.Any(f => f.Name == n && f.ReturnType?.Def == typeDef)))
                    LogResolutionError(
                        $"Type '{typeDef.Name}' is sealed by '{name}', but no function named '{name}' returns '{typeDef.Name}'",
                        SymbolsToNodes[typeDef]);
        }

        /// <summary>A function that takes what its type's constructor takes would hide the constructor
        /// (<see cref="ConstructorDuplicates"/>). Halts compilation like any resolution error.</summary>
        private void CheckConstructorDuplicates()
        {
            foreach (var (function, type) in ConstructorDuplicates.Find(TypeDefs))
                LogResolutionError(
                    $"Function '{function.Name}({string.Join(", ", function.Parameters.Select(p => p.Type))})' has the same name and " +
                    $"argument types as the constructor of type '{type.Name}'; delete it to use the constructor, or give it another name",
                    SymbolsToNodes[function.OwnerType.Methods.First(m => m.Function == function)]);
        }

        public void AddCompilerGeneratedFunction(TypeDef typeDef, FunctionDef f)
        {
            typeDef.CompilerGeneratedFunctions.Add(f);
            AddToGroupDefinitionAndCreateIfNeeded(f);
        }
        
        public T Scoped<T>(Func<T> f) where T : Symbol
        {
            ValueBindingsScope = ValueBindingsScope.Push();
            var r = f();
            ValueBindingsScope = ValueBindingsScope.Pop();
            return r;
        }

        public TypeExpression GetTypeExpression(string name)
            => GetTypeDefinition(name).ToTypeExpression();

        public TypeExpression CreateTuple(params TypeExpression[] args)
            => args.Length > 10 
                ? throw new Exception("Only tuples up to 10 fields are supported, update here and 'std.primitive.types.plato' if you want more")
                : new TypeExpression(GetTypeDefinition($"Tuple{args.Length}"), args);

        public TypeExpression CreateLambdaType(int args)
        {
            var typeArgs = Enumerable.Range(0, args + 1).Select(i => TypeExpression.CreateTypeVar(TypeBindingsScope, $"$T{i}")).ToArray();
            return new TypeExpression(GetTypeDefinition($"Function{args}"), typeArgs);
        }

        public TypeExpression CreateAny()
            => GetTypeExpression("Any");
    }
}
