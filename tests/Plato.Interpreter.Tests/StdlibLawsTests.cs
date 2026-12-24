// Runs selected standard-library laws through the interpreter.
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Interpreter;

namespace Plato.Interpreter.Tests;

/// <summary>Runs every Law_* of stdlib foundation, geometry, graphics and the law packet
/// stdlib/tests through the interpreter, at both widths of Number. A law that is false, faults
/// or never had its premise met fails the test, unless <see cref="KnownFailures"/> names a
/// ticket for it. Obligations and skips are listed.</summary>
[TestFixture, Category("Slow")]
public class StdlibLawsTests
{
    private static readonly LawStatus[] Failures = { LawStatus.Fail, LawStatus.Error, LawStatus.Vacuous, LawStatus.Differs };

    /// <summary>Laws that do not hold today, by "profile law name", each with the ticket that
    /// will mend it. An entry whose law passes fails the test too, so the list cannot go stale.</summary>
    private static readonly Dictionary<string, string> KnownFailures = new();

    [TestCase("cpu64")]
    [TestCase("gpu32")]
    public void Every_law_holds(string profileName)
    {
        var profile = profileName == "cpu64" ? NumberProfile.Cpu64 : NumberProfile.Gpu32;
        var interp = new Ara3D.Geometry.Interpreter.Interpreter(TestSupport.FullStdlib, profile);
        var results = RunOnBigStack(() => new LawRunner(interp).RunAll());

        foreach (var group in results.GroupBy(r => r.Status))
            TestContext.Out.WriteLine($"{group.Key,-10} {group.Count()}");
        TestContext.Out.WriteLine($"{results.Count} laws, {interp.ElaboratedCount} bodies elaborated");
        foreach (var r in results.Where(r => r.Status != LawStatus.Pass))
            TestContext.Out.WriteLine(r.ToString());

        var failing = results.Where(r => Failures.Contains(r.Status)).ToList();
        var names = failing.Select(r => $"{profileName} {r.Name}").ToHashSet();
        var unexpected = failing.Where(r => !KnownFailures.ContainsKey($"{profileName} {r.Name}")).Select(r => r.ToString());
        var mended = KnownFailures.Keys.Where(k => k.StartsWith(profileName + " ") && !names.Contains(k));

        Assert.That(results, Is.Not.Empty);
        Assert.Multiple(() =>
        {
            Assert.That(unexpected, Is.Empty, "laws that do not hold");
            Assert.That(mended, Is.Empty, "laws listed in KnownFailures that hold now: remove them");
        });
    }

    /// <summary>Deep Plato recursion needs more stack than the test thread has.</summary>
    private static T RunOnBigStack<T>(Func<T> f)
    {
        T result = default;
        Exception error = null;
        var thread = new Thread(() =>
        {
            try { result = f(); }
            catch (Exception e) { error = e; }
        }, 256 * 1024 * 1024);
        thread.Start();
        thread.Join();
        if (error != null)
            throw new Exception("law run faulted", error);
        return result;
    }
}
