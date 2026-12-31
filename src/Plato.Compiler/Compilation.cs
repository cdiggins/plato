// Coordinates symbol binding, declaration analysis, and shared compilation state for syntax trees.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Analysis;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Logging;
using Ara3D.Utils;
using Ara3D.Parakeet;
using Ara3D.Geometry.Compiler.Types;
using FunctionAnalysis = Ara3D.Geometry.Compiler.Types.FunctionAnalysis;
using FunctionGroupCallAnalysis = Ara3D.Geometry.Compiler.Types.FunctionGroupCallAnalysis;
using ReifiedFunction = Ara3D.Geometry.Compiler.Types.ReifiedFunction;
using ReifiedType = Ara3D.Geometry.Compiler.Types.ReifiedType;
using TypeRelation = Ara3D.Geometry.Compiler.Types.TypeRelation;
using TypeRelations = Ara3D.Geometry.Compiler.Types.TypeRelations;

namespace Ara3D.Geometry.Compiler
{
    public class Compilation
    {
        public Compilation(ILogger logger, IEnumerable<AstNode> trees)
        {
            Logger = logger;
            _typeCheckResults = CheckOnFirstUse();

            Log("Creating compiler");
            CompletedCompilation = false;
            _trees = trees.ToList();

            if (Trees.Count == 0)
            {
                InternalErrors.Add("No syntax trees were provided to compile");
                Log("No nodes provided");
                return;
            }

            Log("Gathering type declarations");
            _typeDeclarations.AddRange(Trees.SelectMany(tree => tree.GetAllTypes()));
            Phases.Mark("gather type declarations (walk of every syntax tree)");
            
            try
            {
                Log("Creating symbol resolver");
                SymbolFactory = new SymbolFactory(Logger) { Phases = Phases };

                try
                {
                    Log("Creating type definitions");
                    var typeDefs = SymbolFactory.CreateTypeDefs(TypeDeclarations);

                    foreach (var td in typeDefs)
                    {
                        try
                        {
                            if (td.IsLibrary())
                            {
                                LibraryDefinitionsByName.Add(td.Name, td);
                            }
                            else
                            {
                                TypeDefinitionsByName.Add(td.Name, td);
                            }
                        }
                        catch (Exception e)
                        {
                            LogSymbolError($"Failed to store type definition {td.Name} for reason {e}.", td);
                            SymbolFactory.LogResolutionError(
                                $"Duplicate type or library definition: {td.Name}.", GetAstNode(td));
                        }
                    }
                }
                finally
                {
                    LogResolutionErrors(SymbolFactory.Errors);
                    Log($"Found {SymbolFactory.Errors.Count} symbol resolution errors");
                }

                if (SymbolFactory.Errors.Count > 0)
                {
                    InternalErrors.Add($"Halted after {SymbolFactory.Errors.Count} symbol resolution error(s); "
                        + "see SymbolFactory.Errors for the details");
                    Log("Halting further computation");
                    return;
                }

                Phases.Mark("store type definitions by name");
                Log("Gathering function definitions");
                FunctionDefinitions = TypeDefinitions.SelectMany(td => td.Functions)
                    .Concat(LibraryDefinitionsByName.Values.SelectMany(ld => ld.Functions))
                    .ToList();
                Log($"Found {FunctionDefinitions.Count} functions");
                _overloads = new Lazy<Checking.OverloadChoice>(() => new Checking.OverloadChoice(FunctionDefinitions));

                Phases.Mark("gather function definitions");
                Log("Checking semantics");
                CheckSemantics();
                Phases.Mark("check semantics (unresolved references, unused parameters)");

                Log("Creating Reified Types");
                ReifiedTypes = TypeDefinitions.Where(td => td.IsConcrete())
                    .ToDictionary(td => td.Name, td => new ReifiedType(td));

                Phases.Mark("reified types (functions of each concrete type's interfaces)");
                Log($"Found {ReifiedTypes.Count} types");
                Log($"Created a total of {ReifiedTypes.Values.Sum(rt => rt.Functions.Count)} reified functions");

                Log("Adding library functions to reified types");
                AddLibraryFunctionsToReifiedTypes();
                Phases.Mark("library functions onto reified types");

                Log("Grouping Reified functions by name for faster type resolution");
                ReifiedFunctionsByName = ReifiedTypes.Values.SelectMany(rt => rt.Functions)
                    .ToDictionaryOfLists(rf => rf.Name);
                Phases.Mark("group reified functions by name");

                // Libraries and ConcreteTypes are the code writers' and the linter's tables, built
                // on first use (see their properties): the interpreter and the type checker never
                // read them.
                _libraries = new Lazy<LibraryFunctions>(() => new LibraryFunctions(this));
                _concreteTypes = new Lazy<IReadOnlyList<ConcreteType>>(ComputeConcreteTypes);

                Log("Computing the type relations");
                TypeRelations = new TypeRelations(this);                    
                Phases.Mark("type relations (conversions and casts)");

                //Log("Generating Visual Syntax Graphs");
                //Graphs.Clear();
                //foreach (var f in Functions) 
                //    Graphs.Add(new VsgBuilder().ToVsg(f));

                Log("Outputting errors and warnings");
                foreach (var se in SemanticErrors)
                    Log("Semantic Error   : " + se);
                foreach (var ie in InternalErrors)
                    Log("Internal Errors  : " + ie);
                if (DisplayWarnings)
                    foreach (var sw in SemanticWarnings)
                        Log("Semantic Warning : " + sw);

                CompletedCompilation = true;

                Log("Creating function analysis");
                var sb = new StringBuilder();
                foreach (var fd in FunctionDefinitions)
                    GetOrComputeFunctionAnalysis(fd);
                Phases.Mark("function analyses");

                Logger.Log(sb.ToString());

            }
            catch (AstException ae)
            {
                LogInternalError(ae, $"at {ae.Node}");
            }
            catch (Exception e)
            {
                LogInternalError(e);
            }
        }

        /// <summary>
        /// Records a caught exception as an internal error. A failed compilation must never be
        /// silent: <see cref="CompletedCompilation"/> being false always implies at least one
        /// entry in <see cref="InternalErrors"/>, which is where callers and fixtures look.
        /// Logging alone is not reporting.
        /// </summary>
        public void LogInternalError(Exception e, string context = null)
        {
            var where = string.IsNullOrEmpty(context) ? "" : $" {context}";
            var message = $"{e.GetType().Name} caught{where}: {e.Message}{Environment.NewLine}{e.StackTrace}";
            InternalErrors.Add(message);
            Logger.LogError(message);
        }

        /// <summary>Elapsed time of each constructor phase, in order (profiling; TKT-1261).</summary>
        public Utilities.PhaseLog Phases { get; } = new Utilities.PhaseLog();

        public readonly bool DisplayWarnings = false;
        public ILogger Logger { get; }
        public bool CompletedCompilation { get; }
        public IReadOnlyList<AstNode> Trees => _trees;
        private readonly List<AstNode> _trees;
        public SymbolFactory SymbolFactory { get; }
        public IReadOnlyList<AstTypeDeclaration> TypeDeclarations => _typeDeclarations;
        private readonly List<AstTypeDeclaration> _typeDeclarations = new List<AstTypeDeclaration>();
        public TypeRelations TypeRelations { get; }

        public IDictionary<FunctionDef, FunctionAnalysis> FunctionAnalyses { get; } = new Dictionary<FunctionDef, FunctionAnalysis>();
        public IDictionary<FunctionCall, FunctionGroupCallAnalysis> FunctionGroupCallAnalyses { get; } = new Dictionary<FunctionCall, FunctionGroupCallAnalysis>();

        // Normalized (canonical) form of every function body, produced by Checking.Normalizer.
        // This is an ADDITIVE artifact consumed by the type-checker passes (constrain/solve).
        // It is computed lazily and is NOT read by any code-generation backend, so generated
        // output stays byte-identical. See docs "Compiler pipeline" section in the README.
        private Dictionary<FunctionDef, FunctionDef> _normalizedFunctions;

        // The eta-expansion numbers each function took when NormalizedFunctions normalized the program in
        // definition order: one normalizer numbers them across the whole program, and a type error prints them
        // ($Eta3_0), so ReplaceBodies must give a replaced body the numbers a whole compilation would.
        private Dictionary<FunctionDef, (int First, int Count)> _etaIds;

        public IReadOnlyDictionary<FunctionDef, FunctionDef> NormalizedFunctions
        {
            get
            {
                // TKT-1209: the type checker's worker threads read this; it is filled in a local and published once
                // complete, so no reader ever sees a dictionary another thread is still adding to.
                var published = System.Threading.Volatile.Read(ref _normalizedFunctions);
                if (published != null)
                    return published;
                var normalizer = new Checking.Normalizer();
                var built = new Dictionary<FunctionDef, FunctionDef>();
                var etaIds = new Dictionary<FunctionDef, (int First, int Count)>();
                foreach (var fd in FunctionDefinitions ?? Enumerable.Empty<FunctionDef>())
                {
                    var first = normalizer.NextEtaId;
                    built[fd] = normalizer.NormalizeFunction(fd);
                    etaIds[fd] = (first, normalizer.NextEtaId - first);
                }
                // Equal whichever thread built it: the numbering is a function of the bodies in definition order.
                System.Threading.Volatile.Write(ref _etaIds, etaIds);
                return System.Threading.Interlocked.CompareExchange(ref _normalizedFunctions, built, null) ?? built;
            }
        }

        /// <summary>The normalized body of a function (falls back to normalizing on demand).</summary>
        public FunctionDef GetNormalizedFunction(FunctionDef fd)
            => NormalizedFunctions.TryGetValue(fd, out var n)
                ? n
                : new Checking.Normalizer().NormalizeFunction(fd);

        private Lazy<IReadOnlyList<Checking.TypeCheckResult>> _typeCheckResults;

        /// <summary>The type check of every bodied function, in definition order, made on first use and kept until
        /// <see cref="TakeTypeCheckResults"/>: the step that reports type errors before a code writer runs reads it here, and
        /// the writer's elaboration takes the same results. A caller that wants only the errors, or a few functions, uses a
        /// <see cref="Checking.TypeChecker"/> and keeps nothing.</summary>
        public IReadOnlyList<Checking.TypeCheckResult> TypeCheckResults => _typeCheckResults.Value;

        /// <summary><see cref="TypeCheckResults"/> for their last reader: this compilation lets go of them, since the solvers
        /// of a large program are most of its memory, and a later reader has the program checked again.</summary>
        public IReadOnlyList<Checking.TypeCheckResult> TakeTypeCheckResults()
        {
            var results = _typeCheckResults.Value;
            _typeCheckResults = CheckOnFirstUse();
            return results;
        }

        private Lazy<IReadOnlyList<Checking.TypeCheckResult>> CheckOnFirstUse()
            => new Lazy<IReadOnlyList<Checking.TypeCheckResult>>(() => new Checking.TypeChecker(this).CheckAll());

        public IEnumerable<ReifiedFunction> ReifiedFunctions =>
            ReifiedFunctionsByName.SelectMany(kv => kv.Value);

        public IEnumerable<TypeDef> AllTypeAndLibraryDefinitions => TypeDefinitions
            .Concat(LibraryDefinitionsByName.Values);

        public Dictionary<string, TypeDef> TypeDefinitionsByName { get; } = new Dictionary<string, TypeDef>();
        public Dictionary<string, TypeDef> LibraryDefinitionsByName { get; } = new Dictionary<string, TypeDef>();
        public IReadOnlyList<FunctionDef> FunctionDefinitions { get; }
        
        public IEnumerable<TypeDef> TypeDefinitions => TypeDefinitionsByName.Values;
        public IEnumerable<Symbol> Symbols => SymbolFactory.SymbolsToNodes.Keys.OrderBy(s => s.Id);

        public Dictionary<string, ReifiedType> ReifiedTypes { get; }
        public Dictionary<string, List<ReifiedFunction>> ReifiedFunctionsByName { get; }

        private readonly Lazy<Checking.OverloadChoice> _overloads;

        /// <summary>Which function a call runs once the types of its arguments are known. Null before the functions are.</summary>
        public Checking.OverloadChoice Overloads => _overloads?.Value;

        public List<string> SemanticErrors { get; } = new List<string>();
        public List<string> SemanticWarnings { get; } = new List<string>();
        public List<string> InternalErrors { get; } = new List<string>();

        public IEnumerable<string> Diagnostics => SemanticWarnings.Select(w => $"[WARNING] {w}")
            .Concat(SemanticErrors.Select(e => $"[ERROR] {e}"))
            .Concat(InternalErrors.Select(i => $"[INTERNAL ERROR] {i}"));

        // The per-type tables of the code writers and the linter. They cost about half of a large
        // compilation (about 5 s of 10 on the STEP library), and the interpreter, the type checker
        // and the law runner never read them, so they are built on first use instead of in the
        // constructor (TKT-331: a warm law run recompiles after every edit). A fault while building
        // them now surfaces from the writer or linter that asks, instead of marking the
        // compilation incomplete. Null when the
        // compilation stopped before reaching them.
        private Lazy<LibraryFunctions> _libraries;
        private Lazy<IReadOnlyList<ConcreteType>> _concreteTypes;

        public LibraryFunctions Libraries => _libraries?.Value;
        public IReadOnlyList<ConcreteType> ConcreteTypes => _concreteTypes?.Value;

        // Unique (affine) builder types (roadmap Phase 6) are intrinsic-backed and never emitted
        // as generated structs, so no ConcreteType analysis is built for them (their library
        // functions are body-less signatures whose single generic parameter would otherwise trip
        // the FunctionInstance type-variable machinery, which no generated code needs).
        private IReadOnlyList<ConcreteType> ComputeConcreteTypes()
            => GetConcreteTypes()
                .Where(td => !td.IsUnique)
                .Select(c => new ConcreteType(c, Libraries))
                .ToList();

        public FunctionAnalysis GetOrComputeFunctionAnalysis(FunctionDef fd)
        {
            if (FunctionAnalyses.TryGetValue(fd, out var analysis))
                return analysis;
            var fa = new FunctionAnalysis(this, fd);
            FunctionAnalyses.Add(fd, fa);
            return fa;
        }

        public FunctionGroupCallAnalysis GetOrComputeFunctionGroupCallAnalysis(FunctionAnalysis context, FunctionCall fc)
        {
            if (FunctionGroupCallAnalyses.TryGetValue(fc, out var analysis))
                return analysis;
            var r = new FunctionGroupCallAnalysis(context, fc);
            FunctionGroupCallAnalyses.Add(fc, r);
            return r;
        }

        public void AddLibraryFunctionsToReifiedTypes()
        {
            // The reified types implementing each receiver, by the receiver's text: IsImplementing reads names and
            // treats every type variable alike, so equal text gives equal answers, and most functions share a receiver.
            var implementers = new Dictionary<string, List<ReifiedType>>();
            // Experiment for TKT-1261 (off unless the variable is set): the checker and the interpreter read these
            // tables only through TypeRelations.ComputeCasts, which keeps one-parameter functions named after their
            // return type. With PLATO_PROFILE_CASTS_ONLY=1 only functions of that shape are stamped, to measure what
            // the rest of the cross product costs a law run. The code writers need all of it, so this is not a fix.
            var castsOnly = Environment.GetEnvironmentVariable("PLATO_PROFILE_CASTS_ONLY") == "1";
            foreach (var library in LibraryDefinitionsByName.Values)
            {
                foreach (var f in library.Functions)
                {
                    if (f.Parameters.Count == 0)
                        continue;
                    if (castsOnly && !(f.Parameters.Count == 1
                            && (f.Name == f.ReturnType?.Name || Equals(f.ReturnType, f.Parameters[0].Type))))
                        continue;

                    var firstParamType = f.Parameters[0].Type;

                    Verifier.AssertNotNull(firstParamType, $"First parameter type of {f}");

                    if (firstParamType.Def.IsConcrete())
                    {
                        var rt = ReifiedTypes[firstParamType.Name];

                        rt.AddConcreteTypeLibraryFunction(library, f);
                    }
                    else if (firstParamType.Def.IsInterface())
                    {
                        var key = firstParamType.ToString();
                        if (!implementers.TryGetValue(key, out var types))
                            implementers.Add(key, types = ReifiedTypes.Values.Where(rt => rt.Type.Implements(firstParamType)).ToList());
                        foreach (var rt in types)
                            rt.AddConceptLibraryFunction(library, f);
                    }
                    else
                    {
                        throw new Exception($"First parameter type in function {f} not a concrete type or interface");
                    }
                }
            }
        }
            
        // TODO: I have to make these more like Parser Errors 
        public void LogResolutionErrors(IEnumerable<ResolutionError> resolutionErrors)
        {
            foreach (var error in resolutionErrors)
            {
                Log($"Symbol resolution error: {error.Message}");
                LogPosition(error.Node);
            }
        }

        public void Log(string message)
            => Logger.Log(message);
        
        public static ParserTreeNode GetParserTreeNode(AstNode node)
            => !(node.Location is CstNode cstNode) 
                ? null : GetParserTreeNode(cstNode);

        public static ParserTreeNode GetParserTreeNode(CstNode node)
        {
            if (node == null) return null;
            if (node.Location is ParserTreeNode ptn)
                return ptn;
            return node.Children.Select(GetParserTreeNode).FirstOrDefault();
        }

        // How many entries of SemanticWarnings and SemanticErrors each function contributed, by its index in
        // FunctionDefinitions; the functions' entries come first in both lists, in that order, so a function
        // whose body is replaced can have exactly its own entries replaced (TryReplaceBodies).
        private int[] _warningCounts;
        private int[] _errorCounts;

        private static void FunctionSemantics(FunctionDef f, List<string> warnings, List<string> errors)
        {
            foreach (var p in f.Parameters)
                if (!p.GetParameterReferences(f).Any())
                    warnings.Add($"No references found to {p}");

            foreach (var r in f.Body.GetSymbolTree().OfType<RefSymbol>())
                if (r.Def == null)
                    errors.Add($"Could not resolve reference for {r}");

            if (f.IsPartiallyTyped())
                warnings.Add($"{f} is partially typed");
        }

        public void CheckSemantics()
        {
            _warningCounts = new int[FunctionDefinitions.Count];
            _errorCounts = new int[FunctionDefinitions.Count];
            for (var i = 0; i < FunctionDefinitions.Count; i++)
            {
                var (warnings, errors) = (SemanticWarnings.Count, SemanticErrors.Count);
                FunctionSemantics(FunctionDefinitions[i], SemanticWarnings, SemanticErrors);
                _warningCounts[i] = SemanticWarnings.Count - warnings;
                _errorCounts[i] = SemanticErrors.Count - errors;
            }

            foreach (var t in TypeDefinitions)
            {
                foreach (var t2 in t.Implements)
                {
                    if (t2 == null)
                        SemanticErrors.Add($"One of the implemented types of {t} was not resolved");
                    else if (t2.Def?.Kind != TypeKind.Interface)
                        SemanticErrors.Add($"Only interfaces can be implemented. Instead {t} implements {t2}");
                }

                foreach (var t2 in t.Inherits)
                {
                    if (t2 == null)
                        SemanticErrors.Add($"One of the inherited types of {t} was not resolved");
                    else if (t2.Def?.Kind != TypeKind.Interface)
                        InternalErrors.Add($"Only interfaces can be inherited. Instead {t} inherits {t2}");
                }
                    
                if (t.Kind == TypeKind.Interface)
                {
                    if (t.Implements.Count > 0)
                        InternalErrors.Add("Interfaces should not have implements clauses");
                    if (t.Fields.Count > 0)
                        InternalErrors.Add("Interfaces should not have fields");
                }
                else if (t.Kind == TypeKind.Library)
                {
                    if (t.Inherits.Count > 0)
                        InternalErrors.Add("Libraries should not be able to inherit");
                    if (t.Implements.Count > 0)
                        InternalErrors.Add("Libraries should not have implements clauses");
                    if (t.Fields.Count > 0)
                        InternalErrors.Add("Libraries should not have fields");
                }
                else if (t.Kind == TypeKind.ConcreteType)
                {
                    if (t.Inherits.Count > 0)
                        InternalErrors.Add("Types should not be able to inherit");
                    if (t.Methods.Count > 0)
                        InternalErrors.Add("Types should not have methods");
                }
            }
        }

        public TypeDef GetTypeDefinition(string name) 
            => TypeDefinitionsByName[name];
        
        /// <summary>Why the edit that turned one syntax tree of this compilation into another is more than a
        /// change of function bodies, comments and layout; null when it is no more than that, so
        /// <see cref="ReplaceBodies"/> applies (TKT-1273). Reads only; when in doubt it names a reason.</summary>
        public string BodyOnlyObstacle(AstNode oldTree, AstNode newTree)
        {
            if (!CompletedCompilation)
                return "the compilation did not complete";
            if (!_trees.Any(t => ReferenceEquals(t, oldTree)))
                return "the old tree is not part of this compilation";
            var before = DeclarationShape.OfTree(oldTree);
            var after = DeclarationShape.OfTree(newTree);
            if (before == null || after == null)
                return "a declaration has no source range to compare";
            if (before.Count != after.Count)
                return $"the file declared {before.Count} types and libraries and now declares {after.Count}";
            for (var i = 0; i < before.Count; i++)
                if (before[i] != after[i])
                    return $"declaration {i + 1} of the file changed outside its function bodies";
            return null;
        }

        /// <summary>Replaces one syntax tree by an edited one that <see cref="BodyOnlyObstacle"/> accepted: the
        /// file's types, libraries, functions and parameters keep their symbols, every bodied function of the file
        /// takes the body resolved from the new tree, and what this compilation derived from the old bodies is
        /// recomputed or dropped (semantic warnings and errors, function analyses, normalized bodies, the
        /// writers' lazy tables). Signature tables are untouched: the reified types, the library functions
        /// stamped onto them and the type relations read no body. Returns the functions whose bodies were
        /// replaced, for the holder of elaborated bodies and remembered calls to drop theirs; or null when the new
        /// bodies did not resolve or could not take the place of the old ones (<see cref="ReplaceBodiesObstacle"/>
        /// then says why), after which this compilation must not be used again.</summary>
        public IReadOnlyList<FunctionDef> ReplaceBodies(AstNode oldTree, AstNode newTree)
        {
            ReplaceBodiesObstacle = null;
            var oldDeclarations = oldTree.GetAllTypes().ToList();
            var newDeclarations = newTree.GetAllTypes().ToList();
            var treeIndex = _trees.FindIndex(t => ReferenceEquals(t, oldTree));
            var firstDeclaration = oldDeclarations.Count == 0 ? 0 : _typeDeclarations.FindIndex(d => ReferenceEquals(d, oldDeclarations[0]));
            if (treeIndex < 0 || firstDeclaration < 0 || oldDeclarations.Count != newDeclarations.Count)
                return null;

            var defsByDeclaration = new Dictionary<AstNode, TypeDef>(ReferenceEqualityComparer.Instance);
            foreach (var td in SymbolFactory.TypeDefs)
                if (SymbolFactory.SymbolsToNodes.TryGetValue(td, out var node))
                    defsByDeclaration[node] = td;

            var staleCalls = FunctionGroupCallAnalyses.Count == 0
                ? new List<FunctionCall>()
                : oldDeclarations.SelectMany(d => defsByDeclaration.TryGetValue(d, out var td) ? td.Methods : Enumerable.Empty<MethodDef>())
                    .SelectMany(m => m.Function?.Body.GetSymbolTree().OfType<FunctionCall>() ?? Enumerable.Empty<FunctionCall>())
                    .ToList();

            var replaced = new List<FunctionDef>();
            for (var i = 0; i < oldDeclarations.Count; i++)
            {
                if (!defsByDeclaration.TryGetValue(oldDeclarations[i], out var typeDef))
                    return null;
                var functions = SymbolFactory.ReplaceBodies(typeDef, newDeclarations[i]);
                if (functions == null)
                    return null;
                replaced.AddRange(functions);
            }

            _trees[treeIndex] = newTree;
            for (var i = 0; i < newDeclarations.Count; i++)
                _typeDeclarations[firstDeclaration + i] = newDeclarations[i];

            foreach (var call in staleCalls)
                FunctionGroupCallAnalyses.Remove(call);
            ReplaceSemantics(replaced);
            var normalized = System.Threading.Volatile.Read(ref _normalizedFunctions);
            var etaIds = System.Threading.Volatile.Read(ref _etaIds);
            foreach (var f in replaced)
            {
                FunctionAnalyses[f] = new FunctionAnalysis(this, f);
                if (normalized == null)
                    continue;
                if (etaIds == null || !etaIds.TryGetValue(f, out var ids))
                {
                    ReplaceBodiesObstacle = $"{f.Name} has no recorded eta-expansion numbers";
                    return null;
                }
                var normalizer = new Checking.Normalizer(ids.First);
                normalized[f] = normalizer.NormalizeFunction(f);
                if (normalizer.NextEtaId - ids.First != ids.Count)
                {
                    // Every later function of the program would be numbered differently by a whole compilation,
                    // and its type errors and elaborated body carry the numbers.
                    ReplaceBodiesObstacle = $"{f.Name} changed how many function groups it passes as values ({ids.Count} to {normalizer.NextEtaId - ids.First}), which renumbers the lambdas of later functions";
                    return null;
                }
            }
            _libraries = new Lazy<LibraryFunctions>(() => new LibraryFunctions(this));
            _concreteTypes = new Lazy<IReadOnlyList<ConcreteType>>(ComputeConcreteTypes);
            _typeCheckResults = CheckOnFirstUse();
            BodyReplacements++;
            return replaced;
        }

        /// <summary>How many times <see cref="ReplaceBodies"/> has succeeded on this compilation; zero for one
        /// that is exactly what its constructor built.</summary>
        public int BodyReplacements { get; private set; }

        /// <summary>Why the last <see cref="ReplaceBodies"/> returned null, when the reason is other than bodies
        /// that did not resolve: a body that changed its count of function groups passed as values, whose
        /// eta-expansions a whole compilation numbers across the program. Null otherwise.</summary>
        public string ReplaceBodiesObstacle { get; private set; }

        private void ReplaceSemantics(IReadOnlyList<FunctionDef> functions)
        {
            var indexOf = new Dictionary<FunctionDef, int>(ReferenceEqualityComparer.Instance);
            for (var i = 0; i < FunctionDefinitions.Count; i++)
                indexOf[FunctionDefinitions[i]] = i;
            foreach (var f in functions)
            {
                var index = indexOf[f];
                var warnings = new List<string>();
                var errors = new List<string>();
                FunctionSemantics(f, warnings, errors);
                Splice(SemanticWarnings, _warningCounts, index, warnings);
                Splice(SemanticErrors, _errorCounts, index, errors);
            }
        }

        private static void Splice(List<string> all, int[] counts, int index, List<string> own)
        {
            var offset = 0;
            for (var i = 0; i < index; i++)
                offset += counts[i];
            all.RemoveRange(offset, counts[index]);
            all.InsertRange(offset, own);
            counts[index] = own.Count;
        }

        public IEnumerable<TypeDef> GetConcreteTypes()
            => AllTypeAndLibraryDefinitions.Where(t => t.IsConcrete());

        public IEnumerable<TypeDef> GetImplementers(TypeExpression te)
            => AllTypeAndLibraryDefinitions.Where(t => t.IsConcrete() && t.Implements(te));

        public IEnumerable<TypeDef> GetConcepts()
            => AllTypeAndLibraryDefinitions.Where(t => t.IsInterface());

        public AstNode GetAstNode(Symbol symbol)
        {
            if (SymbolFactory.SymbolsToNodes.TryGetValue(symbol, out var node))
                return node;
            return null;
        }

        public void LogSymbolError(string message, Symbol symbol)
        {
            Logger.LogError(message);
            var node = GetAstNode(symbol);
            LogPosition(node);
        }

        public void LogPosition(ILocation location)
        {
            var range = location?.GetRange();

            var fileAndRange = range.ToFileAndRange();
            if (range != null)
            {
                Log(fileAndRange.ToString());
                Log(range.Begin?.CurrentLine);
                Log(range.Begin?.Indicator);
                Log(range.End.CurrentLine);
                Log(range.End.Indicator);
            }
            else
            {
                Log("Unknown location.");
            }
        }

        public TypeRelation GetRelation(TypeExpression src, TypeExpression dest)
        {
            if (!TypeRelations.RelationLookup.TryGetValue(src.Def, out var list))
                return null;
            var options = list.Where(rel => rel.Dest.Equals(dest.Def)).ToList();
            if (options.Count > 1) 
                throw new Exception($"Expected only one relation matching {src} to {dest}");
            if (options.Count == 0) 
                return null;
            return options[0];
        }

        public TypeDef GetTypeDef(string name)
        {
            if (TypeDefinitionsByName.TryGetValue(name, out var td))
                return td;
            if (LibraryDefinitionsByName.TryGetValue(name, out var ld))
                return ld;
            return null;
        }
    }
}