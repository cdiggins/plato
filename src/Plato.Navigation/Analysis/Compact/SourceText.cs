// Gives source text positions, comments and trimmed ends without parsing it.
namespace Ara3D.Geometry.Navigation;

/// <summary>Source text with its trivia (whitespace and comments) marked, so that a syntax node whose range runs on
/// into trailing trivia can be cut back to its last character of code. Positions are 0-based offsets; lines and
/// columns are 1-based.</summary>
public sealed class SourceText
{
    public string Text { get; }
    private readonly bool[] _trivia;
    private readonly List<int> _lineStarts = new() { 0 };

    public SourceText(string text)
    {
        Text = text;
        _trivia = new bool[text.Length];
        for (var i = 0; i < text.Length; i++)
            if (text[i] == '\n')
                _lineStarts.Add(i + 1);
        for (var i = 0; i < text.Length;)
        {
            var end = TokenEnd(text, i, out var trivia);
            for (; i < end; i++)
                _trivia[i] = trivia;
        }
    }

    public string this[int begin, int end] => Text[begin..end];
    public string this[Expr e] => Text[e.Begin..e.End];

    /// <summary>The offset just after the last character of code in [begin, end).</summary>
    public int TrimEnd(int begin, int end)
    {
        while (end > begin && _trivia[end - 1])
            end--;
        return end;
    }

    /// <summary>The comments in [begin, end), run together with their whitespace removed.</summary>
    public string Comments(int begin, int end)
        => string.Concat(Enumerable.Range(begin, end - begin)
            .Where(i => _trivia[i] && !char.IsWhiteSpace(Text[i])).Select(i => Text[i]));

    public string Comments() => Comments(0, Text.Length);

    public int Line(int offset)
    {
        var i = _lineStarts.BinarySearch(offset);
        return i >= 0 ? i + 1 : ~i;
    }

    public int Column(int offset) => offset - _lineStarts[Line(offset) - 1] + 1;

    /// <summary>True when only whitespace comes before the offset on its line.</summary>
    public bool StartsLine(int offset)
        => Text.AsSpan(_lineStarts[Line(offset) - 1], Column(offset) - 1).IsWhiteSpace();

    private static int TokenEnd(string text, int i, out bool trivia)
    {
        trivia = true;
        if (char.IsWhiteSpace(text[i]))
            return i + 1;
        if (string.CompareOrdinal(text, i, "//", 0, 2) == 0)
            return Until(text, "\n", i, 0);
        if (string.CompareOrdinal(text, i, "/*", 0, 2) == 0)
            return Until(text, "*/", i + 2, 2);
        trivia = false;
        if (text[i] is not ('"' or '\''))
            return i + 1;
        var j = i + 1;
        while (j < text.Length && text[j] != text[i] && text[j] != '\n')
            j += text[j] == '\\' ? 2 : 1;
        return Math.Min(j + 1, text.Length);
    }

    private static int Until(string text, string mark, int from, int extra)
        => text.IndexOf(mark, Math.Min(from, text.Length), StringComparison.Ordinal) is var at && at < 0 ? text.Length : at + extra;
}
