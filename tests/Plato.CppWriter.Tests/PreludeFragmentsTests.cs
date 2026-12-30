using System.Text.RegularExpressions;
using Ara3D.Geometry.CppWriter;
using NUnit.Framework;

namespace PlatoCppWriterTests;

/// <summary>
/// The runtime is fragments with options as macros: an option chosen when the code is generated and the same option given to the
/// C++ compiler select the same text.
/// </summary>
[TestFixture]
public class PreludeFragmentsTests
{
    private static readonly CppCpuOptions W2 = CppCpuOptions.Default with { BorrowMinBytes = 32, BorrowNonTrivial = true, BorrowReads = true };

    private static string Preprocess(string vcvars, string folder, string name, string defines)
    {
        File.WriteAllText(Path.Combine(folder, "tu.cpp"), $"#include \"{name}\"\n");
        var command = $"\"\"{vcvars}\" >nul && cl /nologo /std:c++17 /EP {defines} \"tu.cpp\"\"";
        var (exit, output) = Toolchain.Run("cmd.exe", "/c " + command, folder, nativeEnvironment: true);
        Assert.That(exit, Is.Zero, output);
        // The standard headers expand too; they are the same on both sides. Whitespace and blank lines carry no meaning.
        // The #line directives name the temporary folder, which differs between the two sides.
        output = Regex.Replace(output, @"plato-prelude-[a-z0-9-]+-[0-9a-f]{32}", "DIR");
        // assert expands __FILE__ and __LINE__, which name the fragment and its line.
        output = Regex.Replace(output, @"DIR[^""]*\.hpp"", \(unsigned\)\(\d+\)", "SITE");
        return Regex.Replace(output, @"\s+", " ");
    }

    private static string Write(string name, IEnumerable<KeyValuePair<string, string>> files)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"plato-prelude-{name}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        foreach (var file in files)
            File.WriteAllText(Path.Combine(folder, file.Key), file.Value);
        return folder;
    }

    [Test]
    public void A_define_on_the_command_line_selects_the_option_without_regenerating()
    {
        var vcvars = Toolchain.FindVcVars();
        if (vcvars == null) Assert.Ignore("MSVC is required to preprocess");
        var folder = Write("define", CppCpuPrelude.FilesFor(CppCpuOptions.Default));
        var fromFlags = Preprocess(vcvars!, folder, "plato_cpu.hpp", "/DPLATO_BORROW_MIN_BYTES=32 /DPLATO_BORROW_NON_TRIVIAL=1 /DPLATO_BORROW_READS=1");
        var generated = Preprocess(vcvars!, Write("define-w2", CppCpuPrelude.FilesFor(W2)), "plato_cpu.hpp", "");
        Assert.That(fromFlags, Is.EqualTo(generated));
    }

    [Test]
    public void Config_carries_the_option_values_and_the_default_file_matches_the_default_options()
    {
        var files = CppCpuPrelude.FilesFor(CppCpuOptions.Default).ToDictionary(f => f.Key, f => f.Value);
        Assert.That(files["plato_config.hpp"], Does.Contain("#define PLATO_BORROW_MIN_BYTES 256").And.Contain("#define PLATO_BORROW_READS 0"));
        var w2 = CppCpuPrelude.ConfigFor(W2);
        Assert.That(w2, Does.Contain("#define PLATO_BORROW_MIN_BYTES 32").And.Contain("#define PLATO_BORROW_NON_TRIVIAL 1").And.Contain("#define PLATO_BORROW_READS 1"));
        Assert.That(files.Keys, Does.Contain("plato_cpu.hpp").And.Contain("plato_borrow.hpp").And.Contain("plato_json.hpp"));
    }
}
