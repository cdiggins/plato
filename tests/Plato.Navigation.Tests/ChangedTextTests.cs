// Checks which edits a git diff puts in scope, and that the scope follows the text as edits are applied.
using Ara3D.Geometry.Navigation;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public static class ChangedTextTests
{
    private const string Text = "one\ntwo\nthree\nfour\n";

    private static ChangedText Diff(params string[] hunks)
        => ChangedText.FromDiff($"diff --git a/F.plato b/F.plato\n--- a/F.plato\n+++ b/F.plato\n{string.Concat(hunks.Select(h => h + "\n+x\n"))}",
            new[] { "new.plato" }, _ => Text);

    private static SimplifyEdit At(string word, string after = "", string file = "F.plato")
    {
        var begin = Text.IndexOf(word, StringComparison.Ordinal);
        return new(file, 1, 1, "SIM005", "", begin, begin + word.Length, word, after);
    }

    [Test]
    public static void OnlyTextInAChangedLineIsTouched()
    {
        var changed = Diff("@@ -2 +2 @@", "@@ -4,0 +4,1 @@");
        Assert.That(new[] { "one", "two", "three", "four" }.Where(w => changed.Touches(At(w))), Is.EqualTo(new[] { "two", "four" }));
        Assert.That(changed.Touches(At("one\ntwo")), Is.True, "an edit that reaches into a changed line");
        Assert.That(changed.Touches(At("one", file: "new.plato")), Is.True, "a file git does not track is all new");
        Assert.That(changed.Touches(At("two", file: "other.plato")), Is.False);
    }

    [Test]
    public static void ALineThatWasOnlyDeletedLeavesNothingToTouch()
        => Assert.That(Diff("@@ -2,3 +1,0 @@").Includes("F.plato"), Is.False);

    [Test]
    public static void TheChangedPartMovesWithTheTextBeforeIt()
    {
        var after = Diff("@@ -3 +3 @@").After("F.plato", new[] { At("one", "a longer line") });
        var text = Text.Replace("one", "a longer line");
        SimplifyEdit In(string word) => At("one") with { Begin = text.IndexOf(word, StringComparison.Ordinal), End = text.IndexOf(word, StringComparison.Ordinal) + word.Length };
        Assert.That(new[] { "a longer line", "two", "three", "four" }.Where(w => after.Touches(In(w))), Is.EqualTo(new[] { "three" }));
    }
}
