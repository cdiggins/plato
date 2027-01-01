using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Compiler.Analysis;

/// <summary>Opt-in advice for authored calls. Never rewrites code or changes strict lint decisions.</summary>
public static class CallStyle
{
    public static void Check(Linter lint)
    {
        var compilation = lint.Compilation;
        var unique = compilation.FunctionDefinitions.GroupBy(f => f.Name)
            .Where(g => g.Count() == 1).Select(g => g.Key).ToHashSet();
        unique.ExceptWith(compilation.TypeDefinitions.SelectMany(t => t.Fields).Select(f => f.Name));
        foreach (var result in compilation.TypeCheckResults.Where(r => r.Succeeded))
        {
            var tables = new Dictionary<string, HashSet<string>>();
            foreach (var pair in result.ResolvedCalls)
            {
                var call = pair.Key;
                var target = pair.Value;
                if (target.Callee == null) continue;
                if (target.Callee.Name == "At" && target.Arguments.Count == 2 &&
                    target.Arguments[1] is ParameterRefSymbol index &&
                    result.Normalized.Parameters.Contains(index.Def) &&
                    result.TypeOf(index)?.Def?.Name == "Integer")
                {
                    var table = TableName(target.Arguments[0]);
                    if (string.IsNullOrWhiteSpace(table)) continue;
                    if (!tables.TryGetValue(index.Def.Name, out var uses))
                        tables[index.Def.Name] = uses = new HashSet<string>();
                    uses.Add(table.Trim());
                }
                if (!CanChain(target, unique)) continue;
                // Normalization rebuilds the call but keeps its function group reference.
                var location = lint.GetLocation(call.Function);
                var text = location?.GetRange()?.Text.Trim();
                var name = target.Callee.Name;
                if (text != name) continue;
                var receiver = (ParameterRefSymbol)target.Arguments[0];
                var original = $"{name}({receiver.Def.Name})";
                lint.Add(location, "STYLE001", LintSeverity.Info, $"Consider {receiver.Def.Name}.{name} for {original}");
            }
            foreach (var item in tables.Where(t => t.Value.Count > 1))
                lint.Add(result.Function, "STYLE002", LintSeverity.Warning,
                    $"Review Integer parameter {item.Key} indexing {string.Join(", ", item.Value.OrderBy(x => x))}. Use distinct index types for independent tables.");
        }
    }

    // Track only stable named tables, including record fields such as tree.Nodes.
    private static string TableName(Expression expression)
    {
        if (expression is ParameterRefSymbol parameter) return parameter.Def.Name;
        if (expression is FunctionCall { HasArgList: false, Args.Count: 1 } field &&
            field.Args[0] is ParameterRefSymbol owner && field.Function is FunctionGroupRefSymbol member)
            return $"{owner.Def.Name}.{member.Def.Name}";
        return null;
    }

    // A single immutable parameter cannot reorder effects. Exclude builders, implicit
    // conversions, names shared by fields or overloads, and synthesized calls.
    private static bool CanChain(ResolvedCall target, HashSet<string> unique)
        => target.Call.HasArgList && target.Call.ArgNames == null &&
           target.Call.Args.Count == 1 && target.Arguments.Count == 1 &&
           target.Arguments[0] is ParameterRefSymbol &&
           target.ArgKinds.Count == 1 && target.ArgKinds[0] == ArgMatchKind.Exact &&
           Linter.IsNoArgMemberForm(target.Callee) && unique.Contains(target.Callee.Name) &&
           target.Callee.Body != null && target.Callee.Parameters[0].Type.Def.Name is not ("Buffer" or "List");
}
