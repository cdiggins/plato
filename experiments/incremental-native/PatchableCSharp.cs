// The C# side: a base assembly of the whole program, and one small assembly per edit that replaces its function pointers.
using System.Reflection;
using System.Runtime.Loader;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.CSharpWriter;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Compilation = Ara3D.Geometry.Compiler.Compilation;

namespace Ara3D.Geometry.IncrementalNative;

/// <summary>The same scheme as <see cref="PatchableCpp"/>: every non-generic extension method calls through a static function
/// pointer beside it. The rewriting is done here on the writer's text, since only this experiment needs it.</summary>
public sealed class PatchableCSharp
{
    private const string Usings = "global using System; global using System.Collections.Generic; global using System.Linq; global using System.Threading; global using System.Threading.Tasks;";
    private readonly CSharpWriter.CSharpWriter _writer;
    private readonly CSharpParseOptions _parse;
    private readonly AssemblyLoadContext _context = new("PatchableCSharp");
    private readonly Dictionary<string, string> _slots = new();
    private readonly IReadOnlyList<MetadataReference> _references;
    private Func<int, double> _workload = null!;
    private int _patches;

    public PatchableCSharp(Compilation compilation, NumberProfile profile, Stages stages)
    {
        _parse = new CSharpParseOptions(preprocessorSymbols: Ara3D.Geometry.Laws.CSharpProgram.ProfileSymbols(profile));
        _writer = new CSharpWriter.CSharpWriter(compilation, "unused-in-memory") { ExtensionStyle = true, Profile = profile };
        stages.Time("emit", () => _writer.WriteAll());
        var libraries = _writer.MovedMembers.Select(m => m.LibraryName).ToHashSet();
        var platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => !Path.GetFileName(p).Equals("Ara3D.Geometry.dll", StringComparison.OrdinalIgnoreCase))
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
        var image = stages.Time("compile", () => Compile("PlatoBase",
            _writer.Files.Select(f => AddSlots(Parse(f.Value.ToString()), libraries))
                .Concat(Ara3D.Geometry.Laws.CSharpProgram.IntrinsicsSources().Select(s => Parse(s.Text))).ToList(), platform)); // a list: AddSlots numbers the slots, so it must run once per file
        _references = platform.Append(MetadataReference.CreateFromImage(image)).ToList();
        stages.Time("load", () =>
        {
            var method = _context.LoadFromStream(new MemoryStream(image)).GetType("Ara3D.Geometry.IncrementalNativeWorkload", true)!.GetMethod("NoiseSum")!;
            var integer = method.GetParameters()[0].ParameterType;
            _workload = n => (double)method.ReturnType.GetField("Value")!.GetValue(method.Invoke(null, new[] { Activator.CreateInstance(integer, n) }))!;
        });
    }

    public int PatchableFunctions => _slots.Count;
    public double Run(int n) => _workload(n);

    /// <summary>Puts the new bodies into the running program, or returns why it cannot.</summary>
    public string? Patch(IReadOnlyList<FunctionDef> changed, Stages stages)
    {
        string? obstacle = null;
        var files = stages.Time("emit", () => ExtensionStyleWriter.WriteReplacements(_writer, changed, out obstacle));
        if (obstacle != null)
            return obstacle;
        var trees = files.Values.Select(text => ToPatch(Parse(text), ref obstacle)).ToList();
        if (obstacle != null)
            return obstacle;
        var image = stages.Time("compile", () => Compile($"PlatoPatch{++_patches}", trees, _references));
        stages.Time("load", () =>
        {
            foreach (var type in _context.LoadFromStream(new MemoryStream(image)).GetTypes().Where(t => t.Name.EndsWith("__Patch")))
                type.GetMethod("Apply")!.Invoke(null, null);
        });
        return null;
    }

    private SyntaxTree Parse(string text)
        => CSharpSyntaxTree.ParseText(text, _parse);

    private byte[] Compile(string name, IEnumerable<SyntaxTree> trees, IEnumerable<MetadataReference> references)
    {
        var compilation = CSharpCompilation.Create(name, trees.Append(Parse(Usings)), references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, optimizationLevel: OptimizationLevel.Release));
        using var image = new MemoryStream();
        var result = compilation.Emit(image);
        if (!result.Success)
            throw new InvalidOperationException($"{name} does not compile:\n" + string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(12)));
        return image.ToArray();
    }

    private static bool IsPatchable(MethodDeclarationSyntax m)
        => m.TypeParameterList == null && m.Modifiers.Any(SyntaxKind.StaticKeyword) && m.Modifiers.Any(SyntaxKind.PublicKeyword)
           && m.ParameterList.Parameters.All(p => p.Modifiers.All(k => k.IsKind(SyntaxKind.ThisKeyword)));

    private static string KeyOf(string type, MethodDeclarationSyntax m)
        => $"{type}.{m.Identifier.Text}({string.Join(", ", m.ParameterList.Parameters.Select(p => p.Type))})";

    private static string BodyOf(MethodDeclarationSyntax m, string name)
        => m.WithIdentifier(SyntaxFactory.Identifier(name))
            .WithParameterList(m.ParameterList.WithParameters(SyntaxFactory.SeparatedList(m.ParameterList.Parameters.Select(p => p.WithModifiers(default)))))
            .ToFullString();

    /// <summary>Each patchable method F of a library class becomes a body F__bodyN, a pointer F__slotN to it, and F, which calls the pointer.</summary>
    private SyntaxTree AddSlots(SyntaxTree tree, HashSet<string> libraries)
    {
        var root = tree.GetCompilationUnitRoot();
        var type = root.DescendantNodes().OfType<ClassDeclarationSyntax>().FirstOrDefault();
        if (type == null || !libraries.Contains(type.Identifier.Text))
            return tree;
        var members = type.Members.SelectMany(member =>
        {
            if (member is not MethodDeclarationSyntax m || !IsPatchable(m))
                return new[] { member };
            var n = _slots.Count + 1;
            var (body, slot) = ($"{m.Identifier.Text}__body{n}", $"{m.Identifier.Text}__slot{n}");
            _slots.Add(KeyOf(type.Identifier.Text, m), $"{type.Identifier.Text}.{slot}");
            var signature = string.Concat(m.ParameterList.Parameters.Select(p => p.Type + ", ")) + m.ReturnType;
            var arguments = string.Join(", ", m.ParameterList.Parameters.Select(p => p.Identifier.Text));
            return new[]
            {
                SyntaxFactory.ParseMemberDeclaration(BodyOf(m, body))!,
                SyntaxFactory.ParseMemberDeclaration($"public static unsafe delegate*<{signature}> {slot} = &{body};\n")!,
                SyntaxFactory.ParseMemberDeclaration($"[MethodImpl(AggressiveInlining)] public static unsafe {m.ReturnType} {m.Identifier.Text}{m.ParameterList} => {slot}({arguments});\n")!,
            };
        });
        return tree.WithRootAndOptions(root.ReplaceNode(type, type.WithMembers(SyntaxFactory.List(members))), _parse);
    }

    /// <summary>The replacement class as bodies plus an <c>Apply</c> that points the base program's slots at them.</summary>
    private SyntaxTree ToPatch(SyntaxTree tree, ref string? obstacle)
    {
        var root = tree.GetCompilationUnitRoot();
        var type = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
        var library = type.Identifier.Text;
        var bodies = new List<string>();
        var apply = "";
        foreach (var m in type.Members.Cast<MethodDeclarationSyntax>())
        {
            if (!IsPatchable(m) || !_slots.TryGetValue(KeyOf(library, m), out var slot))
            {
                obstacle = $"{KeyOf(library, m)} has no slot: it is generic, or its class was renamed";
                return tree;
            }
            var body = $"{m.Identifier.Text}__new{bodies.Count}";
            bodies.Add(BodyOf(m, body));
            apply += $"{slot} = &{body}; ";
        }
        var patch = SyntaxFactory.ParseMemberDeclaration($"public static class {library}__Patch {{ {string.Concat(bodies)} public static unsafe void Apply() {{ {apply} }} }}")!;
        var usingBase = SyntaxFactory.ParseCompilationUnit($"using static Ara3D.Geometry.{library};\n").Usings;
        return tree.WithRootAndOptions(root.ReplaceNode(type, patch).AddUsings(usingBase.ToArray()), _parse);
    }
}
