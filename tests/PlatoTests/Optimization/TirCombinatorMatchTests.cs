// Checks which typed calls the C# optimizer may rewrite as array combinators.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.CSharpWriter;
using NUnit.Framework;

namespace PlatoTests
{
    /// <summary>
    /// Synthetic TIR for <see cref="TirCombinatorMatch"/>. No compilation of Plato source:
    /// list types are <c>Array&lt;Number&gt;</c> type expressions, and a library is a
    /// <see cref="TypeDef"/> of kind Library stored in <see cref="Compilation.LibraryDefinitionsByName"/>,
    /// the dictionary the compiler fills when it sees a library declaration.
    /// </summary>
    [TestFixture]
    public static class TirCombinatorMatchTests
    {
        private static TypeExpression Named(string name, params TypeExpression[] args)
            => new TypeExpression(new TypeDef(null, TypeKind.ConcreteType, name), args);

        private static TypeExpression ArrayOfNumber()
            => Named("Array", Named("Number"));

        private static TirNode ListNode()
            => new TirCall(null, EmissionKind.StaticMethod, null, null, new TirNode[0], ArrayOfNumber(), null, "xs");

        private static TirLiteral Value()
            => new TirLiteral(0, LiteralTypesEnum.Integer, Named("Number"), null);

        private static TirLambda Lambda(params string[] names)
        {
            var parameters = new ParameterDef[names.Length];
            for (var i = 0; i < names.Length; i++)
                parameters[i] = new ParameterDef(null, names[i], null, i);
            return new TirLambda(parameters, Value(), null, null);
        }

        private static TirCall Call(string name, FunctionDef callee, params TirNode[] args)
            => new TirCall(callee, EmissionKind.StaticMethod, null, null, args, ArrayOfNumber(), null, name);

        private static TypeDef Library(string name)
            => new TypeDef(null, TypeKind.Library, name);

        private static FunctionDef Define(TypeDef library, string name, Symbol body)
        {
            var function = new FunctionDef(null, name, library, Named("Number"), body);
            library.CompilerGeneratedFunctions.Add(function);
            return function;
        }

        private static Literal Body()
            => new Literal(LiteralTypesEnum.Integer, 1);

        // An empty tree leaves LibraryDefinitionsByName empty and returns before binding.
        // Tests then Add the same way Compilation's constructor registers a library type.
        private static Compilation CompilationOf(params TypeDef[] libraries)
        {
            var compilation = new Compilation(Ara3D.Logging.Logger.Null, new AstNode[0]);
            foreach (var library in libraries)
                compilation.LibraryDefinitionsByName.Add(library.Name, library);
            return compilation;
        }

        [Test]
        public static void NullCalleeMap_MatchesMap()
        {
            var receiver = ListNode();
            var function = Lambda("x");
            var call = Call("Map", null, receiver, function);

            Assert.IsTrue(TirCombinatorMatch.TryMatch(call, null, out var match));
            Assert.AreEqual(ArrayCombinatorKind.Map, match.Kind);
            Assert.AreEqual(1, match.Sources.Count);
            Assert.AreSame(receiver, match.Sources[0]);
            Assert.AreSame(function, match.Function);
            Assert.IsNull(match.Seed);
            Assert.IsNull(match.IncludeFirst);
            Assert.IsNull(match.Callee);
        }

        [Test]
        public static void CoercedListReceiver_MatchesMap()
        {
            var receiver = ListNode();
            var coerced = new TirCoerce(receiver, null, null, null, null);
            var function = Lambda("x");

            Assert.IsTrue(TirCombinatorMatch.TryMatch(Call("Map", null, coerced, function), null, out var match));
            Assert.AreEqual(ArrayCombinatorKind.Map, match.Kind);
            Assert.AreSame(coerced, match.Sources[0]);
            Assert.AreSame(function, match.Function);
        }

        [Test]
        public static void NullCalleeMapEager_MatchesMap()
        {
            var receiver = ListNode();
            var function = Lambda("x");

            Assert.IsTrue(TirCombinatorMatch.TryMatch(Call("MapEager", null, receiver, function), null, out var match));
            Assert.AreEqual(ArrayCombinatorKind.Map, match.Kind);
            Assert.AreSame(receiver, match.Sources[0]);
            Assert.AreSame(function, match.Function);
        }

        [Test]
        public static void Map_WrongArity_DoesNotMatch()
        {
            var receiver = ListNode();
            var function = Lambda("x");

            Assert.IsFalse(TirCombinatorMatch.TryMatch(Call("Map", null), null, out _));
            Assert.IsFalse(TirCombinatorMatch.TryMatch(Call("Map", null, receiver), null, out _));
            Assert.IsFalse(TirCombinatorMatch.TryMatch(Call("Map", null, receiver, function, Value()), null, out _));
        }

        [Test]
        public static void Map_RejectsShapeTheLowererRejects()
        {
            var function = Lambda("x");
            Assert.IsFalse(TirCombinatorMatch.TryMatch(Call("Map", null, Value(), function), null, out _),
                "receiver is not a list");
            Assert.IsFalse(TirCombinatorMatch.TryMatch(Call("Map", null, ListNode(), Lambda("_eta0")), null, out _),
                "eta lambda");

            var scalarResult = new TirCall(null, EmissionKind.StaticMethod, null, null,
                new[] { ListNode(), function }, Named("Number"), null, "Map");
            Assert.IsFalse(TirCombinatorMatch.TryMatch(scalarResult, null, out _),
                "call result is not a list");
        }

        [Test]
        public static void DelegateReference_MatchesWhenDeclaredArityAgrees()
        {
            var one = new TirParameter(new ParameterDef(null, "f", Named("Function1"), 0), null, null);
            Assert.IsTrue(TirCombinatorMatch.TryMatch(Call("Map", null, ListNode(), one), null, out var map));
            Assert.AreEqual(ArrayCombinatorKind.Map, map.Kind);
            Assert.AreSame(one, map.Function);

            var two = new TirParameter(new ParameterDef(null, "f", Named("Function2"), 0), null, null);
            Assert.IsTrue(TirCombinatorMatch.TryMatch(Call("Map", null, ListNode(), two), null, out var indexed));
            Assert.AreEqual(ArrayCombinatorKind.MapIdx, indexed.Kind);

            var three = new TirParameter(new ParameterDef(null, "f", Named("Function3"), 0), null, null);
            Assert.IsFalse(TirCombinatorMatch.TryMatch(Call("Map", null, ListNode(), three), null, out _));
        }

        [Test]
        public static void UserLibraryMap_DoesNotMatchWhenCompilationIsPresent()
        {
            var user = Library("User");
            var map = Define(user, "Map", Body());
            var primitives = Library("Primitives");
            var compilation = CompilationOf(primitives, user);
            var receiver = ListNode();
            var function = Lambda("x");

            Assert.IsTrue(TirCombinatorMatch.TryMatch(Call("Map", null, receiver, function), compilation, out _));
            Assert.IsFalse(TirCombinatorMatch.TryMatch(Call("Map", map, receiver, function), compilation, out _));
        }

        [Test]
        public static void UserLibraryMap_MatchesWhenCompilationIsNull()
        {
            var user = Library("User");
            var map = Define(user, "Map", Body());

            Assert.IsTrue(TirCombinatorMatch.TryMatch(Call("Map", map, ListNode(), Lambda("x")), null, out var match));
            Assert.AreEqual(ArrayCombinatorKind.Map, match.Kind);
            Assert.AreSame(map, match.Callee);
        }

        [Test]
        public static void RegisteredPrimitivesMap_Matches()
        {
            var primitives = Library("Primitives");
            var map = Define(primitives, "Map", Body());
            var compilation = CompilationOf(primitives);
            var receiver = ListNode();
            var function = Lambda("x");

            Assert.IsNotNull(map.Body);
            Assert.IsTrue(TirCombinatorMatch.TryMatch(Call("Map", map, receiver, function), compilation, out var match));
            Assert.AreEqual(ArrayCombinatorKind.Map, match.Kind);
            Assert.AreSame(receiver, match.Sources[0]);
            Assert.AreSame(function, match.Function);
            Assert.AreSame(map, match.Callee);
        }

        [Test]
        public static void MapEager_LibraryCheckUsesCanonicalMap()
        {
            var primitives = Library("Primitives");
            var map = Define(primitives, "Map", Body());
            var eager = Define(primitives, "MapEager", null);
            var compilation = CompilationOf(primitives);
            var receiver = ListNode();
            var function = Lambda("x");

            Assert.IsTrue(TirCombinatorMatch.TryMatch(Call("MapEager", map, receiver, function), compilation, out var match),
                "MapEager is the library function Map");
            Assert.AreEqual(ArrayCombinatorKind.Map, match.Kind);
            Assert.AreSame(map, match.Callee);
            Assert.IsFalse(TirCombinatorMatch.TryMatch(Call("MapEager", eager, receiver, function), compilation, out _),
                "a function named MapEager is not the canonical Map");
        }

        [Test]
        public static void LibraryFunction_AcceptsTheThreeArrayLibraries()
        {
            var intrinsics = Library("Intrinsics");
            var primitives = Library("Primitives");
            var collections = Library("Collections");
            var map = Define(primitives, "Map", Body());
            var mapRange = Define(intrinsics, "MapRange", null);
            var reverse = Define(collections, "Reverse", null);
            var compilation = CompilationOf(intrinsics, primitives, collections);

            Assert.IsNotNull(map.Body);
            Assert.IsNull(mapRange.Body);
            Assert.IsTrue(TirCombinatorMatch.IsArrayLibraryFunction(map, compilation, "Map"));
            Assert.IsTrue(TirCombinatorMatch.IsArrayLibraryFunction(mapRange, compilation, "MapRange"));
            Assert.IsTrue(TirCombinatorMatch.IsArrayLibraryFunction(reverse, compilation, "Reverse"));
        }

        [Test]
        public static void LibraryFunction_RejectsForeignUnlistedAndMismatchedNames()
        {
            var primitives = Library("Primitives");
            var map = Define(primitives, "Map", Body());
            var compilation = CompilationOf(primitives);

            Assert.IsFalse(TirCombinatorMatch.IsArrayLibraryFunction(null, compilation, "Map"), "null function");
            Assert.IsFalse(TirCombinatorMatch.IsArrayLibraryFunction(map, null, "Map"), "null compilation");
            Assert.IsFalse(TirCombinatorMatch.IsArrayLibraryFunction(map, compilation, "MapRange"), "wrong name");

            var impostorLibrary = Library("Primitives");
            var impostor = Define(impostorLibrary, "Map", null);
            Assert.IsFalse(TirCombinatorMatch.IsArrayLibraryFunction(impostor, compilation, "Map"),
                "same library name, different TypeDef");

            var unlisted = new FunctionDef(null, "Map", primitives, Named("Number"), null);
            Assert.IsFalse(TirCombinatorMatch.IsArrayLibraryFunction(unlisted, compilation, "Map"),
                "owned by the library but not in its function list");

            primitives.CompilerGeneratedFunctions.Add(impostor);
            Assert.IsFalse(TirCombinatorMatch.IsArrayLibraryFunction(impostor, compilation, "Map"),
                "listed on the library, but the owner is a different object");

            var user = Library("User");
            var userMap = Define(user, "Map", Body());
            Assert.IsFalse(TirCombinatorMatch.IsArrayLibraryFunction(userMap, CompilationOf(primitives, user), "Map"),
                "user library");
        }

        [Test]
        public static void Zip_ThreeArgumentsIsZip2AndFourIsZip3()
        {
            var a = ListNode();
            var b = ListNode();
            var c = ListNode();
            var pair = Lambda("a", "b");
            var triple = Lambda("a", "b", "c");

            Assert.IsTrue(TirCombinatorMatch.TryMatch(Call("Zip", null, a, b, pair), null, out var zip2));
            Assert.AreEqual(ArrayCombinatorKind.Zip2, zip2.Kind);
            Assert.AreEqual(2, zip2.Sources.Count);
            Assert.AreSame(a, zip2.Sources[0]);
            Assert.AreSame(b, zip2.Sources[1]);
            Assert.AreSame(pair, zip2.Function);

            Assert.IsTrue(TirCombinatorMatch.TryMatch(Call("Zip", null, a, b, c, triple), null, out var zip3));
            Assert.AreEqual(ArrayCombinatorKind.Zip3, zip3.Kind);
            Assert.AreEqual(3, zip3.Sources.Count);
            Assert.AreSame(c, zip3.Sources[2]);
            Assert.AreSame(triple, zip3.Function);
        }

        [Test]
        public static void ReduceAndWithNext_KeepSeedAndIncludeFirst()
        {
            var list = ListNode();
            var seed = Value();
            var include = Value();
            var pair = Lambda("a", "b");

            Assert.IsTrue(TirCombinatorMatch.TryMatch(Call("Reduce", null, list, seed, pair), null, out var reduce));
            Assert.AreEqual(ArrayCombinatorKind.Reduce, reduce.Kind);
            Assert.AreSame(list, reduce.Sources[0]);
            Assert.AreSame(seed, reduce.Seed);
            Assert.AreSame(pair, reduce.Function);
            Assert.IsNull(reduce.IncludeFirst);

            Assert.IsTrue(TirCombinatorMatch.TryMatch(Call("WithNext", null, list, pair, include), null, out var withNext));
            Assert.AreEqual(ArrayCombinatorKind.WithNext, withNext.Kind);
            Assert.AreSame(pair, withNext.Function);
            Assert.AreSame(include, withNext.IncludeFirst);
            Assert.IsNull(withNext.Seed);
        }

        [Test]
        public static void NullCalleeShapes_MatchLowererKinds()
        {
            var list = ListNode();
            var one = Lambda("a");
            var two = Lambda("a", "b");
            var three = Lambda("a", "b", "c");
            var four = Lambda("a", "b", "c", "d");

            AssertKind(ArrayCombinatorKind.MapRange, "MapRange", Value(), one);
            AssertKind(ArrayCombinatorKind.MapRange, "MapRangeEager", Value(), one);
            AssertKind(ArrayCombinatorKind.MapIdx, "Map", list, two);
            AssertKind(ArrayCombinatorKind.All, "All", list, one);
            AssertKind(ArrayCombinatorKind.Any, "Any", list, one);
            AssertKind(ArrayCombinatorKind.FlatMap, "FlatMap", list, one);
            AssertKind(ArrayCombinatorKind.Reverse, "Reverse", list);
            AssertKind(ArrayCombinatorKind.MapPairs, "MapPairs", list, two);
            AssertKind(ArrayCombinatorKind.MapTriplets, "MapTriplets", list, three);
            AssertKind(ArrayCombinatorKind.MapQuartets, "MapQuartets", list, four);
        }

        private static void AssertKind(ArrayCombinatorKind kind, string name, params TirNode[] args)
        {
            var matched = TirCombinatorMatch.TryMatch(Call(name, null, args), null, out var match);
            Assert.IsTrue(matched, $"{name} -> {kind}");
            Assert.AreEqual(kind, match.Kind, $"{name} -> {kind}");
        }
    }
}
