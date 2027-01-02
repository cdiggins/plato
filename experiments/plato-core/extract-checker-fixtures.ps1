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

function Get-FixtureRecords([string] $Suite) {
    $path = Join-Path $Checking "$Suite.cs"
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    $root = $tree.GetRoot()
    if ($root.ContainsDiagnostics) { throw "Invalid C# in $path" }
    $nodes = $root.DescendantNodes()
    $prelude = @($nodes | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and $_.Identifier.Text -ceq 'Prelude'
    })
    $compile = @(Get-Calls $root '^CheckerTestSupport\.CompileText$')
    if ($prelude.Count -ne 1 -or $compile.Count -ne 1) { throw "Unexpected fixture wrapper in $path" }
    $prefix = Read-FixtureText $prelude[0].Initializer.Value @{}
    $wrapper = $compile[0].ArgumentList.Arguments[0].Expression
    foreach ($method in $nodes) {
        if ($method -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { continue }
        $name = $method.Identifier.Text
        $rows = @(foreach ($list in $method.AttributeLists) {
            foreach ($attr in $list.Attributes) {
                if ($attr.Name.ToString() -cin 'Test', 'TestCase') { $attr }
            }
        })
        if (!$rows.Count) { continue }
        $ordered = $name -ceq 'EveryOrderOfNamesGivesTheSameTypedIr'
        $pattern = if ($Suite -ceq 'LambdaParameterTests') { '^CheckOne$' } else { '^(Check|Errors|Tir)$' }
        $invocations = @(Get-Calls $method $pattern)
        if ($invocations.Count -ne $(if ($ordered) { 2 } else { 1 })) { throw "Unexpected helper in $name" }
        foreach ($row in $rows) {
            $line = $row.GetLocation().GetLineSpan().StartLinePosition.Line + 1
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
            if ($count -lt 1) { throw "No function for $name at $line" }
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
                [ordered]@{ suite = $Suite; method = $name; line = $line; variant = $i; expected = $expected; source = $source }
            }
        }
    }
}

$cases = @(foreach ($suite in 'NamedArgumentTests', 'CaseConstructionTests', 'LambdaParameterTests') {
    Get-FixtureRecords $suite
})
ConvertTo-Json -InputObject $cases -Depth 3 -Compress

