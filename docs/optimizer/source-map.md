# Optimizer source map

[Overview](README.md)

Generated from dotnet-greenhouse's Roslyn documentation export. These are public
symbols, not a complete call graph or a substitute for the component explanations.
Private algorithms are reached through the linked implementation files. Source line
links refer to this checkout's reviewed snapshot.

## ArrayStorage

[`Ara3D.Geometry.CSharpWriter.ArrayStorage`](../../writers/Plato.CSharpWriter/Optimization/ArrayStorage.cs#L9)

- [`Ara3D.Geometry.CSharpWriter.ArrayStorage.Borrowed`](../../writers/Plato.CSharpWriter/Optimization/ArrayStorage.cs#L18)
- [`Ara3D.Geometry.CSharpWriter.ArrayStorage.Heap`](../../writers/Plato.CSharpWriter/Optimization/ArrayStorage.cs#L14)
- [`Ara3D.Geometry.CSharpWriter.ArrayStorage.List`](../../writers/Plato.CSharpWriter/Optimization/ArrayStorage.cs#L12)
- [`Ara3D.Geometry.CSharpWriter.ArrayStorage.Stack`](../../writers/Plato.CSharpWriter/Optimization/ArrayStorage.cs#L16)

## BooleanChainExpression

[`Ara3D.Geometry.CSharpWriter.BooleanChainExpression`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L109)

- [`Ara3D.Geometry.CSharpWriter.BooleanChainExpression.Name`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L121)
- [`Ara3D.Geometry.CSharpWriter.BooleanChainExpression.Op`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L111)
- [`Ara3D.Geometry.CSharpWriter.BooleanChainExpression.Rewrite(System.Func<Ara3D.Geometry.Compiler.Symbols.Symbol, Ara3D.Geometry.Compiler.Symbols.Symbol>)`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L124)
- [`Ara3D.Geometry.CSharpWriter.BooleanChainExpression.Terms`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L112)
- [`Ara3D.Geometry.CSharpWriter.BooleanChainExpression.ToString()`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L122)

## BorrowedParameters

[`Ara3D.Geometry.CSharpWriter.BorrowedParameters`](../../writers/Plato.CSharpWriter/Optimization/BorrowedParameters.cs#L20)

- [`Ara3D.Geometry.CSharpWriter.BorrowedParameters.Any(System.Collections.Generic.IReadOnlyList<bool>)`](../../writers/Plato.CSharpWriter/Optimization/BorrowedParameters.cs#L117)
- [`Ara3D.Geometry.CSharpWriter.BorrowedParameters.Of(Ara3D.Geometry.Compiler.Symbols.FunctionDef, Ara3D.Geometry.Compiler.Symbols.TypeDef, Ara3D.Geometry.CSharpWriter.CSharpFunctionInfo)`](../../writers/Plato.CSharpWriter/Optimization/BorrowedParameters.cs#L49)
- [`Ara3D.Geometry.CSharpWriter.BorrowedParameters.ParametersBorrowed`](../../writers/Plato.CSharpWriter/Optimization/BorrowedParameters.cs#L71)
- [`Ara3D.Geometry.CSharpWriter.BorrowedParameters.Refusals`](../../writers/Plato.CSharpWriter/Optimization/BorrowedParameters.cs#L74)
- [`Ara3D.Geometry.CSharpWriter.BorrowedParameters.TwinClass`](../../writers/Plato.CSharpWriter/Optimization/BorrowedParameters.cs#L23)
- [`Ara3D.Geometry.CSharpWriter.BorrowedParameters.TwinName(string, string)`](../../writers/Plato.CSharpWriter/Optimization/BorrowedParameters.cs#L26)
- [`Ara3D.Geometry.CSharpWriter.BorrowedParameters.TwinsWritten`](../../writers/Plato.CSharpWriter/Optimization/BorrowedParameters.cs#L70)

## CSharpStorageRules

[`Ara3D.Geometry.CSharpWriter.CSharpStorageRules`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L51)

- [`Ara3D.Geometry.CSharpWriter.CSharpStorageRules.Accepts(Ara3D.Geometry.CSharpWriter.ArrayStorage, Ara3D.Geometry.CSharpWriter.ConsumerKind)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L56)
- [`Ara3D.Geometry.CSharpWriter.CSharpStorageRules.MayConvert(Ara3D.Geometry.CSharpWriter.ArrayStorage, Ara3D.Geometry.CSharpWriter.ArrayStorage)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L64)

## CSharpStorageTarget

[`Ara3D.Geometry.CSharpWriter.CSharpStorageTarget`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L70)

- [`Ara3D.Geometry.CSharpWriter.CSharpStorageTarget.Accepts(Ara3D.Geometry.CSharpWriter.ArrayStorage, Ara3D.Geometry.CSharpWriter.ConsumerKind)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L82)
- [`Ara3D.Geometry.CSharpWriter.CSharpStorageTarget.CyclePath(Ara3D.Geometry.Compiler.Symbols.FunctionDef, Ara3D.Geometry.Compiler.Checking.TirNode)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L123)
- [`Ara3D.Geometry.CSharpWriter.CSharpStorageTarget.IsObserver(Ara3D.Geometry.Compiler.Checking.TirCall)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L84)
- [`Ara3D.Geometry.CSharpWriter.CSharpStorageTarget.IsUnmanaged(Ara3D.Geometry.Compiler.Symbols.TypeExpression)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L85)
- [`Ara3D.Geometry.CSharpWriter.CSharpStorageTarget.MayConvert(Ara3D.Geometry.CSharpWriter.ArrayStorage, Ara3D.Geometry.CSharpWriter.ArrayStorage)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L83)
- [`Ara3D.Geometry.CSharpWriter.CSharpStorageTarget.OnCallCycle(Ara3D.Geometry.Compiler.Symbols.FunctionDef)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L99)
- [`Ara3D.Geometry.CSharpWriter.CSharpStorageTarget.OnCallCycle(Ara3D.Geometry.Compiler.Symbols.FunctionDef, Ara3D.Geometry.Compiler.Checking.TirNode)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L96)
- [`Ara3D.Geometry.CSharpWriter.CSharpStorageTarget.RouteOf(Ara3D.Geometry.Compiler.Checking.TirCall)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L107)
- [`Ara3D.Geometry.CSharpWriter.CSharpStorageTarget.SizeOf(Ara3D.Geometry.Compiler.Symbols.TypeExpression)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L86)
- [`Ara3D.Geometry.CSharpWriter.CSharpStorageTarget.UnanalysedCallees`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L191)

## CallbackClone

[`Ara3D.Geometry.CSharpWriter.CallbackClone`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L35)

- [`Ara3D.Geometry.CSharpWriter.CallbackClone.Callee`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L39)
- [`Ara3D.Geometry.CSharpWriter.CallbackClone.Depth`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L47)
- [`Ara3D.Geometry.CSharpWriter.CallbackClone.Function`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L43)
- [`Ara3D.Geometry.CSharpWriter.CallbackClone.Key`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L37)
- [`Ara3D.Geometry.CSharpWriter.CallbackClone.Name`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L38)
- [`Ara3D.Geometry.CSharpWriter.CallbackClone.ParameterTypes`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L45)
- [`Ara3D.Geometry.CSharpWriter.CallbackClone.Plan`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L42)
- [`Ara3D.Geometry.CSharpWriter.CallbackClone.ReceiverType`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L41)
- [`Ara3D.Geometry.CSharpWriter.CallbackClone.ReceiverTypeName`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L40)
- [`Ara3D.Geometry.CSharpWriter.CallbackClone.ReturnType`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L46)
- [`Ara3D.Geometry.CSharpWriter.CallbackClone.Tir`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L44)

## CallbackSpecializations

[`Ara3D.Geometry.CSharpWriter.CallbackSpecializations`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L53)

- [`Ara3D.Geometry.CSharpWriter.CallbackSpecializations.Add(Ara3D.Geometry.CSharpWriter.CallbackClone)`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L82)
- [`Ara3D.Geometry.CSharpWriter.CallbackSpecializations.ClassName`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L55)
- [`Ara3D.Geometry.CSharpWriter.CallbackSpecializations.Clones`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L66)
- [`Ara3D.Geometry.CSharpWriter.CallbackSpecializations.FileName`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L56)
- [`Ara3D.Geometry.CSharpWriter.CallbackSpecializations.Id(object)`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L71)
- [`Ara3D.Geometry.CSharpWriter.CallbackSpecializations.MaxDepth`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L59)
- [`Ara3D.Geometry.CSharpWriter.CallbackSpecializations.Refusals`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L68)
- [`Ara3D.Geometry.CSharpWriter.CallbackSpecializations.Refuse(string)`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L100)
- [`Ara3D.Geometry.CSharpWriter.CallbackSpecializations.Remove(Ara3D.Geometry.CSharpWriter.CallbackClone)`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L93)
- [`Ara3D.Geometry.CSharpWriter.CallbackSpecializations.SitesSpecialized`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L67)
- [`Ara3D.Geometry.CSharpWriter.CallbackSpecializations.TryGet(string)`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L78)

## ComponentAccessExpression

[`Ara3D.Geometry.CSharpWriter.ComponentAccessExpression`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L59)

- [`Ara3D.Geometry.CSharpWriter.ComponentAccessExpression.CastTo`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L63)
- [`Ara3D.Geometry.CSharpWriter.ComponentAccessExpression.FieldName`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L62)
- [`Ara3D.Geometry.CSharpWriter.ComponentAccessExpression.Name`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L78)
- [`Ara3D.Geometry.CSharpWriter.ComponentAccessExpression.Receiver`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L61)
- [`Ara3D.Geometry.CSharpWriter.ComponentAccessExpression.Rewrite(System.Func<Ara3D.Geometry.Compiler.Symbols.Symbol, Ara3D.Geometry.Compiler.Symbols.Symbol>)`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L81)
- [`Ara3D.Geometry.CSharpWriter.ComponentAccessExpression.ScalarComponentPrim`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L67)
- [`Ara3D.Geometry.CSharpWriter.ComponentAccessExpression.ToString()`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L79)

## ComponentUnroller

[`Ara3D.Geometry.CSharpWriter.ComponentUnroller`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L128)

- [`Ara3D.Geometry.CSharpWriter.ComponentUnroller.BuildComponentFieldTable(Ara3D.Geometry.Compiler.Compilation)`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L145)
- [`Ara3D.Geometry.CSharpWriter.ComponentUnroller.TryUnroll(Ara3D.Geometry.CSharpWriter.CSharpFunctionInfo, Ara3D.Geometry.CSharpWriter.CSharpWriter)`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L181)

## ConstructorCallExpression

[`Ara3D.Geometry.CSharpWriter.ConstructorCallExpression`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L87)

- [`Ara3D.Geometry.CSharpWriter.ConstructorCallExpression.Args`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L90)
- [`Ara3D.Geometry.CSharpWriter.ConstructorCallExpression.Name`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L99)
- [`Ara3D.Geometry.CSharpWriter.ConstructorCallExpression.Rewrite(System.Func<Ara3D.Geometry.Compiler.Symbols.Symbol, Ara3D.Geometry.Compiler.Symbols.Symbol>)`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L102)
- [`Ara3D.Geometry.CSharpWriter.ConstructorCallExpression.ToString()`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L100)
- [`Ara3D.Geometry.CSharpWriter.ConstructorCallExpression.TypeName`](../../writers/Plato.CSharpWriter/Optimization/ComponentUnroller.cs#L89)

## ConsumerKind

[`Ara3D.Geometry.CSharpWriter.ConsumerKind`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L11)

- [`Ara3D.Geometry.CSharpWriter.ConsumerKind.Binding`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L18)
- [`Ara3D.Geometry.CSharpWriter.ConsumerKind.LoopSource`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L16)
- [`Ara3D.Geometry.CSharpWriter.ConsumerKind.Observe`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L14)
- [`Ara3D.Geometry.CSharpWriter.ConsumerKind.Other`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L22)
- [`Ara3D.Geometry.CSharpWriter.ConsumerKind.TwinBorrowedArg`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L20)

## CountBound

[`Ara3D.Geometry.CSharpWriter.CountBound`](../../writers/Plato.CSharpWriter/Optimization/CountBounds.cs#L17)

- [`Ara3D.Geometry.CSharpWriter.CountBound.Constant`](../../writers/Plato.CSharpWriter/Optimization/CountBounds.cs#L17)
- [`Ara3D.Geometry.CSharpWriter.CountBound.Expression`](../../writers/Plato.CSharpWriter/Optimization/CountBounds.cs#L17)
- [`Ara3D.Geometry.CSharpWriter.CountBound.IsConstant`](../../writers/Plato.CSharpWriter/Optimization/CountBounds.cs#L20)
- [`Ara3D.Geometry.CSharpWriter.CountBound.IsGuarded`](../../writers/Plato.CSharpWriter/Optimization/CountBounds.cs#L21)
- [`Ara3D.Geometry.CSharpWriter.CountBound.IsUnknown`](../../writers/Plato.CSharpWriter/Optimization/CountBounds.cs#L22)
- [`Ara3D.Geometry.CSharpWriter.CountBound.Unknown`](../../writers/Plato.CSharpWriter/Optimization/CountBounds.cs#L19)

## CountBounds

[`Ara3D.Geometry.CSharpWriter.CountBounds`](../../writers/Plato.CSharpWriter/Optimization/CountBounds.cs#L43)

- [`Ara3D.Geometry.CSharpWriter.CountBounds.OfArray(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Checking.TirNode)`](../../writers/Plato.CSharpWriter/Optimization/CountBounds.cs#L48)
- [`Ara3D.Geometry.CSharpWriter.CountBounds.OfCount(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Checking.TirNode)`](../../writers/Plato.CSharpWriter/Optimization/CountBounds.cs#L72)
- [`Ara3D.Geometry.CSharpWriter.CountBounds.OfLoop(Ara3D.Geometry.Optimizer.TirLoweredLoop, Ara3D.Geometry.Compiler.Checking.TirNode)`](../../writers/Plato.CSharpWriter/Optimization/CountBounds.cs#L60)

## IStorageTarget

[`Ara3D.Geometry.CSharpWriter.IStorageTarget`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L30)

- [`Ara3D.Geometry.CSharpWriter.IStorageTarget.Accepts(Ara3D.Geometry.CSharpWriter.ArrayStorage, Ara3D.Geometry.CSharpWriter.ConsumerKind)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L32)
- [`Ara3D.Geometry.CSharpWriter.IStorageTarget.IsObserver(Ara3D.Geometry.Compiler.Checking.TirCall)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L35)
- [`Ara3D.Geometry.CSharpWriter.IStorageTarget.IsUnmanaged(Ara3D.Geometry.Compiler.Symbols.TypeExpression)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L37)
- [`Ara3D.Geometry.CSharpWriter.IStorageTarget.MayConvert(Ara3D.Geometry.CSharpWriter.ArrayStorage, Ara3D.Geometry.CSharpWriter.ArrayStorage)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L33)
- [`Ara3D.Geometry.CSharpWriter.IStorageTarget.OnCallCycle(Ara3D.Geometry.Compiler.Symbols.FunctionDef)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L41)
- [`Ara3D.Geometry.CSharpWriter.IStorageTarget.OnCallCycle(Ara3D.Geometry.Compiler.Symbols.FunctionDef, Ara3D.Geometry.Compiler.Checking.TirNode)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L44)
- [`Ara3D.Geometry.CSharpWriter.IStorageTarget.RouteOf(Ara3D.Geometry.Compiler.Checking.TirCall)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L47)
- [`Ara3D.Geometry.CSharpWriter.IStorageTarget.SizeOf(Ara3D.Geometry.Compiler.Symbols.TypeExpression)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L39)

## LargeStructPassing

[`Ara3D.Geometry.CSharpWriter.LargeStructPassing`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L29)

- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.HasRefAccessorShape(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.CSharpWriter.CSharpFunctionInfo)`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L79)
- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.HelperClass`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L32)
- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.HelperFile`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L33)
- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.IsLarge(Ara3D.Geometry.Compiler.Symbols.TypeExpression)`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L59)
- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.IsLarge(string)`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L56)
- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.IsLargeElementRead(Ara3D.Geometry.Compiler.Checking.TirNode, out Ara3D.Geometry.Compiler.Checking.TirCall)`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L67)
- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.IsRefAccessor(Ara3D.Geometry.Compiler.Symbols.FunctionDef, Ara3D.Geometry.Compiler.Symbols.TypeDef)`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L86)
- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.KeepsEtaLambda(Ara3D.Geometry.Compiler.Checking.TirLambda)`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L162)
- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.NonRefLocals(Ara3D.Geometry.Compiler.Checking.TirNode)`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L140)
- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.ParameterModifiers(Ara3D.Geometry.CSharpWriter.CSharpFunctionInfo, Ara3D.Geometry.Compiler.Checking.TirFunction)`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L111)
- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.ParameterModifiers(System.Collections.Generic.IReadOnlyList<string>, Ara3D.Geometry.Compiler.Checking.TirFunction)`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L116)
- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.ReturnsRef(Ara3D.Geometry.Compiler.Checking.TirCall)`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L103)
- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.Sizes`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L54)
- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.ThresholdBytes`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L31)
- [`Ara3D.Geometry.CSharpWriter.LargeStructPassing.WriteHelper(Ara3D.Geometry.CSharpWriter.CSharpWriter)`](../../writers/Plato.CSharpWriter/Optimization/LargeStructPassing.cs#L175)

## LoopOptimizationOptions

[`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L15)

- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.BindScrutinees`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L16)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.CacheConstants`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L18)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.ClosureFree`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L16)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.ConcreteArrays`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L15)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.Elaboration`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L63)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.ExactOutputAllocation`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L15)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.From(Ara3D.Geometry.Optimizer.SwitchSet)`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L25)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.FuseConsumers`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L15)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.HoistInvariants`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L17)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.InParameters`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L68)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.InPlace`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L15)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.LeanInlining`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L15)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.LowerMore`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L75)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.LowerScalars`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L15)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.OwnedArrays`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L83)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.Presize`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L15)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.PrimitiveCompare`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L18)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.ScalarArrays`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L97)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.ShareCalls`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L15)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.ShareCallsWide`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L16)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.SinkBindings`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L16)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.SpanParams`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L91)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.SpecializeCallbacks`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L78)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.SpecializeCallbacksLean`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L100)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.StackArrays`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L87)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.SwitchMatch`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L71)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.Switches`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L22)
- [`Ara3D.Geometry.CSharpWriter.LoopOptimizationOptions.ToSwitches()`](../../writers/Plato.CSharpWriter/Optimization/LoopOptimizationOptions.cs#L47)

## StackSlot

[`Ara3D.Geometry.CSharpWriter.StackSlot`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L11)

- [`Ara3D.Geometry.CSharpWriter.StackSlot.Capacity`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L11)
- [`Ara3D.Geometry.CSharpWriter.StackSlot.Element`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L11)
- [`Ara3D.Geometry.CSharpWriter.StackSlot.Loop`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L11)
- [`Ara3D.Geometry.CSharpWriter.StackSlot.Name`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L11)
- [`Ara3D.Geometry.CSharpWriter.StackSlot.Temp`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L11)

## StatementInliningOptions

[`Ara3D.Geometry.CSharpWriter.StatementInliningOptions`](../../writers/Plato.CSharpWriter/Optimization/StatementInliningOptions.cs#L3)

- [`Ara3D.Geometry.CSharpWriter.StatementInliningOptions.EliminateLambdas`](../../writers/Plato.CSharpWriter/Optimization/StatementInliningOptions.cs#L3)
- [`Ara3D.Geometry.CSharpWriter.StatementInliningOptions.ModuleNodeBudget`](../../writers/Plato.CSharpWriter/Optimization/StatementInliningOptions.cs#L4)
- [`Ara3D.Geometry.CSharpWriter.StatementInliningOptions.NodeBudget`](../../writers/Plato.CSharpWriter/Optimization/StatementInliningOptions.cs#L4)
- [`Ara3D.Geometry.CSharpWriter.StatementInliningOptions.Simplify`](../../writers/Plato.CSharpWriter/Optimization/StatementInliningOptions.cs#L3)

## StorageChecker

[`Ara3D.Geometry.CSharpWriter.StorageChecker`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L233)

- [`Ara3D.Geometry.CSharpWriter.StorageChecker.AllocationFrames(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.CSharpWriter.IStorageTarget)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L272)
- [`Ara3D.Geometry.CSharpWriter.StorageChecker.Check(Ara3D.Geometry.CSharpWriter.TirStorageScope, Ara3D.Geometry.CSharpWriter.IStorageTarget)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L262)
- [`Ara3D.Geometry.CSharpWriter.StorageChecker.SlotBudgetBytes`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L260)
- [`Ara3D.Geometry.CSharpWriter.StorageChecker.SlotCapacityLimit(int)`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L256)

## Rule

[`Ara3D.Geometry.CSharpWriter.StorageChecker.Rule`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L235)

- [`Ara3D.Geometry.CSharpWriter.StorageChecker.Rule.S1_Mismatch`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L238)
- [`Ara3D.Geometry.CSharpWriter.StorageChecker.Rule.S2_Conversion`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L240)
- [`Ara3D.Geometry.CSharpWriter.StorageChecker.Rule.S3_SpanInLambda`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L242)
- [`Ara3D.Geometry.CSharpWriter.StorageChecker.Rule.S4_SpanEscapes`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L244)
- [`Ara3D.Geometry.CSharpWriter.StorageChecker.Rule.S5_Slot`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L246)
- [`Ara3D.Geometry.CSharpWriter.StorageChecker.Rule.S6_TwinArg`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L248)
- [`Ara3D.Geometry.CSharpWriter.StorageChecker.Rule.S7_Lifetime`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L250)
- [`Ara3D.Geometry.CSharpWriter.StorageChecker.Rule.S8_Unprintable`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L252)

## StoragePlan

[`Ara3D.Geometry.CSharpWriter.StoragePlan`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L18)

- [`Ara3D.Geometry.CSharpWriter.StoragePlan.AddSlot(Ara3D.Geometry.CSharpWriter.StackSlot)`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L63)
- [`Ara3D.Geometry.CSharpWriter.StoragePlan.Assign(Ara3D.Geometry.Compiler.Symbols.VariableDef, Ara3D.Geometry.CSharpWriter.ArrayStorage)`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L59)
- [`Ara3D.Geometry.CSharpWriter.StoragePlan.AssignNode(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.CSharpWriter.ArrayStorage)`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L62)
- [`Ara3D.Geometry.CSharpWriter.StoragePlan.AssignParameter(Ara3D.Geometry.Compiler.Symbols.ParameterDef, Ara3D.Geometry.CSharpWriter.ArrayStorage)`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L61)
- [`Ara3D.Geometry.CSharpWriter.StoragePlan.AssignTemp(string, Ara3D.Geometry.CSharpWriter.ArrayStorage)`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L60)
- [`Ara3D.Geometry.CSharpWriter.StoragePlan.Of(Ara3D.Geometry.Compiler.Checking.TirNode)`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L43)
- [`Ara3D.Geometry.CSharpWriter.StoragePlan.Of(Ara3D.Geometry.Compiler.Symbols.VariableDef)`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L32)
- [`Ara3D.Geometry.CSharpWriter.StoragePlan.OfParameter(Ara3D.Geometry.Compiler.Symbols.ParameterDef)`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L38)
- [`Ara3D.Geometry.CSharpWriter.StoragePlan.OfTemp(string)`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L35)
- [`Ara3D.Geometry.CSharpWriter.StoragePlan.Owner`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L30)
- [`Ara3D.Geometry.CSharpWriter.StoragePlan.Refusals`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L57)
- [`Ara3D.Geometry.CSharpWriter.StoragePlan.Refuse(string, string)`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L64)
- [`Ara3D.Geometry.CSharpWriter.StoragePlan.Slots`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L54)
- [`Ara3D.Geometry.CSharpWriter.StoragePlan.ToString()`](../../writers/Plato.CSharpWriter/Optimization/StoragePlan.cs#L66)

## StructLayouts

[`Ara3D.Geometry.CSharpWriter.StructLayouts`](../../writers/Plato.CSharpWriter/Optimization/StructLayouts.cs#L26)

- [`Ara3D.Geometry.CSharpWriter.StructLayouts.IsGeneratedStruct(Ara3D.Geometry.Compiler.Symbols.TypeDef)`](../../writers/Plato.CSharpWriter/Optimization/StructLayouts.cs#L38)
- [`Ara3D.Geometry.CSharpWriter.StructLayouts.IsUnmanaged(Ara3D.Geometry.Compiler.Symbols.TypeDef)`](../../writers/Plato.CSharpWriter/Optimization/StructLayouts.cs#L54)
- [`Ara3D.Geometry.CSharpWriter.StructLayouts.IsUnmanaged(Ara3D.Geometry.Compiler.Symbols.TypeExpression)`](../../writers/Plato.CSharpWriter/Optimization/StructLayouts.cs#L51)
- [`Ara3D.Geometry.CSharpWriter.StructLayouts.Layout(Ara3D.Geometry.Compiler.Symbols.TypeDef, System.Collections.Generic.IReadOnlyDictionary<string, Ara3D.Geometry.Compiler.Symbols.TypeExpression>)`](../../writers/Plato.CSharpWriter/Optimization/StructLayouts.cs#L79)
- [`Ara3D.Geometry.CSharpWriter.StructLayouts.Layout(Ara3D.Geometry.Compiler.Symbols.TypeExpression, System.Collections.Generic.IReadOnlyDictionary<string, Ara3D.Geometry.Compiler.Symbols.TypeExpression>)`](../../writers/Plato.CSharpWriter/Optimization/StructLayouts.cs#L58)
- [`Ara3D.Geometry.CSharpWriter.StructLayouts.SizeOf(Ara3D.Geometry.Compiler.Symbols.TypeDef)`](../../writers/Plato.CSharpWriter/Optimization/StructLayouts.cs#L47)
- [`Ara3D.Geometry.CSharpWriter.StructLayouts.SizeOf(Ara3D.Geometry.Compiler.Symbols.TypeExpression)`](../../writers/Plato.CSharpWriter/Optimization/StructLayouts.cs#L44)

## TirCallbackSpecializer

[`Ara3D.Geometry.CSharpWriter.TirCallbackSpecializer`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L126)

- [`Ara3D.Geometry.CSharpWriter.TirCallbackSpecializer.Rewrite(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.CSharpWriter.CSharpWriter, string, Ara3D.Geometry.Compiler.Checking.TirFacts)`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L129)

## TirComponentUnroller

[`Ara3D.Geometry.CSharpWriter.TirComponentUnroller`](../../writers/Plato.CSharpWriter/Optimization/TirComponentUnroller.cs#L33)

- [`Ara3D.Geometry.CSharpWriter.TirComponentUnroller.TryUnroll(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.CSharpWriter.CSharpFunctionInfo, Ara3D.Geometry.CSharpWriter.CSharpWriter)`](../../writers/Plato.CSharpWriter/Optimization/TirComponentUnroller.cs#L68)
- [`Ara3D.Geometry.CSharpWriter.TirComponentUnroller.UnrollFunction(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.CSharpWriter.CSharpFunctionInfo, Ara3D.Geometry.CSharpWriter.CSharpWriter)`](../../writers/Plato.CSharpWriter/Optimization/TirComponentUnroller.cs#L37)

## TirRepresent

[`Ara3D.Geometry.CSharpWriter.TirRepresent`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L10)

- [`Ara3D.Geometry.CSharpWriter.TirRepresent.Children`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L19)
- [`Ara3D.Geometry.CSharpWriter.TirRepresent.From`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L13)
- [`Ara3D.Geometry.CSharpWriter.TirRepresent.Inner`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L12)
- [`Ara3D.Geometry.CSharpWriter.TirRepresent.To`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L14)
- [`Ara3D.Geometry.CSharpWriter.TirRepresent.ToString()`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L23)
- [`Ara3D.Geometry.CSharpWriter.TirRepresent.WithChildren(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L21)

## TirSpecializedCall

[`Ara3D.Geometry.CSharpWriter.TirSpecializedCall`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L15)

- [`Ara3D.Geometry.CSharpWriter.TirSpecializedCall.Args`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L18)
- [`Ara3D.Geometry.CSharpWriter.TirSpecializedCall.Children`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L27)
- [`Ara3D.Geometry.CSharpWriter.TirSpecializedCall.Name`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L17)
- [`Ara3D.Geometry.CSharpWriter.TirSpecializedCall.ToString()`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L30)
- [`Ara3D.Geometry.CSharpWriter.TirSpecializedCall.WithChildren(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../writers/Plato.CSharpWriter/Optimization/TirCallbackSpecializer.cs#L28)

## TirStorageResolver

[`Ara3D.Geometry.CSharpWriter.TirStorageResolver`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L21)

- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.Resolve(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Symbols.FunctionDef)`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L24)
- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.Resolve(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Symbols.FunctionDef, Ara3D.Geometry.Optimizer.TirArrayIdentity, Ara3D.Geometry.CSharpWriter.IStorageTarget, bool, bool, Ara3D.Geometry.Compiler.Checking.TirFacts, System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Symbols.ParameterDef>)`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L34)

## StackRefusal

[`Ara3D.Geometry.CSharpWriter.TirStorageResolver.StackRefusal`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L139)

- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.StackRefusal.Budget`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L152)
- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.StackRefusal.Captured`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L148)
- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.StackRefusal.CountEmpty`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L144)
- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.StackRefusal.CountTooLarge`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L145)
- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.StackRefusal.CountUnknown`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L143)
- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.StackRefusal.Cycle`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L153)
- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.StackRefusal.ElementUnknown`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L146)
- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.StackRefusal.Escapes`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L149)
- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.StackRefusal.Frames`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L151)
- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.StackRefusal.Kind`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L142)
- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.StackRefusal.Lifetime`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L150)
- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.StackRefusal.Managed`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L147)
- [`Ara3D.Geometry.CSharpWriter.TirStorageResolver.StackRefusal.Prefix`](../../writers/Plato.CSharpWriter/Optimization/TirStorageResolver.cs#L141)

## TirStorageScope

[`Ara3D.Geometry.CSharpWriter.TirStorageScope`](../../writers/Plato.CSharpWriter/Optimization/TirStorageScope.cs#L9)

- [`Ara3D.Geometry.CSharpWriter.TirStorageScope.Body`](../../writers/Plato.CSharpWriter/Optimization/TirStorageScope.cs#L11)
- [`Ara3D.Geometry.CSharpWriter.TirStorageScope.Children`](../../writers/Plato.CSharpWriter/Optimization/TirStorageScope.cs#L17)
- [`Ara3D.Geometry.CSharpWriter.TirStorageScope.Plan`](../../writers/Plato.CSharpWriter/Optimization/TirStorageScope.cs#L12)
- [`Ara3D.Geometry.CSharpWriter.TirStorageScope.ToString()`](../../writers/Plato.CSharpWriter/Optimization/TirStorageScope.cs#L21)
- [`Ara3D.Geometry.CSharpWriter.TirStorageScope.WithChildren(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../writers/Plato.CSharpWriter/Optimization/TirStorageScope.cs#L19)

## TirTwinCall

[`Ara3D.Geometry.CSharpWriter.TirTwinCall`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L29)

- [`Ara3D.Geometry.CSharpWriter.TirTwinCall.Borrowed`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L34)
- [`Ara3D.Geometry.CSharpWriter.TirTwinCall.Call`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L31)
- [`Ara3D.Geometry.CSharpWriter.TirTwinCall.Children`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L40)
- [`Ara3D.Geometry.CSharpWriter.TirTwinCall.ToString()`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L45)
- [`Ara3D.Geometry.CSharpWriter.TirTwinCall.TwinClass`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L32)
- [`Ara3D.Geometry.CSharpWriter.TirTwinCall.TwinName`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L33)
- [`Ara3D.Geometry.CSharpWriter.TirTwinCall.WithChildren(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../writers/Plato.CSharpWriter/Optimization/TirRepresent.cs#L42)

## TwinRoute

[`Ara3D.Geometry.CSharpWriter.TwinRoute`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L27)

- [`Ara3D.Geometry.CSharpWriter.TwinRoute.Borrowed`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L27)
- [`Ara3D.Geometry.CSharpWriter.TwinRoute.TwinClass`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L27)
- [`Ara3D.Geometry.CSharpWriter.TwinRoute.TwinName`](../../writers/Plato.CSharpWriter/Optimization/StorageChecker.cs#L27)

## BindingFacts

[`Ara3D.Geometry.Optimizer.BindingFacts`](../../src/Plato.Optimizer/TirOwnership.cs#L14)

- [`Ara3D.Geometry.Optimizer.BindingFacts.Aliased`](../../src/Plato.Optimizer/TirOwnership.cs#L29)
- [`Ara3D.Geometry.Optimizer.BindingFacts.AssignedLoops`](../../src/Plato.Optimizer/TirOwnership.cs#L40)
- [`Ara3D.Geometry.Optimizer.BindingFacts.Captured`](../../src/Plato.Optimizer/TirOwnership.cs#L26)
- [`Ara3D.Geometry.Optimizer.BindingFacts.Declarations`](../../src/Plato.Optimizer/TirOwnership.cs#L31)
- [`Ara3D.Geometry.Optimizer.BindingFacts.DeclaredLoops`](../../src/Plato.Optimizer/TirOwnership.cs#L34)
- [`Ara3D.Geometry.Optimizer.BindingFacts.Fresh`](../../src/Plato.Optimizer/TirOwnership.cs#L21)
- [`Ara3D.Geometry.Optimizer.BindingFacts.LoopCarried`](../../src/Plato.Optimizer/TirOwnership.cs#L44)
- [`Ara3D.Geometry.Optimizer.BindingFacts.Uses`](../../src/Plato.Optimizer/TirOwnership.cs#L37)

## ComponentReceiverBinding

[`Ara3D.Geometry.Optimizer.ComponentReceiverBinding`](../../src/Plato.Optimizer/ComponentReceiverBinding.cs#L26)

- [`Ara3D.Geometry.Optimizer.ComponentReceiverBinding.Rewrite(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.PassContext)`](../../src/Plato.Optimizer/ComponentReceiverBinding.cs#L28)

## ConstantCounts

[`Ara3D.Geometry.Optimizer.ConstantCounts`](../../src/Plato.Optimizer/ConstantCounts.cs#L34)

- [`Ara3D.Geometry.Optimizer.ConstantCounts.AccumulatorBudget`](../../src/Plato.Optimizer/ConstantCounts.cs#L37)
- [`Ara3D.Geometry.Optimizer.ConstantCounts.FixedFields(Ara3D.Geometry.Compiler.Compilation, string)`](../../src/Plato.Optimizer/ConstantCounts.cs#L61)
- [`Ara3D.Geometry.Optimizer.ConstantCounts.Rewrite(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.PassContext)`](../../src/Plato.Optimizer/ConstantCounts.cs#L39)

## ComponentField

[`Ara3D.Geometry.Optimizer.ConstantCounts.ComponentField`](../../src/Plato.Optimizer/ConstantCounts.cs#L54)

- [`Ara3D.Geometry.Optimizer.ConstantCounts.ComponentField.Name`](../../src/Plato.Optimizer/ConstantCounts.cs#L54)
- [`Ara3D.Geometry.Optimizer.ConstantCounts.ComponentField.TypeName`](../../src/Plato.Optimizer/ConstantCounts.cs#L54)

## FusionContext

[`Ara3D.Geometry.Optimizer.FusionContext`](../../src/Plato.Optimizer/TirFusion.cs#L285)

- [`Ara3D.Geometry.Optimizer.FusionContext.At(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Symbols.Symbol)`](../../src/Plato.Optimizer/TirFusion.cs#L319)
- [`Ara3D.Geometry.Optimizer.FusionContext.Boolean(bool, Ara3D.Geometry.Compiler.Symbols.Symbol)`](../../src/Plato.Optimizer/TirFusion.cs#L340)
- [`Ara3D.Geometry.Optimizer.FusionContext.BooleanType`](../../src/Plato.Optimizer/TirFusion.cs#L289)
- [`Ara3D.Geometry.Optimizer.FusionContext.Call(string, System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>, Ara3D.Geometry.Compiler.Symbols.TypeExpression, Ara3D.Geometry.Compiler.Symbols.Symbol)`](../../src/Plato.Optimizer/TirFusion.cs#L325)
- [`Ara3D.Geometry.Optimizer.FusionContext.Facts`](../../src/Plato.Optimizer/TirFusion.cs#L293)
- [`Ara3D.Geometry.Optimizer.FusionContext.FreshIndexParam()`](../../src/Plato.Optimizer/TirFusion.cs#L303)
- [`Ara3D.Geometry.Optimizer.FusionContext.Integer(long, Ara3D.Geometry.Compiler.Symbols.Symbol)`](../../src/Plato.Optimizer/TirFusion.cs#L328)
- [`Ara3D.Geometry.Optimizer.FusionContext.IntegerType`](../../src/Plato.Optimizer/TirFusion.cs#L288)
- [`Ara3D.Geometry.Optimizer.FusionContext.IsStandard(Ara3D.Geometry.Compiler.Symbols.FunctionDef, string)`](../../src/Plato.Optimizer/TirFusion.cs#L337)
- [`Ara3D.Geometry.Optimizer.FusionContext.Lambda(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Symbols.ParameterDef>, Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Symbols.TypeExpression)`](../../src/Plato.Optimizer/TirFusion.cs#L308)
- [`Ara3D.Geometry.Optimizer.FusionContext.MapRange(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Symbols.TypeExpression, Ara3D.Geometry.Compiler.Symbols.Symbol)`](../../src/Plato.Optimizer/TirFusion.cs#L316)
- [`Ara3D.Geometry.Optimizer.FusionContext.MayBeArrayOperation(Ara3D.Geometry.Compiler.Checking.TirCall)`](../../src/Plato.Optimizer/TirFusion.cs#L331)
- [`Ara3D.Geometry.Optimizer.FusionContext.Standard(string)`](../../src/Plato.Optimizer/TirFusion.cs#L333)

## IStatementInlineHost

[`Ara3D.Geometry.Optimizer.IStatementInlineHost`](../../src/Plato.Optimizer/ITirInlineHost.cs#L55)

- [`Ara3D.Geometry.Optimizer.IStatementInlineHost.ExposeForStatementInlining(Ara3D.Geometry.Compiler.Checking.TirFunction, object)`](../../src/Plato.Optimizer/ITirInlineHost.cs#L64)
- [`Ara3D.Geometry.Optimizer.IStatementInlineHost.RemainingStatementGrowth`](../../src/Plato.Optimizer/ITirInlineHost.cs#L60)
- [`Ara3D.Geometry.Optimizer.IStatementInlineHost.StatementNodeBudget`](../../src/Plato.Optimizer/ITirInlineHost.cs#L57)

## ISumRefinementHost

[`Ara3D.Geometry.Optimizer.ISumRefinementHost`](../../src/Plato.Optimizer/ISumRefinementHost.cs#L19)

- [`Ara3D.Geometry.Optimizer.ISumRefinementHost.Memo<T>(object, System.Func<T>)`](../../src/Plato.Optimizer/ISumRefinementHost.cs#L28)
- [`Ara3D.Geometry.Optimizer.ISumRefinementHost.RequestClone(Ara3D.Geometry.Compiler.Symbols.FunctionDef, string, Ara3D.Geometry.Compiler.Checking.TirFunction, System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Optimizer.SumFact>)`](../../src/Plato.Optimizer/ISumRefinementHost.cs#L24)

## ITirInlineHost

[`Ara3D.Geometry.Optimizer.ITirInlineHost`](../../src/Plato.Optimizer/ITirInlineHost.cs#L12)

- [`Ara3D.Geometry.Optimizer.ITirInlineHost.Compilation`](../../src/Plato.Optimizer/ITirInlineHost.cs#L31)
- [`Ara3D.Geometry.Optimizer.ITirInlineHost.InlineCalls`](../../src/Plato.Optimizer/ITirInlineHost.cs#L14)
- [`Ara3D.Geometry.Optimizer.ITirInlineHost.InlineReport`](../../src/Plato.Optimizer/ITirInlineHost.cs#L29)
- [`Ara3D.Geometry.Optimizer.ITirInlineHost.InlineScalarBodies`](../../src/Plato.Optimizer/ITirInlineHost.cs#L26)
- [`Ara3D.Geometry.Optimizer.ITirInlineHost.IsConcreteTypeName(string)`](../../src/Plato.Optimizer/ITirInlineHost.cs#L38)
- [`Ara3D.Geometry.Optimizer.ITirInlineHost.IsScalarPrimitiveName(string)`](../../src/Plato.Optimizer/ITirInlineHost.cs#L41)
- [`Ara3D.Geometry.Optimizer.ITirInlineHost.TryGetGroundTirByTypeName(Ara3D.Geometry.Compiler.Symbols.FunctionDef, string)`](../../src/Plato.Optimizer/ITirInlineHost.cs#L33)
- [`Ara3D.Geometry.Optimizer.ITirInlineHost.TryGetKnownMemberNames(string)`](../../src/Plato.Optimizer/ITirInlineHost.cs#L47)
- [`Ara3D.Geometry.Optimizer.ITirInlineHost.TryGetStaticTir(Ara3D.Geometry.Compiler.Symbols.FunctionDef)`](../../src/Plato.Optimizer/ITirInlineHost.cs#L35)

## ITirPass

[`Ara3D.Geometry.Optimizer.ITirPass`](../../src/Plato.Optimizer/ITirPass.cs#L43)

- [`Ara3D.Geometry.Optimizer.ITirPass.Apply(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.PassContext)`](../../src/Plato.Optimizer/ITirPass.cs#L51)
- [`Ara3D.Geometry.Optimizer.ITirPass.Label`](../../src/Plato.Optimizer/ITirPass.cs#L49)
- [`Ara3D.Geometry.Optimizer.ITirPass.Name`](../../src/Plato.Optimizer/ITirPass.cs#L46)

## InlineRefusal

[`Ara3D.Geometry.Optimizer.InlineRefusal`](../../src/Plato.Optimizer/InlineReport.cs#L13)

- [`Ara3D.Geometry.Optimizer.InlineRefusal.ArgTypeMismatch`](../../src/Plato.Optimizer/InlineReport.cs#L21)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.ArityMismatch`](../../src/Plato.Optimizer/InlineReport.cs#L24)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.CallableSignatureMismatch`](../../src/Plato.Optimizer/InlineReport.cs#L30)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.ExpansionBudget`](../../src/Plato.Optimizer/InlineReport.cs#L31)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.InsideLambda`](../../src/Plato.Optimizer/InlineReport.cs#L20)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.LambdaArgRefused`](../../src/Plato.Optimizer/InlineReport.cs#L22)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.MultiUseCompound`](../../src/Plato.Optimizer/InlineReport.cs#L23)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.MutableCapture`](../../src/Plato.Optimizer/InlineReport.cs#L29)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.NoCalleeBody`](../../src/Plato.Optimizer/InlineReport.cs#L15)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.NoGroundTir`](../../src/Plato.Optimizer/InlineReport.cs#L16)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.NotScalarBody`](../../src/Plato.Optimizer/InlineReport.cs#L27)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.NotSelfContained`](../../src/Plato.Optimizer/InlineReport.cs#L19)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.NullaryRefused`](../../src/Plato.Optimizer/InlineReport.cs#L25)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.ReturnTypeMismatch`](../../src/Plato.Optimizer/InlineReport.cs#L18)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.SelfRecursive`](../../src/Plato.Optimizer/InlineReport.cs#L26)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.StatementBody`](../../src/Plato.Optimizer/InlineReport.cs#L17)
- [`Ara3D.Geometry.Optimizer.InlineRefusal.UnknownCallable`](../../src/Plato.Optimizer/InlineReport.cs#L28)

## InlineReport

[`Ara3D.Geometry.Optimizer.InlineReport`](../../src/Plato.Optimizer/InlineReport.cs#L37)

- [`Ara3D.Geometry.Optimizer.InlineReport.BetaReductions`](../../src/Plato.Optimizer/InlineReport.cs#L48)
- [`Ara3D.Geometry.Optimizer.InlineReport.CallsInlined`](../../src/Plato.Optimizer/InlineReport.cs#L47)
- [`Ara3D.Geometry.Optimizer.InlineReport.KnownLambdasInlined`](../../src/Plato.Optimizer/InlineReport.cs#L51)
- [`Ara3D.Geometry.Optimizer.InlineReport.RecordSite(string, object, Ara3D.Geometry.Compiler.Checking.TirNode, string)`](../../src/Plato.Optimizer/InlineReport.cs#L41)
- [`Ara3D.Geometry.Optimizer.InlineReport.RefusalCount(Ara3D.Geometry.Optimizer.InlineRefusal)`](../../src/Plato.Optimizer/InlineReport.cs#L63)
- [`Ara3D.Geometry.Optimizer.InlineReport.RefusalCount(string, string, Ara3D.Geometry.Optimizer.InlineRefusal)`](../../src/Plato.Optimizer/InlineReport.cs#L68)
- [`Ara3D.Geometry.Optimizer.InlineReport.Refuse(string, string, Ara3D.Geometry.Optimizer.InlineRefusal)`](../../src/Plato.Optimizer/InlineReport.cs#L53)
- [`Ara3D.Geometry.Optimizer.InlineReport.StatementCallsInlined`](../../src/Plato.Optimizer/InlineReport.cs#L50)
- [`Ara3D.Geometry.Optimizer.InlineReport.ToTable()`](../../src/Plato.Optimizer/InlineReport.cs#L71)
- [`Ara3D.Geometry.Optimizer.InlineReport.TupleConstructorRewrites`](../../src/Plato.Optimizer/InlineReport.cs#L49)

## LeanInliningPass

[`Ara3D.Geometry.Optimizer.LeanInliningPass`](../../src/Plato.Optimizer/LeanInliningPass.cs#L20)

- [`Ara3D.Geometry.Optimizer.LeanInliningPass.Apply(System.Collections.Generic.Dictionary<string, System.Text.StringBuilder>)`](../../src/Plato.Optimizer/LeanInliningPass.cs#L58)
- [`Ara3D.Geometry.Optimizer.LeanInliningPass.Apply(string)`](../../src/Plato.Optimizer/LeanInliningPass.cs#L37)
- [`Ara3D.Geometry.Optimizer.LeanInliningPass.Attribute`](../../src/Plato.Optimizer/LeanInliningPass.cs#L22)
- [`Ara3D.Geometry.Optimizer.LeanInliningPass.IsForwarding(string)`](../../src/Plato.Optimizer/LeanInliningPass.cs#L33)

## OptimizerNodeModel

[`Ara3D.Geometry.Optimizer.OptimizerNodeModel`](../../src/Plato.Optimizer/OptimizerNodeModel.cs#L14)

- [`Ara3D.Geometry.Optimizer.OptimizerNodeModel.Instance`](../../src/Plato.Optimizer/OptimizerNodeModel.cs#L16)
- [`Ara3D.Geometry.Optimizer.OptimizerNodeModel.IsLoop(Ara3D.Geometry.Compiler.Checking.TirNode)`](../../src/Plato.Optimizer/OptimizerNodeModel.cs#L30)
- [`Ara3D.Geometry.Optimizer.OptimizerNodeModel.Names(Ara3D.Geometry.Compiler.Checking.TirNode)`](../../src/Plato.Optimizer/OptimizerNodeModel.cs#L20)
- [`Ara3D.Geometry.Optimizer.OptimizerNodeModel.UseKey(Ara3D.Geometry.Compiler.Checking.TirNode)`](../../src/Plato.Optimizer/OptimizerNodeModel.cs#L28)

## PassContext

[`Ara3D.Geometry.Optimizer.PassContext`](../../src/Plato.Optimizer/PassContext.cs#L14)

- [`Ara3D.Geometry.Optimizer.PassContext.Backend`](../../src/Plato.Optimizer/PassContext.cs#L45)
- [`Ara3D.Geometry.Optimizer.PassContext.Compilation`](../../src/Plato.Optimizer/PassContext.cs#L33)
- [`Ara3D.Geometry.Optimizer.PassContext.Facts`](../../src/Plato.Optimizer/PassContext.cs#L53)
- [`Ara3D.Geometry.Optimizer.PassContext.ForBody(string, object, System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Optimizer.SumFact>)`](../../src/Plato.Optimizer/PassContext.cs#L69)
- [`Ara3D.Geometry.Optimizer.PassContext.FunctionInfo`](../../src/Plato.Optimizer/PassContext.cs#L60)
- [`Ara3D.Geometry.Optimizer.PassContext.InlineHost`](../../src/Plato.Optimizer/PassContext.cs#L39)
- [`Ara3D.Geometry.Optimizer.PassContext.On(string)`](../../src/Plato.Optimizer/PassContext.cs#L66)
- [`Ara3D.Geometry.Optimizer.PassContext.OwnerTypeName`](../../src/Plato.Optimizer/PassContext.cs#L57)
- [`Ara3D.Geometry.Optimizer.PassContext.Seed`](../../src/Plato.Optimizer/PassContext.cs#L64)
- [`Ara3D.Geometry.Optimizer.PassContext.StableId(Ara3D.Geometry.Compiler.Symbols.FunctionDef)`](../../src/Plato.Optimizer/PassContext.cs#L76)
- [`Ara3D.Geometry.Optimizer.PassContext.Stats`](../../src/Plato.Optimizer/PassContext.cs#L42)
- [`Ara3D.Geometry.Optimizer.PassContext.Switches`](../../src/Plato.Optimizer/PassContext.cs#L36)

## PassCounters

[`Ara3D.Geometry.Optimizer.PassCounters`](../../src/Plato.Optimizer/PassCounters.cs#L16)

- [`Ara3D.Geometry.Optimizer.PassCounters.Reset()`](../../src/Plato.Optimizer/PassCounters.cs#L18)
- [`Ara3D.Geometry.Optimizer.PassCounters.Scope()`](../../src/Plato.Optimizer/PassCounters.cs#L40)

## Saved

[`Ara3D.Geometry.Optimizer.PassCounters.Saved`](../../src/Plato.Optimizer/PassCounters.cs#L27)

- [`Ara3D.Geometry.Optimizer.PassCounters.Saved.Equals(Ara3D.Geometry.Optimizer.PassCounters.Saved)`](../../src/Plato.Optimizer/PassCounters.cs#L33)
- [`Ara3D.Geometry.Optimizer.PassCounters.Saved.Equals(object)`](../../src/Plato.Optimizer/PassCounters.cs#L34)
- [`Ara3D.Geometry.Optimizer.PassCounters.Saved.GetHashCode()`](../../src/Plato.Optimizer/PassCounters.cs#L35)
- [`Ara3D.Geometry.Optimizer.PassCounters.Saved.Restore()`](../../src/Plato.Optimizer/PassCounters.cs#L32)
- [`Ara3D.Geometry.Optimizer.PassCounters.Saved.Take()`](../../src/Plato.Optimizer/PassCounters.cs#L31)
- [`Ara3D.Geometry.Optimizer.PassCounters.Saved.ToString()`](../../src/Plato.Optimizer/PassCounters.cs#L36)

## PassRegistry

[`Ara3D.Geometry.Optimizer.PassRegistry`](../../src/Plato.Optimizer/PassRegistry.cs#L14)

- [`Ara3D.Geometry.Optimizer.PassRegistry.Contains(string)`](../../src/Plato.Optimizer/PassRegistry.cs#L35)
- [`Ara3D.Geometry.Optimizer.PassRegistry.Names`](../../src/Plato.Optimizer/PassRegistry.cs#L37)
- [`Ara3D.Geometry.Optimizer.PassRegistry.Resolve(System.Collections.Generic.IEnumerable<string>)`](../../src/Plato.Optimizer/PassRegistry.cs#L40)
- [`Ara3D.Geometry.Optimizer.PassRegistry.Run(Ara3D.Geometry.Compiler.Checking.TirFunction, System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Optimizer.ITirPass>, Ara3D.Geometry.Optimizer.PassContext, System.Action<string, Ara3D.Geometry.Compiler.Checking.TirFunction>)`](../../src/Plato.Optimizer/PassRegistry.cs#L44)
- [`Ara3D.Geometry.Optimizer.PassRegistry.Shared`](../../src/Plato.Optimizer/PassRegistry.cs#L21)
- [`Ara3D.Geometry.Optimizer.PassRegistry.With(params Ara3D.Geometry.Optimizer.ITirPass[])`](../../src/Plato.Optimizer/PassRegistry.cs#L24)
- [`Ara3D.Geometry.Optimizer.PassRegistry.this[string]`](../../src/Plato.Optimizer/PassRegistry.cs#L32)

## PassStats

[`Ara3D.Geometry.Optimizer.PassStats`](../../src/Plato.Optimizer/PassContext.cs#L91)

- [`Ara3D.Geometry.Optimizer.PassStats.HoistExposingInlines`](../../src/Plato.Optimizer/PassContext.cs#L100)
- [`Ara3D.Geometry.Optimizer.PassStats.HoistedInvariants`](../../src/Plato.Optimizer/PassContext.cs#L98)
- [`Ara3D.Geometry.Optimizer.PassStats.HoistedLoops`](../../src/Plato.Optimizer/PassContext.cs#L99)
- [`Ara3D.Geometry.Optimizer.PassStats.Rewrites`](../../src/Plato.Optimizer/PassContext.cs#L95)

## SharedPasses

[`Ara3D.Geometry.Optimizer.SharedPasses`](../../src/Plato.Optimizer/SharedPasses.cs#L12)

- [`Ara3D.Geometry.Optimizer.SharedPasses.All`](../../src/Plato.Optimizer/SharedPasses.cs#L41)
- [`Ara3D.Geometry.Optimizer.SharedPasses.BindComponentReceivers`](../../src/Plato.Optimizer/SharedPasses.cs#L19)
- [`Ara3D.Geometry.Optimizer.SharedPasses.ConstantCounts`](../../src/Plato.Optimizer/SharedPasses.cs#L17)
- [`Ara3D.Geometry.Optimizer.SharedPasses.Fuse`](../../src/Plato.Optimizer/SharedPasses.cs#L23)
- [`Ara3D.Geometry.Optimizer.SharedPasses.FuseConsumers`](../../src/Plato.Optimizer/SharedPasses.cs#L25)
- [`Ara3D.Geometry.Optimizer.SharedPasses.HoistInvariants`](../../src/Plato.Optimizer/SharedPasses.cs#L39)
- [`Ara3D.Geometry.Optimizer.SharedPasses.InPlace`](../../src/Plato.Optimizer/SharedPasses.cs#L37)
- [`Ara3D.Geometry.Optimizer.SharedPasses.Inline`](../../src/Plato.Optimizer/SharedPasses.cs#L15)
- [`Ara3D.Geometry.Optimizer.SharedPasses.LowerLoops`](../../src/Plato.Optimizer/SharedPasses.cs#L33)
- [`Ara3D.Geometry.Optimizer.SharedPasses.MaterializeArrays`](../../src/Plato.Optimizer/SharedPasses.cs#L27)
- [`Ara3D.Geometry.Optimizer.SharedPasses.Presize`](../../src/Plato.Optimizer/SharedPasses.cs#L35)
- [`Ara3D.Geometry.Optimizer.SharedPasses.RefineSums`](../../src/Plato.Optimizer/SharedPasses.cs#L21)
- [`Ara3D.Geometry.Optimizer.SharedPasses.ShareCalls`](../../src/Plato.Optimizer/SharedPasses.cs#L31)
- [`Ara3D.Geometry.Optimizer.SharedPasses.SinkBindings`](../../src/Plato.Optimizer/SharedPasses.cs#L29)

## SumFact

[`Ara3D.Geometry.Optimizer.SumFact`](../../src/Plato.Optimizer/ISumRefinementHost.cs#L12)

- [`Ara3D.Geometry.Optimizer.SumFact.Key`](../../src/Plato.Optimizer/ISumRefinementHost.cs#L12)
- [`Ara3D.Geometry.Optimizer.SumFact.Set`](../../src/Plato.Optimizer/ISumRefinementHost.cs#L12)

## SwitchSet

[`Ara3D.Geometry.Optimizer.SwitchSet`](../../src/Plato.Optimizer/SwitchSet.cs#L15)

- [`Ara3D.Geometry.Optimizer.SwitchSet.Copy()`](../../src/Plato.Optimizer/SwitchSet.cs#L58)
- [`Ara3D.Geometry.Optimizer.SwitchSet.Int(string, int)`](../../src/Plato.Optimizer/SwitchSet.cs#L35)
- [`Ara3D.Geometry.Optimizer.SwitchSet.Names`](../../src/Plato.Optimizer/SwitchSet.cs#L61)
- [`Ara3D.Geometry.Optimizer.SwitchSet.On(string)`](../../src/Plato.Optimizer/SwitchSet.cs#L29)
- [`Ara3D.Geometry.Optimizer.SwitchSet.Set(string, bool)`](../../src/Plato.Optimizer/SwitchSet.cs#L37)
- [`Ara3D.Geometry.Optimizer.SwitchSet.SetValue(string, string)`](../../src/Plato.Optimizer/SwitchSet.cs#L43)
- [`Ara3D.Geometry.Optimizer.SwitchSet.ToString()`](../../src/Plato.Optimizer/SwitchSet.cs#L64)
- [`Ara3D.Geometry.Optimizer.SwitchSet.UnionWith(Ara3D.Geometry.Optimizer.SwitchSet)`](../../src/Plato.Optimizer/SwitchSet.cs#L50)
- [`Ara3D.Geometry.Optimizer.SwitchSet.Value(string)`](../../src/Plato.Optimizer/SwitchSet.cs#L32)

## TirArrayIdentity

[`Ara3D.Geometry.Optimizer.TirArrayIdentity`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L15)

- [`Ara3D.Geometry.Optimizer.TirArrayIdentity.IsFreshProducer(Ara3D.Geometry.Compiler.Checking.TirCall)`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L39)
- [`Ara3D.Geometry.Optimizer.TirArrayIdentity.IsObserver(Ara3D.Geometry.Compiler.Checking.TirCall)`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L47)
- [`Ara3D.Geometry.Optimizer.TirArrayIdentity.IsSetAt(Ara3D.Geometry.Compiler.Checking.TirCall)`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L32)

## TirArrayMaterializer

[`Ara3D.Geometry.Optimizer.TirArrayMaterializer`](../../src/Plato.Optimizer/TirArrayMaterializer.cs#L29)

- [`Ara3D.Geometry.Optimizer.TirArrayMaterializer.Rewrite(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.PassContext)`](../../src/Plato.Optimizer/TirArrayMaterializer.cs#L33)

## TirBooleanChain

[`Ara3D.Geometry.Optimizer.TirBooleanChain`](../../src/Plato.Optimizer/TirComponentNodes.cs#L60)

- [`Ara3D.Geometry.Optimizer.TirBooleanChain.Children`](../../src/Plato.Optimizer/TirComponentNodes.cs#L72)
- [`Ara3D.Geometry.Optimizer.TirBooleanChain.Op`](../../src/Plato.Optimizer/TirComponentNodes.cs#L62)
- [`Ara3D.Geometry.Optimizer.TirBooleanChain.Terms`](../../src/Plato.Optimizer/TirComponentNodes.cs#L63)
- [`Ara3D.Geometry.Optimizer.TirBooleanChain.ToString()`](../../src/Plato.Optimizer/TirComponentNodes.cs#L75)
- [`Ara3D.Geometry.Optimizer.TirBooleanChain.WithChildren(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirComponentNodes.cs#L73)

## TirComponentAccess

[`Ara3D.Geometry.Optimizer.TirComponentAccess`](../../src/Plato.Optimizer/TirComponentNodes.cs#L11)

- [`Ara3D.Geometry.Optimizer.TirComponentAccess.CastTo`](../../src/Plato.Optimizer/TirComponentNodes.cs#L15)
- [`Ara3D.Geometry.Optimizer.TirComponentAccess.Children`](../../src/Plato.Optimizer/TirComponentNodes.cs#L32)
- [`Ara3D.Geometry.Optimizer.TirComponentAccess.FieldName`](../../src/Plato.Optimizer/TirComponentNodes.cs#L14)
- [`Ara3D.Geometry.Optimizer.TirComponentAccess.Receiver`](../../src/Plato.Optimizer/TirComponentNodes.cs#L13)
- [`Ara3D.Geometry.Optimizer.TirComponentAccess.ScalarComponentPrim`](../../src/Plato.Optimizer/TirComponentNodes.cs#L21)
- [`Ara3D.Geometry.Optimizer.TirComponentAccess.ToString()`](../../src/Plato.Optimizer/TirComponentNodes.cs#L35)
- [`Ara3D.Geometry.Optimizer.TirComponentAccess.WithChildren(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirComponentNodes.cs#L33)

## TirConstructorCall

[`Ara3D.Geometry.Optimizer.TirConstructorCall`](../../src/Plato.Optimizer/TirComponentNodes.cs#L40)

- [`Ara3D.Geometry.Optimizer.TirConstructorCall.Args`](../../src/Plato.Optimizer/TirComponentNodes.cs#L43)
- [`Ara3D.Geometry.Optimizer.TirConstructorCall.Children`](../../src/Plato.Optimizer/TirComponentNodes.cs#L52)
- [`Ara3D.Geometry.Optimizer.TirConstructorCall.ToString()`](../../src/Plato.Optimizer/TirComponentNodes.cs#L55)
- [`Ara3D.Geometry.Optimizer.TirConstructorCall.TypeName`](../../src/Plato.Optimizer/TirComponentNodes.cs#L42)
- [`Ara3D.Geometry.Optimizer.TirConstructorCall.WithChildren(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirComponentNodes.cs#L53)

## TirEvaluation

[`Ara3D.Geometry.Optimizer.TirEvaluation`](../../src/Plato.Optimizer/TirEvaluation.cs#L10)

- [`Ara3D.Geometry.Optimizer.TirEvaluation.AppendTo(System.Collections.Generic.List<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirEvaluation.cs#L18)
- [`Ara3D.Geometry.Optimizer.TirEvaluation.Capture(Ara3D.Geometry.Compiler.Checking.TirNode, System.Func<Ara3D.Geometry.Compiler.Checking.TirNode, System.Collections.Generic.List<Ara3D.Geometry.Compiler.Checking.TirNode>, Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirEvaluation.cs#L39)
- [`Ara3D.Geometry.Optimizer.TirEvaluation.Conditional(Ara3D.Geometry.Compiler.Checking.TirConditional, Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Optimizer.TirEvaluation, Ara3D.Geometry.Optimizer.TirEvaluation, System.Func<Ara3D.Geometry.Compiler.Symbols.TypeExpression, Ara3D.Geometry.Compiler.Symbols.VariableDef>, System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Symbols.FunctionDef>)`](../../src/Plato.Optimizer/TirEvaluation.cs#L24)
- [`Ara3D.Geometry.Optimizer.TirEvaluation.Sequence(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Optimizer.TirEvaluation>, System.Collections.Generic.List<Ara3D.Geometry.Compiler.Checking.TirNode>, System.Func<Ara3D.Geometry.Compiler.Checking.TirNode, System.Collections.Generic.List<Ara3D.Geometry.Compiler.Checking.TirNode>, Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirEvaluation.cs#L47)
- [`Ara3D.Geometry.Optimizer.TirEvaluation.Statements`](../../src/Plato.Optimizer/TirEvaluation.cs#L12)
- [`Ara3D.Geometry.Optimizer.TirEvaluation.Value`](../../src/Plato.Optimizer/TirEvaluation.cs#L13)

## TirExactOutput

[`Ara3D.Geometry.Optimizer.TirExactOutput`](../../src/Plato.Optimizer/TirExactOutput.cs#L9)

- [`Ara3D.Geometry.Optimizer.TirExactOutput.MaximumCallbackNodes`](../../src/Plato.Optimizer/TirExactOutput.cs#L12)
- [`Ara3D.Geometry.Optimizer.TirExactOutput.TryGetWidth(Ara3D.Geometry.Optimizer.TirLoweredLoop, Ara3D.Geometry.Compiler.Compilation, out int)`](../../src/Plato.Optimizer/TirExactOutput.cs#L18)

## TirFusion

[`Ara3D.Geometry.Optimizer.TirFusion`](../../src/Plato.Optimizer/TirFusion.cs#L37)

- [`Ara3D.Geometry.Optimizer.TirFusion.CanSubstitute(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Symbols.ParameterDef, Ara3D.Geometry.Compiler.Checking.TirNode)`](../../src/Plato.Optimizer/TirFusion.cs#L241)
- [`Ara3D.Geometry.Optimizer.TirFusion.CanSubstitute(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Symbols.ParameterDef, Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Checking.TirFacts)`](../../src/Plato.Optimizer/TirFusion.cs#L252)
- [`Ara3D.Geometry.Optimizer.TirFusion.ComposeMaps(Ara3D.Geometry.Compiler.Checking.TirCall, Ara3D.Geometry.Optimizer.FusionContext)`](../../src/Plato.Optimizer/TirFusion.cs#L154)
- [`Ara3D.Geometry.Optimizer.TirFusion.FilterToFlatMap(Ara3D.Geometry.Compiler.Checking.TirCall, Ara3D.Geometry.Optimizer.FusionContext)`](../../src/Plato.Optimizer/TirFusion.cs#L103)
- [`Ara3D.Geometry.Optimizer.TirFusion.FuseMapIntoConsumer(Ara3D.Geometry.Compiler.Checking.TirCall, Ara3D.Geometry.Optimizer.FusionContext, int)`](../../src/Plato.Optimizer/TirFusion.cs#L172)
- [`Ara3D.Geometry.Optimizer.TirFusion.IsInteger(Ara3D.Geometry.Compiler.Checking.TirNode)`](../../src/Plato.Optimizer/TirFusion.cs#L266)
- [`Ara3D.Geometry.Optimizer.TirFusion.IsMapRange(Ara3D.Geometry.Compiler.Checking.TirNode, out Ara3D.Geometry.Compiler.Checking.TirCall)`](../../src/Plato.Optimizer/TirFusion.cs#L260)
- [`Ara3D.Geometry.Optimizer.TirFusion.Lambda(Ara3D.Geometry.Compiler.Checking.TirNode, int)`](../../src/Plato.Optimizer/TirFusion.cs#L225)
- [`Ara3D.Geometry.Optimizer.TirFusion.NextId`](../../src/Plato.Optimizer/TirFusion.cs#L41)
- [`Ara3D.Geometry.Optimizer.TirFusion.RangeToMapRange(Ara3D.Geometry.Compiler.Checking.TirCall, Ara3D.Geometry.Optimizer.FusionContext)`](../../src/Plato.Optimizer/TirFusion.cs#L127)
- [`Ara3D.Geometry.Optimizer.TirFusion.Rewrite(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.PassContext)`](../../src/Plato.Optimizer/TirFusion.cs#L46)
- [`Ara3D.Geometry.Optimizer.TirFusion.SmallLiteral(Ara3D.Geometry.Compiler.Checking.TirNode)`](../../src/Plato.Optimizer/TirFusion.cs#L270)
- [`Ara3D.Geometry.Optimizer.TirFusion.TakeToMapRange(Ara3D.Geometry.Compiler.Checking.TirCall, Ara3D.Geometry.Optimizer.FusionContext)`](../../src/Plato.Optimizer/TirFusion.cs#L138)
- [`Ara3D.Geometry.Optimizer.TirFusion.UnrollLimit`](../../src/Plato.Optimizer/TirFusion.cs#L44)

## TirGuardedLoop

[`Ara3D.Geometry.Optimizer.TirGuardedLoop`](../../src/Plato.Optimizer/TirGuardedLoop.cs#L8)

- [`Ara3D.Geometry.Optimizer.TirGuardedLoop.Body`](../../src/Plato.Optimizer/TirGuardedLoop.cs#L11)
- [`Ara3D.Geometry.Optimizer.TirGuardedLoop.Children`](../../src/Plato.Optimizer/TirGuardedLoop.cs#L17)
- [`Ara3D.Geometry.Optimizer.TirGuardedLoop.Test`](../../src/Plato.Optimizer/TirGuardedLoop.cs#L10)
- [`Ara3D.Geometry.Optimizer.TirGuardedLoop.ToString()`](../../src/Plato.Optimizer/TirGuardedLoop.cs#L24)
- [`Ara3D.Geometry.Optimizer.TirGuardedLoop.WithChildren(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirGuardedLoop.cs#L20)

## TirInPlaceSet

[`Ara3D.Geometry.Optimizer.TirInPlaceSet`](../../src/Plato.Optimizer/TirInPlaceSet.cs#L13)

- [`Ara3D.Geometry.Optimizer.TirInPlaceSet.Array`](../../src/Plato.Optimizer/TirInPlaceSet.cs#L15)
- [`Ara3D.Geometry.Optimizer.TirInPlaceSet.Children`](../../src/Plato.Optimizer/TirInPlaceSet.cs#L22)
- [`Ara3D.Geometry.Optimizer.TirInPlaceSet.Index`](../../src/Plato.Optimizer/TirInPlaceSet.cs#L16)
- [`Ara3D.Geometry.Optimizer.TirInPlaceSet.ToString()`](../../src/Plato.Optimizer/TirInPlaceSet.cs#L27)
- [`Ara3D.Geometry.Optimizer.TirInPlaceSet.Value`](../../src/Plato.Optimizer/TirInPlaceSet.cs#L17)
- [`Ara3D.Geometry.Optimizer.TirInPlaceSet.WithChildren(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirInPlaceSet.cs#L24)

## TirInPlaceUpdates

[`Ara3D.Geometry.Optimizer.TirInPlaceUpdates`](../../src/Plato.Optimizer/TirInPlaceUpdates.cs#L16)

- [`Ara3D.Geometry.Optimizer.TirInPlaceUpdates.Apply(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Optimizer.TirArrayIdentity, Ara3D.Geometry.Compiler.Checking.TirFacts, out int)`](../../src/Plato.Optimizer/TirInPlaceUpdates.cs#L31)
- [`Ara3D.Geometry.Optimizer.TirInPlaceUpdates.Rewrite(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.PassContext)`](../../src/Plato.Optimizer/TirInPlaceUpdates.cs#L18)

## TirInlineBinding

[`Ara3D.Geometry.Optimizer.TirInlineBinding`](../../src/Plato.Optimizer/TirInlineBinding.cs#L8)

- [`Ara3D.Geometry.Optimizer.TirInlineBinding.Children`](../../src/Plato.Optimizer/TirInlineBinding.cs#L17)
- [`Ara3D.Geometry.Optimizer.TirInlineBinding.Def`](../../src/Plato.Optimizer/TirInlineBinding.cs#L10)
- [`Ara3D.Geometry.Optimizer.TirInlineBinding.ToString()`](../../src/Plato.Optimizer/TirInlineBinding.cs#L22)
- [`Ara3D.Geometry.Optimizer.TirInlineBinding.Value`](../../src/Plato.Optimizer/TirInlineBinding.cs#L11)
- [`Ara3D.Geometry.Optimizer.TirInlineBinding.WithChildren(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirInlineBinding.cs#L19)

## TirInlineCloner

[`Ara3D.Geometry.Optimizer.TirInlineCloner`](../../src/Plato.Optimizer/TirInlineCloner.cs#L10)

- [`Ara3D.Geometry.Optimizer.TirInlineCloner.Clone(Ara3D.Geometry.Compiler.Checking.TirNode, System.Collections.Generic.IReadOnlyDictionary<Ara3D.Geometry.Compiler.Symbols.ParameterDef, Ara3D.Geometry.Compiler.Checking.TirNode>, Ara3D.Geometry.Compiler.Symbols.VariableDef, System.Func<Ara3D.Geometry.Compiler.Symbols.TypeExpression, Ara3D.Geometry.Compiler.Symbols.VariableDef>)`](../../src/Plato.Optimizer/TirInlineCloner.cs#L20)
- [`Ara3D.Geometry.Optimizer.TirInlineCloner.RedirectReturns(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Symbols.VariableDef)`](../../src/Plato.Optimizer/TirInlineCloner.cs#L12)

## TirInlineExit

[`Ara3D.Geometry.Optimizer.TirInlineExit`](../../src/Plato.Optimizer/TirInlineRegion.cs#L25)

- [`Ara3D.Geometry.Optimizer.TirInlineExit.Children`](../../src/Plato.Optimizer/TirInlineRegion.cs#L34)
- [`Ara3D.Geometry.Optimizer.TirInlineExit.Result`](../../src/Plato.Optimizer/TirInlineRegion.cs#L27)
- [`Ara3D.Geometry.Optimizer.TirInlineExit.ToString()`](../../src/Plato.Optimizer/TirInlineRegion.cs#L37)
- [`Ara3D.Geometry.Optimizer.TirInlineExit.Value`](../../src/Plato.Optimizer/TirInlineRegion.cs#L28)
- [`Ara3D.Geometry.Optimizer.TirInlineExit.WithChildren(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirInlineRegion.cs#L35)

## TirInlineRegion

[`Ara3D.Geometry.Optimizer.TirInlineRegion`](../../src/Plato.Optimizer/TirInlineRegion.cs#L8)

- [`Ara3D.Geometry.Optimizer.TirInlineRegion.Ancestry`](../../src/Plato.Optimizer/TirInlineRegion.cs#L12)
- [`Ara3D.Geometry.Optimizer.TirInlineRegion.Body`](../../src/Plato.Optimizer/TirInlineRegion.cs#L11)
- [`Ara3D.Geometry.Optimizer.TirInlineRegion.Children`](../../src/Plato.Optimizer/TirInlineRegion.cs#L19)
- [`Ara3D.Geometry.Optimizer.TirInlineRegion.ExitLabel`](../../src/Plato.Optimizer/TirInlineRegion.cs#L13)
- [`Ara3D.Geometry.Optimizer.TirInlineRegion.Result`](../../src/Plato.Optimizer/TirInlineRegion.cs#L10)
- [`Ara3D.Geometry.Optimizer.TirInlineRegion.ToString()`](../../src/Plato.Optimizer/TirInlineRegion.cs#L22)
- [`Ara3D.Geometry.Optimizer.TirInlineRegion.WithChildren(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirInlineRegion.cs#L20)

## TirInliner

[`Ara3D.Geometry.Optimizer.TirInliner`](../../src/Plato.Optimizer/TirInliner.Callables.cs#L8)

- [`Ara3D.Geometry.Optimizer.TirInliner.Inline(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.ITirInlineHost, string, out int, Ara3D.Geometry.Compiler.Checking.TirFacts)`](../../src/Plato.Optimizer/TirInliner.cs#L59)
- [`Ara3D.Geometry.Optimizer.TirInliner.InlineStatements(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.ITirInlineHost, string, bool, bool, object, Ara3D.Geometry.Compiler.Checking.TirFacts)`](../../src/Plato.Optimizer/TirInliner.Statements.cs#L13)
- [`Ara3D.Geometry.Optimizer.TirInliner.NextRenameId`](../../src/Plato.Optimizer/TirInliner.cs#L55)

## TirIntrinsicIdentity

[`Ara3D.Geometry.Optimizer.TirIntrinsicIdentity`](../../src/Plato.Optimizer/TirIntrinsicIdentity.cs#L9)

- [`Ara3D.Geometry.Optimizer.TirIntrinsicIdentity.IsIntrinsic(Ara3D.Geometry.Compiler.Symbols.FunctionDef, Ara3D.Geometry.Compiler.Compilation, string)`](../../src/Plato.Optimizer/TirIntrinsicIdentity.cs#L11)
- [`Ara3D.Geometry.Optimizer.TirIntrinsicIdentity.MayBeArrayOperation(Ara3D.Geometry.Compiler.Checking.TirCall, Ara3D.Geometry.Compiler.Compilation)`](../../src/Plato.Optimizer/TirIntrinsicIdentity.cs#L24)

## TirLiteralUnroller

[`Ara3D.Geometry.Optimizer.TirLiteralUnroller`](../../src/Plato.Optimizer/TirLiteralUnroller.cs#L32)

- [`Ara3D.Geometry.Optimizer.TirLiteralUnroller.UnrollAllAnyOverArray(Ara3D.Geometry.Compiler.Checking.TirCall, Ara3D.Geometry.Optimizer.FusionContext, Ara3D.Geometry.Optimizer.UnrollPolicy)`](../../src/Plato.Optimizer/TirLiteralUnroller.cs#L95)
- [`Ara3D.Geometry.Optimizer.TirLiteralUnroller.UnrollMapOverArray(Ara3D.Geometry.Compiler.Checking.TirCall, Ara3D.Geometry.Optimizer.UnrollPolicy)`](../../src/Plato.Optimizer/TirLiteralUnroller.cs#L53)
- [`Ara3D.Geometry.Optimizer.TirLiteralUnroller.UnrollMapRange(Ara3D.Geometry.Compiler.Checking.TirCall, Ara3D.Geometry.Optimizer.FusionContext)`](../../src/Plato.Optimizer/TirLiteralUnroller.cs#L34)
- [`Ara3D.Geometry.Optimizer.TirLiteralUnroller.UnrollReduceOverArray(Ara3D.Geometry.Compiler.Checking.TirCall, Ara3D.Geometry.Optimizer.UnrollPolicy)`](../../src/Plato.Optimizer/TirLiteralUnroller.cs#L113)
- [`Ara3D.Geometry.Optimizer.TirLiteralUnroller.UnrollZipOverArray(Ara3D.Geometry.Compiler.Checking.TirCall, Ara3D.Geometry.Optimizer.UnrollPolicy)`](../../src/Plato.Optimizer/TirLiteralUnroller.cs#L71)

## TirLoopInvariantHoister

[`Ara3D.Geometry.Optimizer.TirLoopInvariantHoister`](../../src/Plato.Optimizer/TirLoopInvariantHoister.cs#L45)

- [`Ara3D.Geometry.Optimizer.TirLoopInvariantHoister.Rewrite(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.PassContext)`](../../src/Plato.Optimizer/TirLoopInvariantHoister.cs#L53)

## TirLoopLowerer

[`Ara3D.Geometry.Optimizer.TirLoopLowerer`](../../src/Plato.Optimizer/TirLoopLowerer.cs#L9)

- [`Ara3D.Geometry.Optimizer.TirLoopLowerer.IsRenderableConcrete(Ara3D.Geometry.Compiler.Symbols.TypeExpression)`](../../src/Plato.Optimizer/TirLoopLowerer.cs#L276)
- [`Ara3D.Geometry.Optimizer.TirLoopLowerer.NextId`](../../src/Plato.Optimizer/TirLoopLowerer.cs#L14)
- [`Ara3D.Geometry.Optimizer.TirLoopLowerer.ProducesArray(string)`](../../src/Plato.Optimizer/TirLoopLowerer.cs#L259)
- [`Ara3D.Geometry.Optimizer.TirLoopLowerer.Rewrite(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.PassContext)`](../../src/Plato.Optimizer/TirLoopLowerer.cs#L27)

## TirLoweredLoop

[`Ara3D.Geometry.Optimizer.TirLoweredLoop`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L12)

- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.Children`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L50)
- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.ElemType`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L34)
- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.Fn`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L16)
- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.Hoisted`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L28)
- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.Id`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L30)
- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.IncludeFirst`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L18)
- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.IndexSource`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L25)
- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.Kind`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L14)
- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.Seed`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L17)
- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.SourceFunction`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L31)
- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.SourceStages`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L24)
- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.Sources`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L15)
- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.TempName`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L29)
- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.ToString()`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L65)
- [`Ara3D.Geometry.Optimizer.TirLoweredLoop.WithChildren(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirLoweredLoop.cs#L53)

## TirMultiConsumerFusion

[`Ara3D.Geometry.Optimizer.TirMultiConsumerFusion`](../../src/Plato.Optimizer/TirMultiConsumerFusion.cs#L8)

- [`Ara3D.Geometry.Optimizer.TirMultiConsumerFusion.Rewrite(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.PassContext)`](../../src/Plato.Optimizer/TirMultiConsumerFusion.cs#L10)

## TirMultiReduction

[`Ara3D.Geometry.Optimizer.TirMultiReduction`](../../src/Plato.Optimizer/TirMultiReduction.cs#L7)

- [`Ara3D.Geometry.Optimizer.TirMultiReduction.Children`](../../src/Plato.Optimizer/TirMultiReduction.cs#L18)
- [`Ara3D.Geometry.Optimizer.TirMultiReduction.First`](../../src/Plato.Optimizer/TirMultiReduction.cs#L10)
- [`Ara3D.Geometry.Optimizer.TirMultiReduction.Id`](../../src/Plato.Optimizer/TirMultiReduction.cs#L12)
- [`Ara3D.Geometry.Optimizer.TirMultiReduction.Second`](../../src/Plato.Optimizer/TirMultiReduction.cs#L11)
- [`Ara3D.Geometry.Optimizer.TirMultiReduction.Source`](../../src/Plato.Optimizer/TirMultiReduction.cs#L9)
- [`Ara3D.Geometry.Optimizer.TirMultiReduction.ToString()`](../../src/Plato.Optimizer/TirMultiReduction.cs#L24)
- [`Ara3D.Geometry.Optimizer.TirMultiReduction.WithChildren(System.Collections.Generic.IReadOnlyList<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirMultiReduction.cs#L21)

## TirOwnership

[`Ara3D.Geometry.Optimizer.TirOwnership`](../../src/Plato.Optimizer/TirOwnership.cs#L57)

- [`Ara3D.Geometry.Optimizer.TirOwnership.Analyze(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Optimizer.TirArrayIdentity, Ara3D.Geometry.Compiler.Checking.TirFacts)`](../../src/Plato.Optimizer/TirOwnership.cs#L67)
- [`Ara3D.Geometry.Optimizer.TirOwnership.Of(Ara3D.Geometry.Compiler.Symbols.VariableDef)`](../../src/Plato.Optimizer/TirOwnership.cs#L71)
- [`Ara3D.Geometry.Optimizer.TirOwnership.OfParameter(Ara3D.Geometry.Compiler.Symbols.ParameterDef)`](../../src/Plato.Optimizer/TirOwnership.cs#L78)
- [`Ara3D.Geometry.Optimizer.TirOwnership.OfTemp(string)`](../../src/Plato.Optimizer/TirOwnership.cs#L75)

## TirPass

[`Ara3D.Geometry.Optimizer.TirPass`](../../src/Plato.Optimizer/ITirPass.cs#L55)

- [`Ara3D.Geometry.Optimizer.TirPass.Apply(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.PassContext)`](../../src/Plato.Optimizer/ITirPass.cs#L64)
- [`Ara3D.Geometry.Optimizer.TirPass.Label`](../../src/Plato.Optimizer/ITirPass.cs#L63)
- [`Ara3D.Geometry.Optimizer.TirPass.Name`](../../src/Plato.Optimizer/ITirPass.cs#L62)

## TirPresize

[`Ara3D.Geometry.Optimizer.TirPresize`](../../src/Plato.Optimizer/TirPresize.cs#L34)

- [`Ara3D.Geometry.Optimizer.TirPresize.Rewrite(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.PassContext)`](../../src/Plato.Optimizer/TirPresize.cs#L36)

## TirRewrite

[`Ara3D.Geometry.Optimizer.TirRewrite`](../../src/Plato.Optimizer/TirRewrite.cs#L32)

- [`Ara3D.Geometry.Optimizer.TirRewrite.CountParamUses(Ara3D.Geometry.Compiler.Checking.TirNode)`](../../src/Plato.Optimizer/TirRewrite.cs#L151)
- [`Ara3D.Geometry.Optimizer.TirRewrite.IsCheap(Ara3D.Geometry.Compiler.Checking.TirNode)`](../../src/Plato.Optimizer/TirRewrite.cs#L139)
- [`Ara3D.Geometry.Optimizer.TirRewrite.IsListType(Ara3D.Geometry.Compiler.Symbols.TypeExpression)`](../../src/Plato.Optimizer/TirRewrite.cs#L122)
- [`Ara3D.Geometry.Optimizer.TirRewrite.IsStatementNode(Ara3D.Geometry.Compiler.Checking.TirNode)`](../../src/Plato.Optimizer/TirRewrite.cs#L133)
- [`Ara3D.Geometry.Optimizer.TirRewrite.ListElementType(Ara3D.Geometry.Compiler.Symbols.TypeExpression)`](../../src/Plato.Optimizer/TirRewrite.cs#L126)
- [`Ara3D.Geometry.Optimizer.TirRewrite.Rewrite(Ara3D.Geometry.Compiler.Checking.TirNode, System.Func<Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Checking.TirNode>, System.Action<Ara3D.Geometry.Compiler.Checking.TirNode>, System.Action<Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirRewrite.cs#L37)
- [`Ara3D.Geometry.Optimizer.TirRewrite.StripCoerce(Ara3D.Geometry.Compiler.Checking.TirNode)`](../../src/Plato.Optimizer/TirRewrite.cs#L114)
- [`Ara3D.Geometry.Optimizer.TirRewrite.Substitute(Ara3D.Geometry.Compiler.Checking.TirNode, System.Collections.Generic.IReadOnlyDictionary<Ara3D.Geometry.Compiler.Symbols.ParameterDef, Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirRewrite.cs#L67)
- [`Ara3D.Geometry.Optimizer.TirRewrite.TryBetaReduce(Ara3D.Geometry.Compiler.Checking.TirInvoke, Ara3D.Geometry.Compiler.Checking.TirFacts, out Ara3D.Geometry.Compiler.Checking.TirNode, System.Func<Ara3D.Geometry.Compiler.Checking.TirNode, bool>)`](../../src/Plato.Optimizer/TirRewrite.cs#L84)

## TirSharedCalls

[`Ara3D.Geometry.Optimizer.TirSharedCalls`](../../src/Plato.Optimizer/TirSharedCalls.cs#L35)

- [`Ara3D.Geometry.Optimizer.TirSharedCalls.Rewrite(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.PassContext)`](../../src/Plato.Optimizer/TirSharedCalls.cs#L37)

## TirSinkBindingsPass

[`Ara3D.Geometry.Optimizer.TirSinkBindingsPass`](../../src/Plato.Optimizer/TirSinkBindingsPass.cs#L28)

- [`Ara3D.Geometry.Optimizer.TirSinkBindingsPass.Rewrite(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.PassContext)`](../../src/Plato.Optimizer/TirSinkBindingsPass.cs#L30)

## TirStatementRewriter

[`Ara3D.Geometry.Optimizer.TirStatementRewriter`](../../src/Plato.Optimizer/TirStatementRewriter.cs#L9)

- [`Ara3D.Geometry.Optimizer.TirStatementRewriter.Rewrite(Ara3D.Geometry.Compiler.Checking.TirNode, System.Func<Ara3D.Geometry.Compiler.Checking.TirNode, System.Collections.Generic.List<Ara3D.Geometry.Compiler.Checking.TirNode>, Ara3D.Geometry.Compiler.Checking.TirNode>, System.Func<Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Compiler.Checking.TirNode>, System.Func<Ara3D.Geometry.Optimizer.TirInlineRegion, Ara3D.Geometry.Compiler.Checking.TirNode>)`](../../src/Plato.Optimizer/TirStatementRewriter.cs#L11)

## TirSumRefinement

[`Ara3D.Geometry.Optimizer.TirSumRefinement`](../../src/Plato.Optimizer/TirSumRefinement.cs#L49)

- [`Ara3D.Geometry.Optimizer.TirSumRefinement.ClonesSwitch`](../../src/Plato.Optimizer/TirSumRefinement.cs#L53)
- [`Ara3D.Geometry.Optimizer.TirSumRefinement.DefaultMaxClones`](../../src/Plato.Optimizer/TirSumRefinement.cs#L56)
- [`Ara3D.Geometry.Optimizer.TirSumRefinement.InlineNodeBudget`](../../src/Plato.Optimizer/TirSumRefinement.cs#L55)
- [`Ara3D.Geometry.Optimizer.TirSumRefinement.MaxInlineDepth`](../../src/Plato.Optimizer/TirSumRefinement.cs#L54)
- [`Ara3D.Geometry.Optimizer.TirSumRefinement.NormalizeBodyNodes`](../../src/Plato.Optimizer/TirSumRefinement.cs#L58)
- [`Ara3D.Geometry.Optimizer.TirSumRefinement.Rewrite(Ara3D.Geometry.Compiler.Checking.TirFunction, Ara3D.Geometry.Optimizer.PassContext)`](../../src/Plato.Optimizer/TirSumRefinement.cs#L62)
- [`Ara3D.Geometry.Optimizer.TirSumRefinement.SplitSwitch`](../../src/Plato.Optimizer/TirSumRefinement.cs#L52)
- [`Ara3D.Geometry.Optimizer.TirSumRefinement.SubjectsDepth`](../../src/Plato.Optimizer/TirSumRefinement.cs#L59)
- [`Ara3D.Geometry.Optimizer.TirSumRefinement.SubjectsPerBody`](../../src/Plato.Optimizer/TirSumRefinement.cs#L60)
- [`Ara3D.Geometry.Optimizer.TirSumRefinement.Switch`](../../src/Plato.Optimizer/TirSumRefinement.cs#L51)
- [`Ara3D.Geometry.Optimizer.TirSumRefinement.TryReadCaseTest(Ara3D.Geometry.Compiler.Checking.TirNode, out Ara3D.Geometry.Compiler.Checking.TirNode, out Ara3D.Geometry.Compiler.Symbols.TypeDef, out Ara3D.Geometry.Compiler.Symbols.SumCaseDef)`](../../src/Plato.Optimizer/TirSumRefinement.cs#L84)

## Subject

[`Ara3D.Geometry.Optimizer.TirSumRefinement.Subject`](../../src/Plato.Optimizer/TirSumRefinement.cs#L101)

- [`Ara3D.Geometry.Optimizer.TirSumRefinement.Subject.Key`](../../src/Plato.Optimizer/TirSumRefinement.cs#L101)
- [`Ara3D.Geometry.Optimizer.TirSumRefinement.Subject.Node`](../../src/Plato.Optimizer/TirSumRefinement.cs#L101)
- [`Ara3D.Geometry.Optimizer.TirSumRefinement.Subject.Sum`](../../src/Plato.Optimizer/TirSumRefinement.cs#L101)

## TirTempRef

[`Ara3D.Geometry.Optimizer.TirTempRef`](../../src/Plato.Optimizer/TirTempRef.cs#L10)

- [`Ara3D.Geometry.Optimizer.TirTempRef.Name`](../../src/Plato.Optimizer/TirTempRef.cs#L12)
- [`Ara3D.Geometry.Optimizer.TirTempRef.ToString()`](../../src/Plato.Optimizer/TirTempRef.cs#L14)

## TirUpdateFlow

[`Ara3D.Geometry.Optimizer.TirUpdateFlow`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L61)

- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Analyze(Ara3D.Geometry.Compiler.Checking.TirNode, Ara3D.Geometry.Optimizer.TirArrayIdentity, Ara3D.Geometry.Compiler.Checking.TirFacts)`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L106)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.CanWriteInPlace(Ara3D.Geometry.Optimizer.TirUpdateFlow.Site)`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L415)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Ownership`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L100)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Sites`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L97)

## Interval

[`Ara3D.Geometry.Optimizer.TirUpdateFlow.Interval`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L64)

- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Interval.End`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L64)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Interval.Start`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L64)

## Site

[`Ara3D.Geometry.Optimizer.TirUpdateFlow.Site`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L77)

- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Site.FreshReceiver`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L82)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Site.Index`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L79)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Site.Loops`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L83)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Site.Rejected`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L86)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Site.Statement`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L84)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Site.Threaded`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L85)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Site.Time`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L80)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Site.Var`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L81)

## Use

[`Ara3D.Geometry.Optimizer.TirUpdateFlow.Use`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L68)

- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Use.Consumer`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L72)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Use.Kind`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L70)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Use.Leaf`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L71)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Use.Loops`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L73)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.Use.Site`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L74)

## UseKind

[`Ara3D.Geometry.Optimizer.TirUpdateFlow.UseKind`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L66)

- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.UseKind.Borrow`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L66)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.UseKind.Escape`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L66)
- [`Ara3D.Geometry.Optimizer.TirUpdateFlow.UseKind.Update`](../../src/Plato.Optimizer/TirUpdateFlow.cs#L66)

## UnrollPolicy

[`Ara3D.Geometry.Optimizer.UnrollPolicy`](../../src/Plato.Optimizer/TirLiteralUnroller.cs#L193)

- [`Ara3D.Geometry.Optimizer.UnrollPolicy.AccumulatorBudget`](../../src/Plato.Optimizer/TirLiteralUnroller.cs#L193)
- [`Ara3D.Geometry.Optimizer.UnrollPolicy.Repeatable`](../../src/Plato.Optimizer/TirLiteralUnroller.cs#L193)
- [`Ara3D.Geometry.Optimizer.UnrollPolicy.WithinBudget(Ara3D.Geometry.Compiler.Checking.TirNode)`](../../src/Plato.Optimizer/TirLiteralUnroller.cs#L195)

## WriterRewriteStats

[`Ara3D.Geometry.Optimizer.WriterRewriteStats`](../../src/Plato.Optimizer/TirSinkBindingsPass.cs#L8)

- [`Ara3D.Geometry.Optimizer.WriterRewriteStats.SharedAcrossStatements`](../../src/Plato.Optimizer/TirSinkBindingsPass.cs#L11)
- [`Ara3D.Geometry.Optimizer.WriterRewriteStats.SharedInLambdas`](../../src/Plato.Optimizer/TirSinkBindingsPass.cs#L12)
- [`Ara3D.Geometry.Optimizer.WriterRewriteStats.SumArmsFolded`](../../src/Plato.Optimizer/TirSinkBindingsPass.cs#L15)
- [`Ara3D.Geometry.Optimizer.WriterRewriteStats.SumClonesRequested`](../../src/Plato.Optimizer/TirSinkBindingsPass.cs#L19)
- [`Ara3D.Geometry.Optimizer.WriterRewriteStats.SumMatchesInlined`](../../src/Plato.Optimizer/TirSinkBindingsPass.cs#L17)
- [`Ara3D.Geometry.Optimizer.WriterRewriteStats.SumSplits`](../../src/Plato.Optimizer/TirSinkBindingsPass.cs#L20)
- [`Ara3D.Geometry.Optimizer.WriterRewriteStats.SumTestsDecided`](../../src/Plato.Optimizer/TirSinkBindingsPass.cs#L14)
- [`Ara3D.Geometry.Optimizer.WriterRewriteStats.SunkAfterInlining`](../../src/Plato.Optimizer/TirSinkBindingsPass.cs#L10)
