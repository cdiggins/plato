// Passes (--cpp-passes, compiler-665): a grid solver written in Plato runs on threads and on a graphics card, with the values of the
// same program written without passes.
using System.Text.RegularExpressions;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Utils;
using NUnit.Framework;

namespace PlatoCppWriterTests;

[TestFixture]
public class PassTests
{
    // The shapes of a solver: a pass over records of arrays, sweeps over two colours, a loop that swaps arrays, a loop that runs steps.
    private const string Source = """
        type Room { Nx: Integer; Ny: Integer; Open: Array<Number>; }
        type RoomAir { Heat: Array<Number>; Press: Array<Number>; First: Array<Number>; Turn: Integer; }
        library PassSolver
        {
            RoomOf(nx: Integer, ny: Integer): Room => Room(nx, ny, ParallelMapRange(nx * ny, c => c % 17 == 0 ? 0.0 : 1.0));
            StillAir(g: Room): RoomAir
            {
                var heat = ParallelMapRange(g.Nx * g.Ny, c => (c % 31).ToNumber);
                return RoomAir(heat, ParallelMapRange(g.Nx * g.Ny, c => 0.0), heat, 0);
            }
            Beside(g: Room, q: Array<Number>, c: Integer): Number
            {
                var x = c % g.Nx;
                var y = c / g.Nx;
                var here = q[c];
                var sum = 0.0;
                if (x > 0) { sum = sum + q[c - 1] - here; }
                if (x < g.Nx - 1) { sum = sum + q[c + 1] - here; }
                if (y > 0) { sum = sum + q[c - g.Nx] - here; }
                if (y < g.Ny - 1) { sum = sum + q[c + g.Nx] - here; }
                return sum * g.Open[c];
            }
            Mixed(g: Room, heat: Array<Number>): Array<Number>
            {
                var now = heat;
                var part = 0;
                while (part < 3)
                {
                    var from = now;
                    now = ParallelMapRange(from.Count, c => from[c] + 0.2 * g.Beside(from, c));
                    part = part + 1;
                }
                return now;
            }
            Swept(g: Room, start: Array<Number>, need: Array<Number>): Array<Number>
            {
                var press = start;
                var half = 0;
                while (half < 8)
                {
                    var colour = half % 2;
                    press = press.ParallelRevise(c => (c % g.Nx + c / g.Nx) % 2 == colour, (p, c) => p[c] + 0.24 * g.Beside(p, c) - 0.01 * need[c]);
                    half = half + 1;
                }
                return press;
            }
            // Another name sees the array of the turn before, so this loop may not write over it.
            Changes(g: Room, start: Array<Number>, need: Array<Number>): Array<Number>
            {
                var press = start;
                var before = start;
                var half = 0;
                while (half < 3)
                {
                    before = press;
                    press = press.ParallelRevise(c => c % 2 == 0, (p, c) => p[c] + need[c]);
                    half = half + 1;
                }
                return ParallelMapRange(press.Count, c => press[c] - before[c]);
            }
            // A card runs no function that calls itself.
            Halvings(x: Number): Number => x < 1.0 ? x : (x / 2.0).Halvings;
            Halved(xs: Array<Number>): Array<Number> => ParallelMapRange(xs.Count, i => xs[i].Halvings);
            // No pass, though Halvings leads back to itself.
            Fading(xs: Array<Number>): Array<Number>
            {
                var now = xs;
                var x = 9.0;
                while (x >= 1.0) { x = x.Halvings * 0.5; now = now.Map(y => y * 0.5); }
                return now;
            }
            // One array and the first part of it reach the card in one launch, whose result has the size of the part.
            Halves(xs: Array<Number>): Array<Number>
            {
                var n = xs.Count / 2;
                var head = xs.Take(n);
                return ParallelMapRange(n, i => head[(i + 1) % n] + xs[n + i]);
            }
            // Angles are compared on the card, and arrays on the host.
            Facing(xs: Array<Number>, a: Angle): Array<Number> => ParallelMapRange(xs.Count, i => Angle(xs[i]) == a ? 1.0 : 0.0);
            Alike(xs: Array<Number>, ys: Array<Number>): Array<Integer> => ParallelMapRange(3, i => xs == ys ? i : 0 - i);
            // The callback reaches its pass through two functions, the second of which is not inlined.
            Each(n: Integer, f: Function1<Integer, Number>): Array<Number> => ParallelMapRange(n, f);
            EachTwice(n: Integer, f: Function1<Integer, Number>): Array<Number> { var once = Each(n, f); return ParallelMapRange(n, i => once[i] * 2.0); }
            Supplied(xs: Array<Number>): Array<Number> => EachTwice(xs.Count, i => xs[i] + 1.0);
            // Products that are not products of the fields.
            Turned(xs: Array<Number>): Array<Number>
                => ParallelMapRange(xs.Count, i => (Complex(xs[i], 2.0) * Complex(3.0, xs[i])).Imaginary + (Quaternion(xs[i], 1.0, 2.0, 3.0) * Quaternion(4.0, xs[i], 5.0, 6.0)).X);
            // A loop with passes inside the callback of another, which assigns to a variable of its own.
            Rows(g: Room, start: Array<Number>): Array<Number>
                => ParallelMapRange(3, r => r.ToNumber).Map(r => { var row = start; var k = 0; while (k < 2) { var from = row; row = ParallelMapRange(from.Count, c => from[c] + r); k = k + 1; } return row[5]; });
            // The test of this loop is itself a pass, and says when to stop.
            Settled(g: Room, start: Array<Number>, limit: Number): Array<Number>
            {
                var now = start;
                while (ParallelMapRange(now.Count, c => (g.Beside(now, c) * 0.2).Abs).Reduce(0.0, (a, x) => a.Max(x)) > limit)
                {
                    var from = now;
                    now = ParallelMapRange(from.Count, c => from[c] + 0.2 * g.Beside(from, c));
                }
                return now;
            }
            // Every seventh turn keeps the pressure of the turn before, so arrays of different ages are alive together.
            RunRoom(g: Room, start: RoomAir, turns: Integer): RoomAir
            {
                var s = start;
                var i = 0;
                while (i < turns)
                {
                    var heat = g.Mixed(s.Heat);
                    var press = g.Swept(s.Press, heat);
                    s = RoomAir(heat, s.Turn % 7 == 3 ? s.Press : press, s.First, s.Turn + 1);
                    i = i + 1;
                }
                return s;
            }
        }
        """;

    private const string Main = """
        #include "plato_functions.hpp"
        #include "plato_threads.hpp"
        #include <cstdio>
        #include <cstdlib>
        using namespace plato;
        static double weighed(Array<number_t> xs) { double sum = 0; for (int32_t i = 0; i < xs.count; i++) sum += double(xs[i]) * (i % 7 + 1); return sum; }
        int main(int argc, char** argv)
        {
            ParallelPool pool(argc > 1 ? std::atoi(argv[1]) : 1);
            parallel_ambient().executor = pool.executor();
            parallel_ambient().policy.grain_ns = 0;
            const Room g = RoomOf(90, 70);
            const RoomAir still = StillAir(g);
            const RoomAir s = RunRoom(g, still, 40);
            std::printf("%.9g %.9g %.9g %.9g", weighed(s.Heat), weighed(s.Press), weighed(Changes(g, s.Press, s.Heat)), weighed(Halved(s.Heat)));
            // An array that the host filled, so that no part of it is on a card yet.
            const Array<number_t> whole = MapRange(5000, [](int32_t i) { return number_t(i % 13); });
            std::printf(" %.9g %.9g %.9g", weighed(Halves(whole)), weighed(Facing(whole, Angle{ number_t(3) })), weighed(Settled(g, still.Heat, number_t(0.5))));
            std::printf(" %d", int(Alike(whole, whole)[2]));
            std::printf(" %.9g %.9g %.9g", weighed(Supplied(whole)), weighed(Turned(whole)), weighed(Rows(g, whole)));
            // Passes started from several threads at once, over memory that the arena does not own.
            {
                std::vector<std::thread> starters;
                std::vector<double> sums(4);
                for (int t = 0; t < 4; t++) starters.emplace_back([&sums, t] {
                    const std::vector<number_t> own(6000, number_t(t + 1));
                    for (int turn = 0; turn < 50; turn++) { sums[t] += weighed(Halves(Array<number_t>(own.data(), 6000))); arena_reset(); }
                });
                for (auto& t : starters) t.join();
                std::printf(" %.9g %.9g %.9g %.9g", sums[0], sums[1], sums[2], sums[3]);
            }
            // The arrays that went in are as they were.
            if (weighed(still.First) != weighed(s.First) || weighed(still.Press) != 0) return 2;
        #ifdef PASSES
            // A long run holds what a short one does.
            size_t held = 0;
            for (int32_t turns : { 20, 200 })
            {
                const ArenaMark mark = arena_mark();
                RunRoom(g, still, turns);
                size_t now = 0;
                for (auto* b = arena_state().head; b; b = b->next) now += b->cap;
                for (auto* b = arena_spares().head; b; b = b->next) now += b->cap;
        #ifdef __CUDACC__
                now += card::memory().bytes();
        #endif
                arena_rollback(mark);
                if (held && now > held + held / 4) { std::printf(" memory grew from %zu to %zu", held, now); return 3; }
                held = now;
            }
        #endif
            return 0;
        }
        """;

    private static readonly string[] Roots = { "RoomOf", "StillAir", "RunRoom", "Changes", "Halved", "Halves", "Facing", "Alike", "Settled", "Supplied", "Turned", "Rows", "Fading" };

    private static CppWriter Generate(bool passes, bool floats)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pass-{Guid.NewGuid():N}.plato");
        File.WriteAllText(path, Source);
        try
        {
            var asts = Directory.GetFiles(PlatoSource.FindRepoFolder("stdlib/foundation"), "*.plato").Append(path).Select(PlatoSource.ParseFile).ToList();
            var compilation = new Compilation(Ara3D.Logging.Logger.Null, asts);
            Assert.That(compilation.CompletedCompilation, "the fixture did not compile");
            return compilation.ToCpp(new DirectoryPath(Path.Combine(Path.GetTempPath(), "plato-passes")), CppDialect.Cpu, true,
                new CppCpuOptions(true, true, false, false, Roots) { PruneRoots = Roots, Passes = passes, FloatNumbers = floats });
        }
        finally { File.Delete(path); }
    }

    private static readonly Lazy<CppWriter> Plain = new(() => Generate(false, false));
    private static readonly Lazy<CppWriter> Passes = new(() => Generate(true, false));
    private static readonly Lazy<CppWriter> Floats = new(() => Generate(true, true));

    private static string Functions(CppWriter writer)
        => string.Join("\n", writer.Files.Where(f => f.Key.StartsWith("plato_functions") && f.Key.EndsWith(".cpp")).Select(f => f.Value));

    private static string Body(string name)
    {
        var m = Regex.Match(Functions(Passes.Value), $@"(?m)^[^\n;=]*\b{name}\([^;\n]*\)\n?\s*\{{(?:[^\n]*\}}$|[^\n]*\n(?:(?!\}}).*\n)*)");
        Assert.That(m.Success, $"{name} was not emitted");
        return m.Value;
    }

    [Test]
    public void The_report_says_where_each_pass_runs()
    {
        var report = Passes.Value.Files["plato_passes.txt"].ToString();
        Assert.That(report, Does.Match("(?m)^Pass\\d+_Mixed: card$"));
        Assert.That(report, Does.Match("(?m)^Pass\\d+_Swept: card$"));
        Assert.That(report, Does.Match("(?m)^Pass\\d+_Halved: host, Halvings calls itself$"));
        Assert.That(report, Does.Match("(?m)^Pass\\d+_Facing: card$").And.Match("(?m)^Pass\\d+_Supplied: card$").And.Match("(?m)^Pass\\d+_Turned: card$"));
        Assert.That(report, Does.Match("(?m)^Pass\\d+_Alike: host, it compares Array<double> values$"));
        Assert.That(report, Does.Not.Contain("a loop with passes keeps"));
    }

    [Test]
    public void A_loop_revises_in_place_only_what_no_other_name_sees()
    {
        Assert.That(Body("Swept"), Does.Contain("plato::PassRevise(press"));
        Assert.That(Body("Changes"), Does.Not.Contain("PassRevise(").And.Contain("PassRevised("));
    }

    [Test]
    public void Turns_keep_only_what_the_loop_carries()
    {
        Assert.That(Body("RunRoom"), Does.Contain(".keep(s);"));
        Assert.That(Body("Mixed"), Does.Contain(".keep(now);"));
        Assert.That(Body("Swept"), Does.Not.Contain("loop_turn"));
        Assert.That(Body("Fading"), Does.Not.Contain("loop_turn"));
        Assert.That(Body("Settled"), Does.Match(@"(?s)loop_turn .*\.cancel\(\); break;.*\.keep\(now\);"));
    }

    [Test]
    public void Without_the_switch_no_pass_is_written()
    {
        Assert.That(Functions(Plain.Value), Does.Not.Contain("Pass0_").And.Not.Contain("PassMapRange"));
        Assert.That(Plain.Value.Files.Keys, Does.Not.Contain("plato_cells.hpp"));
    }

    private static double[] Run(CppWriter writer, bool card, params string[] threads)
    {
        var vcvars = Toolchain.FindVcVars();
        var nvcc = Toolchain.FindNvcc();
        if (vcvars == null || card && nvcc == null)
            Assert.Ignore(card ? "CUDA and MSVC are required" : "MSVC is required");
        var folder = Directory.CreateTempSubdirectory("plato-passes-").FullName;
        try
        {
            foreach (var file in writer.Files)
                File.WriteAllText(Path.Combine(folder, file.Key), file.Value.ToString());
            File.WriteAllText(Path.Combine(folder, "main.cpp"), Main);
            var units = string.Join(" ", writer.Files.Keys.Where(f => f.EndsWith(".cpp")).Append("main.cpp"));
            var defines = writer.Files.ContainsKey("plato_cells.hpp") ? "-DPASSES" : "";
            var compiler = card ? $"\"{nvcc}\" -x cu -std=c++17 -O2 -Xcompiler=/bigobj -Xcompiler=/Zc:preprocessor {defines} {units} -o run.exe"
                : $"cl /nologo /std:c++17 /O2 /EHsc /W3 {defines} {units} /Fe:run.exe";
            var (exit, log) = Toolchain.Run("cmd.exe", $"/c \"\"{vcvars}\" >nul && {compiler}\"", folder, nativeEnvironment: true);
            Assert.That(exit, Is.Zero, log);
            double[]? found = null;
            foreach (var count in threads)
            {
                var run = Toolchain.Run(Path.Combine(folder, "run.exe"), count, folder);
                Assert.That(run.ExitCode, Is.Zero, $"exit {run.ExitCode}: {run.Output}");
                var values = run.Output.Trim().Split(' ').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                Assert.That(values, Is.EqualTo(found ?? values), $"{count} threads give another result");
                found = values;
            }
            return found!;
        }
        finally { Directory.Delete(folder, true); }
    }

    private static readonly Lazy<double[]> Pure = new(() => Run(Plain.Value, false, "1"));

    [Test]
    public void Threads_give_the_values_of_the_pure_program()
        => Assert.That(Run(Passes.Value, false, "1", "8"), Is.EqualTo(Pure.Value).Within(1e-7).Percent);

    [Test]
    public void A_card_gives_the_values_of_the_pure_program()
        => Assert.That(Run(Passes.Value, true, "1"), Is.EqualTo(Pure.Value).Within(1e-7).Percent);

    [Test]
    public void A_card_with_32_bit_numbers_gives_nearly_these_values()
        => Assert.That(Run(Floats.Value, true, "1"), Is.EqualTo(Pure.Value).Within(0.1).Percent);
}
