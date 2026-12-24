// Compare the compiled Plato parser with the CLI's own Parakeet path.
using System.Collections;
using System.Text;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.CLI;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Laws;
using Logger = Ara3D.Logging.Logger;
using Ara3D.Parakeet;
using Ara3D.Parsing;
using Ara3D.Utils;

const string parser = "experiments/plato-parser";
var inputs = new[] { "stdlib/foundation", parser }.SelectMany(Files).ToArray();
var compilation = new Compilation(Logger.Null, inputs.Select(ReadAst).ToArray());
var program = CSharpProgram.Build(compilation, NumberProfile.TryParse("cpu64i32"), lowerLoops: true);
if (program.DegradedBodies.Count != 0)
    throw new Exception(string.Join(Environment.NewLine, program.DegradedBodies));

var wrap = program.Assembly.GetType("Ara3D.Geometry.Bytes").GetMethod("Wrap", new[] { typeof(byte[]) });
var methods = program.Assembly.GetTypes().SelectMany(t => t.GetMethods()).Where(m => m.IsStatic).ToList();
var parse = methods.Single(m => m.Name == "ParseSource");
var formula = methods.Single(m => m.Name == "ParseFormula");

dynamic Parse(byte[] source, bool expression)
    => (expression ? formula : parse).Invoke(null, new[] { wrap.Invoke(null, new object[] { source }) });

foreach (var a in Operators.BinaryOperatorToNames.Keys)
foreach (var b in Operators.BinaryOperatorToNames.Keys)
{
    var expression = $"x {a} y {b} z";
    var input = new ParserInput($"library Probe {{ F(): Integer => {expression}; }}");
    var reference = CommonParsers.PlatoParser(input, Logger.Null);
    var file = (AstFile)reference.Cst.ToAst();
    var method = (AstMethodDeclaration)file.Types.Single().Members.Single();
    var expected = Postorder(method.Body);
    var tree = Parse(Encoding.UTF8.GetBytes(expression), true);
    CheckErrors(tree, expression);
    var tokens = Rows((IEnumerable)tree.Tokens);
    var actual = string.Join(" ", Rows((IEnumerable)tree.Nodes).Select(n => (string)tokens[n.Anchor.Value].Text.Value));
    if (actual != expected)
        throw new Exception($"{expression} produced {actual}, expected {expected}");
}
Console.WriteLine("Binary operator pairs passed");

foreach (var text in new[] { new string('(', 4096) + "x" + new string(')', 4096),
    string.Join("+", Enumerable.Repeat("x", 8192)) })
    CheckErrors(Parse(Encoding.ASCII.GetBytes(text), true), "deep input");

var failures = 0;
foreach (var path in Files(parser).Concat(args.SelectMany(Files)).Distinct())
{
    try
    {
        var tree = Parse(File.ReadAllBytes(path), false);
        CheckErrors(tree, path);
        var nodes = Rows((IEnumerable)tree.Nodes);
        var tokens = Rows((IEnumerable)tree.Tokens);
        var ast = ReadAst(path);
        var expected = ast.Types.SelectMany(t => t.Members.OfType<AstMethodDeclaration>())
            .Select(m => m.Name.Text);
        var actual = nodes.Where(n => n.Kind.Value == "Method").Select(n => (string)tokens[n.Anchor.Value].Text.Value);
        if (nodes.Last().Kind.Value != "File" || !expected.SequenceEqual(actual))
            throw new Exception("Method names or file root differ");
        var operators = nodes.Where(n => n.Kind.Value == "Binary").Select(n => (string)tokens[n.Anchor.Value].Text.Value);
        if (!BinaryOrder(ast).SequenceEqual(operators))
            throw new Exception("Binary operator postorder differs");
        for (var i = 0; i < nodes.Length; i++)
        {
            var n = nodes[i];
            if (n.First.Value < 0 || n.First.Value > i || n.Start.Value > n.End.Value ||
                n.End.Value > tokens.Last().Start.Value || n.Anchor.Value >= tokens.Length)
                throw new Exception($"Invalid node {i}");
        }
        Console.WriteLine($"pass {path} ({nodes.Length} nodes)");
    }
    catch (Exception e)
    {
        ++failures;
        Console.Error.WriteLine($"FAIL {path} {e.Message}");
    }
}
return failures == 0 ? 0 : 1;

static IEnumerable<string> Files(string path)
    => File.Exists(path) ? new[] { path } : Directory.GetFiles(path, "*.plato").Order();

static AstFile ReadAst(string path)
{
    var doc = new Document(new FilePath(Path.GetFullPath(path)), Logger.Null);
    if (doc.Ast is not AstFile file || doc.Parser.ErrorMessages.Count > 0)
        throw new Exception($"CLI rejected {path}");
    return file;
}

static dynamic[] Rows(IEnumerable values) => values.Cast<dynamic>().ToArray();

static void CheckErrors(dynamic tree, string label)
{
    foreach (var problem in Rows((IEnumerable)tree.Problems))
        throw new Exception($"{label} byte {problem.Start.Value} expected {problem.Expected.Value}, found {problem.Found.Value}");
}

static string Postorder(AstNode node)
    => node is AstBinaryOp op ? $"{Postorder(op.Left)} {Postorder(op.Right)} {op.Op}" : ((AstIdentifier)node).Text;

// Some AST nodes store their subexpressions outside the Children property.
static IEnumerable<string> BinaryOrder(AstNode node)
{
    if (node == null) return Array.Empty<string>();
    return node switch
    {
        AstBinaryOp op => BinaryOrder(op.Left).Concat(BinaryOrder(op.Right)).Append(op.Op),
        AstParenthesized group => BinaryOrder(group.Inner),
        AstArrayLiteral array => array.Nodes.SelectMany(BinaryOrder),
        AstInvoke call => BinaryOrder(call.Function).Concat(call.Arguments.SelectMany(BinaryOrder)),
        _ => node.Children.SelectMany(BinaryOrder)
    };
}
