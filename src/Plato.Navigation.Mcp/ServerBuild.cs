using System.Diagnostics;
using System.Reflection;
using Ara3D.Geometry.Navigation;

namespace PlatoNavigationMcp;

/// <summary>Which build produced an answer (plato-406). The server is long-lived and loads its
/// assemblies once: <c>plato_reload</c> re-reads SOURCE, never code, so a gate rule retired in the
/// library after the process started keeps firing until the process is restarted. Nothing in the
/// protocol used to say which build was answering, so a stale process could only be diagnosed from
/// a process list taken after the fact — and that list no longer shows a server that has since been
/// replaced. Reporting the process and the assemblies that hold the gates turns that into one call.
/// Plato.Navigation is named explicitly because it carries the checkers, so it is the assembly
/// whose age actually changes a verdict.</summary>
public static class ServerBuild
{
    public static object Describe()
        => new
        {
            processId = Environment.ProcessId,
            processStartUtc = ProcessStartUtc(),
            assemblies = new[] { typeof(ServerBuild).Assembly, typeof(StyleChecker).Assembly }
                .Select(Describe)
                .ToList()
        };

    private static object Describe(Assembly assembly)
        => new
        {
            name = assembly.GetName().Name,
            version = assembly.GetName().Version?.ToString(),
            informationalVersion =
                assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            builtUtc = BuiltUtc(assembly)
        };

    /// <summary>The file's last-write time, not the PE header timestamp: a deterministic build
    /// replaces that timestamp with a content hash, so it says nothing about when the build ran.
    /// Windows holds an exclusive lock on a loaded assembly, so this time cannot drift while the
    /// process lives — it is exactly the build this process is running.</summary>
    private static string? BuiltUtc(Assembly assembly)
        => string.IsNullOrEmpty(assembly.Location)
            ? null
            : File.GetLastWriteTimeUtc(assembly.Location).ToString("O");

    private static string? ProcessStartUtc()
    {
        try
        {
            using var self = Process.GetCurrentProcess();
            return self.StartTime.ToUniversalTime().ToString("O");
        }
        catch (Exception)
        {
            return null;
        }
    }
}
