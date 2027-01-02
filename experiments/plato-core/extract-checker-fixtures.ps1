# Read the fixture syntax only. Never load or execute the NUnit assembly.
param([Parameter(Mandatory)][string] $Checking)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
foreach ($dll in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}

# Fail on a new expression kind instead of silently approximating a fixture.
function Read-FixtureText($Expression, [hashtable] $Bindings) {
    switch ($Expression.GetType().Name) {
        LiteralExpressionSyntax {
            if ($Expression.Token.Value -is [string]) { return $Expression.Token.ValueText }
        }
        IdentifierNameSyntax {
            $name = $Expression.Identifier.ValueText
            if ($Bindings.ContainsKey($name)) { return $Bindings[$name] }
        }
        InterpolatedStringExpressionSyntax {
            $parts = foreach ($part in $Expression.Contents) {
                if ($part -is [Microsoft.CodeAnalysis.CSharp.Syntax.InterpolatedStringTextSyntax]) {
                    $part.TextToken.ValueText.Replace('{{','{').Replace('}}','}')
                } elseif (!$part.AlignmentClause -and !$part.FormatClause) {
                    Read-FixtureText $part.Expression $Bindings
                } else { throw "Unsupported interpolation $part" }
            }
            return $parts -join ''
        }
        BinaryExpressionSyntax {
            if ($Expression.OperatorToken.Text -eq '+') {
                return (Read-FixtureText $Expression.Left $Bindings) + (Read-FixtureText $Expression.Right $Bindings)
            }
        }
    }
    throw "Unsupported fixture expression $Expression"
}

function Get-Calls($Node, $Pattern) {
    $Node.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.ToString() -cmatch $Pattern
    }
}

# Keep each compilation intact, including intentionally bad sibling methods.
function New-Record($Suite, $Site, $Method, $Expected, $Text, $Variant = 0) {
    $line = $Site.GetLocation().GetLineSpan().StartLinePosition.Line + 1
    [ordered]@{ suite=$Suite; method=$Method; line=$line; variant=$Variant; expected=$Expected; source=$Text }
}

function Get-OnlyCall($Node, $Pattern) {
    $sites = @(Get-Calls $Node $Pattern)
    if ($sites.Count -ne 1) { throw "Expected one $Pattern at $($Node.SpanStart). Found $($sites.Count)" }
    $sites[0].ArgumentList.Arguments[0].Expression
}

function Read-SuiteSyntax($Suite) {
    $file = Join-Path $Checking "$Suite.cs"
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file)).GetRoot()
    if ($root.ContainsDiagnostics) { throw "Invalid C# in $file" }
    $constants = @{}
    $methods = @{}
    foreach ($node in $root.DescendantNodes()) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
            $methods[$node.Identifier.Text] = $node
        } elseif ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and
            $node.Identifier.Text -cin 'Prelude','BoundedMix','Types','Calls','Source','CleanLattice','RedundantLattice') {
            $constants[$node.Identifier.Text] = Read-FixtureText $node.Initializer.Value $constants
        }
    }
    return @{ Root = $root; Methods = $methods; Constants = $constants }
}

function Get-FixtureRows($Method) {
    foreach ($list in $Method.AttributeLists) {
        foreach ($item in $list.Attributes) {
            if ($item.Name.ToString() -cin 'Test','TestCase') { $item }
        }
    }
}

# The original three suites wrap a single function named One.
function Get-FixtureRecords([string] $Suite) {
    $syntax = Read-SuiteSyntax $Suite
    $prefix = $syntax.Constants.Prelude
    $wrapper = Get-OnlyCall $syntax.Root '^CheckerTestSupport\.CompileText$'
    foreach ($method in $syntax.Methods.Values | Sort-Object SpanStart) {
        $name = $method.Identifier.Text
        $rows = @(Get-FixtureRows $method)
        if (!$rows.Count) { continue }
        $ordered = $name -ceq 'EveryOrderOfNamesGivesTheSameTypedIr'
        $pattern = if ($Suite -ceq 'LambdaParameterTests') { '^CheckOne$' } else { '^(Check|Errors|Tir)$' }
        $invocations = @(Get-Calls $method $pattern)
        if ($invocations.Count -ne $(if ($ordered) { 2 } else { 1 })) { throw "Unexpected helper in $name" }
        foreach ($row in $rows) {
            $values = @(if ($null -ne $row.ArgumentList) {
                foreach ($arg in $row.ArgumentList.Arguments) {
                    if ($null -eq $arg.NameEquals) { Read-FixtureText $arg.Expression @{} }
                }
            })
            $expected = switch -CaseSensitive ($name) {
                'AMistakeIsReported' { $values[1].Split(':')[0] }
                'AFunctionHeldInAFieldHasNoNames' { 'CHK207' }
                'NamesThatCouldBeSwappedLaterAreRefused' { 'CHK214' }
                'EqualFunctionsThatPlaceTheNamesDifferentlyAreRefused' { 'CHK211' }
                'ABareCaseIsRefusedWithItsQualifiedForm' { 'CHK312' }
                'ACaseOfTwoGenericSumsIsAmbiguous' { 'CHK203' }
                'ABrokenBoundIsStillReported' { 'CHK206' }
                'AnUnmatchedCaseIsNotBuilt' { 'CHK' }
                'ATypeVariableHasNoFields' { 'CHK' }
                default { 'accept' }
            }
            $count = if ($ordered) { $values.Count - 1 } else { 1 }
            if ($count -lt 1) { throw "No function for $name in $Suite" }
            for ($i = 0; $i -lt $count; $i++) {
                $scope = @{}
                if ($ordered) {
                    $scope.signature = $values[0]
                    $scope.byPosition = $values[1]
                    $scope.call = $values[$i + 1]
                } elseif ($values.Count) {
                    $scope[$method.ParameterList.Parameters[0].Identifier.Text] = $values[0]
                }
                $call = $invocations[[Math]::Min($i, 1)]
                $body = Read-FixtureText $call.ArgumentList.Arguments[0].Expression $scope
                $source = Read-FixtureText $wrapper @{ Prelude = $prefix; function = $body; functions = $body }
                New-Record $Suite $row $name $expected $source $i
            }
        }
    }
}

# Only include the solver-facing cases. Optional bound checks, lint rules
# and alternate compiler policy switches aren't part of the CLI result.
$checks = @{
    FunctionConstraintTests = @{
        DeclaredBound_LicensesAMemberCallOnABareSignatureVariable='accept'
        ACallTheDeclaredBoundDoesNotSupply_IsStillReported='CHK205'
        ACallWhoseArgumentSatisfiesTheBound_Resolves='accept'
        ACallWhoseArgumentViolatesTheBound_IsRejectedAtTheCallSite='CHK206'
        TheBoundedFunctionsOwnRecursiveCall_StillResolves='accept'
        AnUnboundedFunctionVariable_StaysPermissive='accept'
    }
    TypeConstraintCheckingTests = @{
        DeclaredBound_LicensesAMemberCallOnABareTypeParameter='accept'
        MemberCallNotSuppliedByTheDeclaredBound_IsReported='CHK205'
        AnUnboundedTypeParameter_StaysPermissive='accept'
        ABoundReachedThroughConceptInheritance_LicensesTheCall='accept'
    }
    GenericSignatureVariableTests = @{
        SignatureVariableIsNeverReplacedByAFreshHole='accept'
        LambdaParameterComesFromTheHigherOrderCallNotFromASharedFieldName='accept'
    }
    ConstructionCheckerTests = @{
        AFunctionThatRepeatsItsTypesConstructor_IsRefused='RESOLVE'
        AFunctionNamedAfterAType_MayTakeOtherArguments='accept'
    }
    SealedConstructionTests = @{
        Sealing_by_a_name_that_builds_no_value_of_the_type_halts_compilation='RESOLVE'
    }
    OverloadChoiceTests = @{
        An_array_of_an_interface_leaves_the_choice_open='accept'
        A_function_is_closer_for_all_if_it_takes_the_same_there='accept'
        A_conversion_counts_while_another_argument_is_open='accept'
    }
    StructuralEqualityTests = @{}
    SingleFieldWrapCheckerTests = @{}
    NestedInterfaceReturnTests = @{}
    FunctionSelectionTests = @{}
    ForEachResolutionTests = @{}
}

function Get-SuitePrograms([string] $Suite) {
    $syntax = Read-SuiteSyntax $Suite
    $methods = $syntax.Methods
    $constants = $syntax.Constants
    if ($Suite -cin 'SingleFieldWrapCheckerTests','NestedInterfaceReturnTests','FunctionSelectionTests') {
        $source = @($syntax.Root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and $_.Identifier.Text -ceq 'Source'
        })
        if ($source.Count -ne 1) { throw "Missing Source program in $Suite" }
        $expected = if ($Suite -ceq 'FunctionSelectionTests') { 'accept' } else { 'CHK101' }
        New-Record $Suite $source[0] 'Source' $expected $constants.Source
        return
    }
    if ($Suite -cin 'ConstructionCheckerTests','SealedConstructionTests') {
        $init = @($syntax.Root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and $_.Identifier.Text -ceq 'Results'
        })
        if ($init.Count -ne 1) { throw "Missing compilation in $Suite" }
        $expression = Get-OnlyCall $init[0] '^Compile$'
        $expected = if ($Suite -ceq 'ConstructionCheckerTests') { 'CHK101' } else { 'CHK311' }
        New-Record $Suite $expression 'Results' $expected (Read-FixtureText $expression $constants)
    }
    foreach ($test in $checks[$Suite].Keys | Sort-Object) {
        if (!$methods.ContainsKey($test)) { throw "Missing test $Suite.$test" }
    }
    if ($Suite -ceq 'ForEachResolutionTests') {
        $helper = $methods.ErrorsIn
        $template = Get-OnlyCall $helper '^CheckerTestSupport\.CompileText$'
    }
    if ($Suite -ceq 'StructuralEqualityTests') {
        $writes = @(Get-Calls $methods.Codes '^File\.WriteAllText$')
        if ($writes.Count -ne 1) { throw "Missing equality template" }
        $template = $writes[0].ArgumentList.Arguments[1].Expression
    }
    foreach ($method in $methods.Values | Sort-Object SpanStart) {
        $test = $method.Identifier.Text
        foreach ($row in Get-FixtureRows $method) {
            $bindings = $constants.Clone()
            if ($null -ne $row.ArgumentList) {
                $index = 0
                foreach ($arg in $row.ArgumentList.Arguments) {
                    if ($null -ne $arg.NameEquals) { continue }
                    $param = $method.ParameterList.Parameters[$index++]
                    if ($param.Type.ToString() -ceq 'string') {
                        $bindings[$param.Identifier.Text] = Read-FixtureText $arg.Expression $constants
                    }
                }
            }
            if ($checks[$Suite].ContainsKey($test)) {
                $syntax = Get-OnlyCall $method '^(Compile|CheckerTestSupport\.CompileText)$'
                New-Record $Suite $row $test $checks[$Suite][$test] (Read-FixtureText $syntax $bindings)
            } elseif ($Suite -ceq 'StructuralEqualityTests') {
                $syntax = Get-OnlyCall $method '^Codes$'
                $bindings.body = Read-FixtureText $syntax $bindings
                $code = Read-FixtureText (Get-OnlyCall $method '^Assert\.AreEqual$') $bindings
                if (!$code) { $code = 'accept' }
                # Codes() only counts checker errors. The shipping CLI stops
                # earlier because this prelude declares Equals alone.
                if ($test -ceq 'NotEqualsOnRecordsAndArraysToo') { $code = 'RESOLVE' }
                New-Record $Suite $row $test $code (Read-FixtureText $template $bindings)
            } elseif ($Suite -ceq 'ForEachResolutionTests') {
                if ($test -ceq 'RejectsAssigningTheElement') {
                    $source = $method.Body.Statements[0].Declaration.Variables[0].Initializer.Value
                    New-Record $Suite $row $test 'RESOLVE' (Read-FixtureText $source $bindings)
                } elseif ($test -ceq 'CountsOverRange') {
                    $syntax = Get-OnlyCall $method '^CheckerTestSupport\.CompileText$'
                    New-Record $Suite $row $test 'accept' (Read-FixtureText $syntax $bindings)
                } else {
                    $variant = 0
                    foreach ($site in Get-Calls $method '^ErrorsIn$') {
                        $scope = $constants.Clone()
                        $argsIn = $site.ArgumentList.Arguments
                        $params = $helper.ParameterList.Parameters
                        for ($i=0; $i -lt $params.Count; $i++) {
                            $arg = if ($i -lt $argsIn.Count) { $argsIn[$i].Expression } else { $params[$i].Default.Value }
                            $scope[$params[$i].Identifier.Text] = Read-FixtureText $arg $bindings
                        }
                        $code = if ($site.Parent.Parent.Arguments[1].Expression.ToString() -ceq 'Is.Empty') { 'accept' } else { 'CHK' }
                        New-Record $Suite $row $test $code (Read-FixtureText $template $scope) $variant
                        $variant++
                    }
                    if (!$variant) { throw "No ErrorsIn calls in $test" }
                }
            }
        }
    }
}

# CheckFixture reads each file as a separate program. Keep the original
# bytes (including any BOM) and the NUnit marker from the first line.
function Get-FilePrograms([string] $Suite, [string] $DirectoryMethod) {
    $syntax = Read-SuiteSyntax $Suite
    $folder = Get-OnlyCall $syntax.Methods[$DirectoryMethod] '^CheckerTestSupport\.FindFolder$'
    $tests = Split-Path (Split-Path $Checking)
    $root = Join-Path $tests (Read-FixtureText $folder @{})
    $seen = @{}
    foreach ($test in 'Positive_CompilesWithoutDiagnostics','Negative_RaisesExpectedDiagnostic') {
        foreach ($site in Get-FixtureRows $syntax.Methods[$test]) {
            $file = Read-FixtureText $site.ArgumentList.Arguments[0].Expression @{}
            if ($seen.ContainsKey($file)) { throw "Duplicate $Suite fixture $file" }
            $seen[$file] = $true
            $path = Join-Path $root $file
            $text = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($path))
            $expected = 'accept'
            if ($test -ceq 'Negative_RaisesExpectedDiagnostic') {
                $expected = [regex]::Match($text.Split([char]10)[0], 'CHK\d{3}').Value
                if (!$expected) { throw "No first-line diagnostic in $file" }
            }
            New-Record $Suite $site $file $expected $text
        }
    }
    # Other direct CheckFixture calls repeat the positive programs. The
    # restricted-generic diagnostic uses a policy the CLI does not enable.
    if ($Suite -ceq 'SumTypeCheckingTests') {
        $test = $syntax.Methods.GenericSum_BareTypeParameterInASignature_NamesTheDollarSpelling
        $site = Get-OnlyCall $test '^CheckFixture$'
        $file = Read-FixtureText $site @{}
        $text = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes((Join-Path $root $file)))
        New-Record $Suite $site $file 'RESOLVE' $text
    }
}

# Both hierarchy examples must compile. Lint and diagram output have
# separate consumers and are not part of this checker comparison.
function Get-HierarchyPrograms {
    $suite = 'ConceptHierarchyTests'
    $syntax = Read-SuiteSyntax $suite
    foreach ($test in 'RedundantInheritIsReportedAsLint016','CleanLatticeHasNoLint016') {
        $site = Get-OnlyCall $syntax.Methods[$test] '^Lint$'
        New-Record $suite $site $test 'accept' (Read-FixtureText $site $syntax.Constants)
    }
}

# ModuleCheckerTests.Check requires every program to type check before
# examining optional module warnings. Compare only that shared contract.
function Read-ModuleFile($Tuple, $Bindings) {
    if ($Tuple.GetType().Name -ne 'TupleExpressionSyntax' -or $Tuple.Arguments.Count -ne 2) {
        throw "Expected a path and source pair in $Tuple"
    }
    @{ path = Read-FixtureText $Tuple.Arguments[0].Expression $Bindings
       source = Read-FixtureText $Tuple.Arguments[1].Expression $Bindings }
}

function Get-ModulePrograms {
    $suite = 'ModuleCheckerTests'
    $syntax = Read-SuiteSyntax $suite
    $shared = @{}
    foreach ($node in $syntax.Root.DescendantNodes()) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and
            $node.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $shared[$node.Identifier.Text] = $node.Initializer.Value
        }
    }
    $append = Get-OnlyCall $syntax.Methods.LinesWithPairs '^Pairs\.Append$'
    foreach ($method in $syntax.Methods.Values | Sort-Object SpanStart) {
        $name = $method.Identifier.Text
        foreach ($row in Get-FixtureRows $method) {
            $scope = @{}
            foreach ($node in $method.DescendantNodes()) {
                if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and
                    $node.Parent.Parent.Modifiers.ToString() -ceq 'const') {
                    $scope[$node.Identifier.Text] = Read-FixtureText $node.Initializer.Value $scope
                }
            }
            $cases = @(Get-Calls $method '^Check$')
            $with = @(Get-Calls $method '^With$')
            if ($with.Count) { $cases = $with }
            if ($row.Name.ToString() -eq 'TestCase') {
                $scope.code = Read-FixtureText $row.ArgumentList.Arguments[0].Expression @{}
                $cases = @($row)
            }
            if (!$cases.Count) { throw "Missing module inputs in $name" }
            $variant = 0
            foreach ($site in $cases) {
                if ($with.Count) {
                    $scope.type = Read-FixtureText $site.ArgumentList.Arguments[0].Expression @{}
                    $site = Get-Calls $method '^Check$'
                }
                $tuples = if ($scope.ContainsKey('code')) {
                    $shared.Pairs.Expressions
                    $append
                } else {
                    foreach ($arg in $site.ArgumentList.Arguments) {
                        $expr = $arg.Expression
                        if ($shared.ContainsKey($expr.ToString())) { $shared[$expr.ToString()] } else { $expr }
                    }
                }
                $record = New-Record $suite $row $name 'accept' '' $variant
                $record.Remove('source')
                $record.files = @(
                    Read-ModuleFile $shared.Core @{}
                    foreach ($tuple in $tuples) { Read-ModuleFile $tuple $scope }
                )
                $record
                $variant++
            }
        }
    }
}

$cases = @(
    Get-ModulePrograms
    Get-FilePrograms 'SumTypeCheckingTests' 'SumDir'
    Get-FilePrograms 'ExistentialConceptCheckerTests' 'FixtureDir'
    Get-HierarchyPrograms
    foreach ($suite in 'NamedArgumentTests', 'CaseConstructionTests', 'LambdaParameterTests') {
        Get-FixtureRecords $suite
    }
    foreach ($suite in $checks.Keys | Sort-Object) { Get-SuitePrograms $suite }
)
ConvertTo-Json -InputObject $cases -Depth 5 -Compress
