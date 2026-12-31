// A tool that keeps running, whose lines are read as they come.
using System.Diagnostics;
using System.Text;

namespace Ara3D.Geometry.NativeBenchmarks;

/// <summary>Disposing stops the tool.</summary>
public sealed class RunningTool : IDisposable
{
    private readonly Process _process;
    private readonly StringBuilder _errors = new();

    public RunningTool(string tool, IEnumerable<string> arguments)
    {
        _process = Process.Start(new ProcessStartInfo(tool, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true })!;
        _process.ErrorDataReceived += (_, e) =>
        {
            lock (_errors)
                _errors.AppendLine(e.Data);
        };
        _process.BeginErrorReadLine();
    }

    /// <summary>The next line of output. Waits for it.</summary>
    /// <exception cref="InvalidOperationException">None came within a minute, or the tool ended. The message has the errors it printed.</exception>
    public string ReadLine()
    {
        var line = _process.StandardOutput.ReadLineAsync();
        if (line.Wait(TimeSpan.FromMinutes(1)) && line.Result != null)
            return line.Result;
        lock (_errors)
            throw new InvalidOperationException($"{_process.StartInfo.FileName} printed no line. Its errors:\n{_errors}");
    }

    public void Dispose()
    {
        if (!_process.HasExited)
            _process.Kill(true);
        _process.WaitForExit();
        _process.Dispose();
    }
}
