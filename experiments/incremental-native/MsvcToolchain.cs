// Finds the newest installed MSVC and Windows SDK, and runs cl and link without vcvars, which takes seconds.
using System.Diagnostics;

namespace Ara3D.Geometry.IncrementalNative;

public sealed class MsvcToolchain
{
    private readonly string _bin;
    private readonly string _include;
    private readonly string _lib;

    /// <summary>The folder of cl and link.</summary>
    public string Bin => _bin;

    /// <summary>The folders of the C runtime and Windows import libraries, separated by semicolons, as in LIB.</summary>
    public string LibraryPath => _lib;

    public MsvcToolchain()
    {
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programs86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var tools = Directory.GetDirectories(Path.Combine(programs, "Microsoft Visual Studio"))
            .SelectMany(Directory.GetDirectories)
            .Select(edition => Path.Combine(edition, "VC", "Tools", "MSVC"))
            .Where(Directory.Exists).SelectMany(Directory.GetDirectories)
            .Where(d => File.Exists(Path.Combine(d, "bin", "Hostx64", "x64", "cl.exe")))
            .MaxBy(d => Version.Parse(Path.GetFileName(d))) ?? throw new InvalidOperationException("MSVC is not installed.");
        var kits = Path.Combine(programs86, "Windows Kits", "10");
        var sdk = Directory.GetDirectories(Path.Combine(kits, "Include"))
            .Where(d => File.Exists(Path.Combine(d, "ucrt", "crtdbg.h")))
            .Select(Path.GetFileName).MaxBy(v => Version.Parse(v!)) ?? throw new InvalidOperationException("The Windows SDK is not installed.");
        _bin = Path.Combine(tools, "bin", "Hostx64", "x64");
        _include = string.Join(";", new[] { "ucrt", "um", "shared" }.Select(d => Path.Combine(kits, "Include", sdk, d)).Prepend(Path.Combine(tools, "include")));
        _lib = string.Join(";", new[] { "ucrt", "um" }.Select(d => Path.Combine(kits, "Lib", sdk, d, "x64")).Prepend(Path.Combine(tools, "lib", "x64")));
    }

    /// <summary>Runs <c>cl</c> or <c>link</c> in a folder and waits for its output; throws with the first errors when it fails.</summary>
    public string Run(string tool, string arguments, string folder)
    {
        var info = new ProcessStartInfo(Path.Combine(_bin, tool + ".exe"), arguments)
        {
            WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        info.Environment["INCLUDE"] = _include;
        info.Environment["LIB"] = _lib;
        info.Environment["PATH"] = _bin + ";" + Environment.GetEnvironmentVariable("PATH");
        using var process = Process.Start(info)!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"{tool} failed:\n" + string.Join("\n", (output + errors.Result).Split('\n').Where(l => l.Contains("error")).Take(12)));
        return output;
    }
}
