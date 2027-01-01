using System.Diagnostics;
using System.Text;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.CLI;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Laws;
using Ara3D.Utils;
using Logger = Ara3D.Logging.Logger;

if (args.FirstOrDefault() == "--shipping")
{
    Shipping.Run(args[1], args[2], int.Parse(args[3]));
    return;
}

// Build once, outside the measurement. The generated wrapper unwraps Result in Plato.
var paired = args.ElementAtOrDefault(3) == "--paired";
var inputs = args.Skip(paired ? 4 : 3).SelectMany(dir => Directory.GetFiles(dir, "*.plato").Order());
var compilation = new Compilation(Logger.Null, inputs.Select(ReadAst).ToArray());
var program = CSharpProgram.Build(compilation, NumberProfile.TryParse("cpu64i32"), lowerLoops: true);
if (program.DegradedBodies.Count != 0)
    throw new Exception(string.Join(Environment.NewLine, program.DegradedBodies));

var wrap = program.Assembly.GetType("Ara3D.Geometry.Bytes").GetMethod("Wrap", new[] { typeof(byte[]) });
var compile = program.Assembly.GetTypes().SelectMany(t => t.GetMethods()).Single(m => m.IsStatic && m.Name == "BootOutput");
var parameters = new[] { wrap.Invoke(null, new object[] { File.ReadAllBytes(args[0]) }) };
string Run() => (string)((dynamic)compile.Invoke(null, parameters)).Value;

var expected = Run();
if (expected.Length == 0)
    throw new Exception("C# bootstrap rejected the input");
File.WriteAllText(args[1], expected, new UTF8Encoding(false));
var trials = int.Parse(args[2]);
for (var i = -3; i < trials; ++i)
{
    if (paired && i >= 0 && Console.Read() != 'r')
        throw new EndOfStreamException("Expected trial request");
    var start = Stopwatch.GetTimestamp();
    var actual = Run();
    var elapsed = Stopwatch.GetElapsedTime(start);
    if (actual != expected)
        throw new Exception("Unstable C# emission");
    if (i >= 0)
        Console.WriteLine($"ns {elapsed.Ticks * 100}");
}

static AstFile ReadAst(string path)
{
    var doc = new Document(new FilePath(Path.GetFullPath(path)), Logger.Null);
    if (doc.Ast is not AstFile file || doc.Parser.ErrorMessages.Count > 0)
        throw new Exception($"CLI rejected {path}");
    return file;
}
