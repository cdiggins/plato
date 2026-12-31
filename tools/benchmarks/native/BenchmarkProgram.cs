// The Plato programs that are built and compared, and where their sources are.
using System.Text.RegularExpressions;

namespace Ara3D.Geometry.NativeBenchmarks;

/// <param name="Edit">Text in one function of the program, and what an edit puts in its place, where # stands for a digit that is new
/// each time.</param>
/// <param name="Roots">The functions that are timed. The C++ writer is told of them too, so that it reports one it cannot write.</param>
public sealed record BenchmarkProgram(string Name, IReadOnlyList<string> Files, IReadOnlyList<string> Roots, (string Old, string New) Edit)
{
    private const string Own = "tools/benchmarks/native/programs/";
    private const string Marcher = "demos/webgpu-raymarcher/plato/";
    private const string Tracer = "demos/webgpu-raytracer/plato/";

    /// <summary>The root of the checkout that this program was built in. It stands before <see cref="All"/>, which reads it.</summary>
    public static string Repository { get; } = FindRepository();

    /// <summary>Sums and maps over arrays; a ray marcher, which is arithmetic on small records with loops and square roots; and
    /// the denoiser of a path tracer, which reads arrays of records.</summary>
    public static IReadOnlyList<BenchmarkProgram> All { get; } = new[]
    {
        Of("statistics", new[] { "Variance", "Standardized", "CubicArea" }, ("1.0 / xs.Variance.Sqrt", "1.000# / xs.Variance.Sqrt"), Own + "statistics.plato"),
        Of("marcher", new[] { "PixelColor" }, ("0.93 / (1.0", "0.93# / (1.0"), Marcher + "marcher.plato", Marcher + "scene.plato"),
        Of("denoiser", new[] { "Smoothed", "FirstEstimate", "Carried" }, ("4.0 * center.Variance", "4.# * center.Variance"),
            Tracer + "scene.plato", Tracer + "tracer.plato", Tracer + "denoiser.plato", Tracer + "triangle-guides.plato"),
    };

    /// <summary>Copies the sources to a folder, for all paths to read. One function gets another name on the way: the C++ writer's prelude
    /// defines Hash(int32_t), so the C++ of a Plato function Hash(Integer) does not compile (compiler-682).</summary>
    /// <param name="edit">The number of the edit to make, from 1 to 9, or 0 for none.</param>
    public IReadOnlyList<string> Stage(string folder, int edit = 0)
    {
        Directory.CreateDirectory(folder);
        if (edit != 0 && Files.All(f => !File.ReadAllText(f).Contains(Edit.Old)))
            throw new InvalidOperationException($"The program {Name} no longer has the text to edit: {Edit.Old}");
        return Files.Select(f =>
        {
            var copy = Path.Combine(folder, Path.GetFileName(f));
            var text = Regex.Replace(File.ReadAllText(f), @"\bHash\b", "Scrambled");
            var staged = edit == 0 ? text : text.Replace(Edit.Old, Edit.New.Replace("#", edit.ToString()));
            // A file that stays the same is left alone, as an editor would.
            if (!File.Exists(copy) || File.ReadAllText(copy) != staged)
                File.WriteAllText(copy, staged);
            return copy;
        }).ToList();
    }

    private static BenchmarkProgram Of(string name, IReadOnlyList<string> roots, (string, string) edit, params string[] files)
        => new(name, files.Prepend(Own + "core.plato").Select(f => Path.Combine(Repository, f)).ToList(), roots, edit);

    private static string FindRepository()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "Plato.sln")))
                return folder.FullName;
        throw new DirectoryNotFoundException($"No Plato.sln above {AppContext.BaseDirectory}");
    }
}
