// Runs a tool and waits for it.
using System.ComponentModel;
using System.Diagnostics;

namespace Ara3D.Geometry.NativeBenchmarks;

public static class Processes
{
    /// <summary>The output of a tool, and how long it ran from start to exit.</summary>
    /// <exception cref="InvalidOperationException">It cannot be started, or returned something else than 0.</exception>
    public static (string Output, TimeSpan Time) Run(string tool, IEnumerable<string> arguments, string? folder = null)
    {
        var info = new ProcessStartInfo(tool, arguments)
        {
            WorkingDirectory = folder ?? "", RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        var timer = Stopwatch.StartNew();
        using var process = Start(info);
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        var time = timer.Elapsed;
        return process.ExitCode == 0 ? (output, time)
            : throw new InvalidOperationException($"{Path.GetFileName(tool)} {string.Join(" ", info.ArgumentList)}\nfailed:\n{string.Join("\n", (output + errors.Result).Split('\n').Take(20))}");
    }

    private static Process Start(ProcessStartInfo info)
    {
        try
        {
            return Process.Start(info)!;
        }
        catch (Win32Exception e)
        {
            throw new InvalidOperationException($"{info.FileName} cannot be started: {e.Message} The README of writers/Plato.LlvmWriter says where tools are looked for.", e);
        }
    }
}
