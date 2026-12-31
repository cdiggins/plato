// Runs the LLVM tools as processes on Windows: opt, llc, and a linker.
using System.Diagnostics;
using System.Text;
using Ara3D.Geometry.IncrementalNative;

namespace Ara3D.Geometry.LlvmWriter;

/// <summary>The paths of the tools. <c>opt</c> and <c>llc</c> must be of one version.</summary>
public sealed record LlvmToolPaths(string Opt, string Llc, string Linker)
{
    /// <summary>The paths in PLATO_OPT, PLATO_LLC and PLATO_LINKER, else from the PATH, else from where the .NET SDK's Android
    /// workload keeps its LLVM. The linker is that of Visual Studio unless PLATO_LINKER names another, such as lld-link.</summary>
    /// <exception cref="InvalidOperationException">A tool was not found.</exception>
    public static LlvmToolPaths Find()
    {
        var packs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "packs");
        var workload = !Directory.Exists(packs) ? null
            : Directory.GetDirectories(packs, "*.Cross.android-x64").SelectMany(Directory.GetDirectories).Select(d => Path.Combine(d, "tools"))
                .Where(d => File.Exists(Path.Combine(d, "opt.exe")) && File.Exists(Path.Combine(d, "llc.exe"))).Order(StringComparer.Ordinal).LastOrDefault();
        return new(Tool("PLATO_OPT", "opt", workload), Tool("PLATO_LLC", "llc", workload),
            Environment.GetEnvironmentVariable("PLATO_LINKER") is { } linker ? File.Exists(linker) ? linker : OnPath(linker, null)
                    ?? throw new InvalidOperationException($"PLATO_LINKER names {linker}, which is neither a file nor on the PATH.")
                : Path.Combine(new MsvcToolchain().Bin, "link.exe"));
    }

    private static string Tool(string variable, string name, string? folder)
    {
        return Environment.GetEnvironmentVariable(variable) ?? OnPath(name, folder)
            ?? throw new InvalidOperationException($"LLVM's {name} was not found. Put it on the PATH, or its path in {variable}.");
    }

    private static string? OnPath(string name, string? otherFolder)
        => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Append(otherFolder).Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(f => Path.Combine(f!, Path.ChangeExtension(name, ".exe"))).FirstOrDefault(File.Exists);
}

public sealed class LlvmProcessTools : ILlvmTools
{
    private readonly LlvmToolPaths _paths;
    private readonly string _passes;
    private readonly string _libraries;
    private readonly string _linker;

    public string Triple => "x86_64-pc-windows-msvc";
    public string Version { get; }
    public string Settings => $"{Version}\n{Triple}\n{_passes}\n{CodeGeneration}\n{_linker}\n{_libraries}";

    // The processor is the oldest of the target, as clang and MSVC assume when they are not told of one.
    private const string CodeGeneration = "-O2 -filetype=obj -mcpu=x86-64 -fp-contract=off -function-sections";

    public LlvmProcessTools(LlvmToolPaths paths, string passes = LlvmPasses.Short)
    {
        (_paths, _passes) = (paths, passes);
        Version = VersionOf(paths.Opt) + "; " + VersionOf(paths.Llc);
        _libraries = new MsvcToolchain().LibraryPath;
        _linker = VersionOf(paths.Linker);
    }

    private static string VersionOf(string tool)
    {
        // Asking the tool costs as much as a small compilation, so the file stands for its version.
        var file = new FileInfo(tool);
        return $"{tool} {file.Length} {file.LastWriteTimeUtc.Ticks}";
    }

    public void Compile(string ir, string objectFile)
    {
        // The two run at once, so that the second starts while the first works.
        using var opt = Start(_paths.Opt, $"-passes=\"{_passes}\" -o - -", true);
        using var llc = Start(_paths.Llc, $"{CodeGeneration} -o \"{objectFile}\" -", true);
        var errors = new[] { opt.StandardError.ReadToEndAsync(), llc.StandardError.ReadToEndAsync() };
        var bitcode = Task.Run(() =>
        {
            Feed(llc, input => opt.StandardOutput.BaseStream.CopyTo(input));
        });
        Feed(opt, input => input.Write(Encoding.UTF8.GetBytes(ir)));
        Task.WaitAll(bitcode, errors[0], errors[1]);
        Finish(opt, errors[0].Result);
        Finish(llc, errors[1].Result);
    }

    public void Link(IReadOnlyList<string> objectFiles, IReadOnlyList<(string Name, string Symbol)> exports, string library)
    {
        // A command line has a limited length, so the arguments are in a file.
        var response = library + ".rsp";
        File.WriteAllLines(response, new[] { "/nologo", "/dll", "/noentry", "/opt:ref", "/incremental:no", $"/out:\"{library}\"", "ucrt.lib", "vcruntime.lib", "msvcrt.lib" }
            .Concat(_libraries.Split(';').Select(p => $"/libpath:\"{p}\""))
            .Concat(exports.Select(e => $"/export:{e.Name}={e.Symbol}"))
            .Concat(objectFiles.Select(f => $"\"{f}\"")));
        using var link = Start(_paths.Linker, $"@\"{response}\"", false);
        var errors = link.StandardError.ReadToEndAsync();
        var output = link.StandardOutput.ReadToEnd();
        Finish(link, output + errors.Result);
    }

    private static Process Start(string tool, string arguments, bool hasInput)
        => Process.Start(new ProcessStartInfo(tool, arguments)
        {
            RedirectStandardInput = hasInput, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        })!;

    // A tool that fails closes its input early. Its exit code says more than the broken pipe.
    private static void Feed(Process process, Action<Stream> write)
    {
        try
        {
            using var input = process.StandardInput.BaseStream;
            write(input);
        }
        catch (IOException)
        {
        }
    }

    private static void Finish(Process process, string output)
    {
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"{Path.GetFileName(process.StartInfo.FileName)} failed with code {process.ExitCode}:\n{string.Join("\n", output.Split('\n').Take(12))}");
    }
}
