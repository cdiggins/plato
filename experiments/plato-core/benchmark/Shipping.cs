using System.Diagnostics;
using System.Text;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.CLI;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Geometry.Navigation;
using Ara3D.Parakeet;
using Ara3D.Parsing;
using Ara3D.Utils;
using Logger = Ara3D.Logging.Logger;

// In-memory equivalent of the CLI CPU generation path for one merged program.
internal static class Shipping
{
    public static void Run(string input, string output, int trials)
    {
        var bytes = File.ReadAllBytes(input);
        var path = new FilePath(input);
        var folder = new DirectoryPath(output);
        var switches = WriterSwitches.Resolve(new[] { "--cpp-roots=BootCompile" }, WriterTarget.Cpu);
        var options = CppCpuOptions.From(switches.Switches);
        var expected = Compile(bytes, path, folder, options);
        foreach (var (file, text) in expected)
            File.WriteAllText(Path.Combine(output, Path.GetFileName(file)), text);

        for (var i = -3; i < trials; ++i)
        {
            if (i >= 0 && Console.Read() != 'r')
                throw new EndOfStreamException("Expected trial request");
            var start = Stopwatch.GetTimestamp();
            var actual = Compile(bytes, path, folder, options);
            var elapsed = Stopwatch.GetElapsedTime(start);
            if (actual.Count != expected.Count || actual.Any(p => expected[p.Key] != p.Value))
                throw new Exception("Unstable shipping output");
            if (i >= 0)
                Console.WriteLine($"ns {elapsed.Ticks * 100}");
        }
    }

    private static Dictionary<string, string> Compile(byte[] bytes, FilePath path,
        DirectoryPath folder, CppCpuOptions options)
    {
        var input = new ParserInput(Encoding.UTF8.GetString(bytes), path);
        var parser = CommonParsers.PlatoParser(input, Logger.Null);
        if (parser.ErrorMessages.Count > 0 || parser.Cst?.ToAst() is not AstFile file)
            throw new Exception(string.Join(Environment.NewLine, parser.ErrorMessages));
        var compilation = new Compilation(Logger.Null, new[] { file });
        if (!compilation.CompletedCompilation)
            throw new Exception("Shipping compiler rejected the program");
        var errors = TypeFindings.CheckBeforeWriting(compilation).ToArray();
        if (errors.Length > 0)
            throw new Exception(string.Join(Environment.NewLine, errors.Select(e => e.ToString())));
        var writer = compilation.ToCpp(folder, CppDialect.Cpu, cpuOptions: options);
        var missing = writer.UnemittedReachableFromRoots();
        if (missing.Count > 0 || writer.FunctionsEmitted == 0)
            throw new Exception(string.Join(Environment.NewLine, missing));
        return writer.Files.ToDictionary(p => p.Key, p => p.Value.ToString());
    }
}
