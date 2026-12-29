// Reads the module declaration at the head of a source file, ahead of the Plato grammar.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Ara3D.Geometry.AST
{
    /// <summary>
    /// The syntax of a module declaration, which must come before every other declaration of its file:
    /// <code>module Dotted.Name [uses A.B, C] [laws use D, E];</code>
    /// A declaration of the Plato grammar never starts with the word <c>module</c>, so a file that does start with it was
    /// a parse error before, and no other file is read differently. Because the words <c>module</c>, <c>uses</c>,
    /// <c>laws</c> and <c>use</c> have a meaning only here, they stay ordinary identifiers everywhere else.
    /// A type on the same line as the declaration takes a comment above that line as its documentation.
    /// </summary>
    public static class ModuleSyntax
    {
        /// <summary>What <see cref="Read"/> found.</summary>
        /// <param name="Text">The text for the Plato grammar: the source with the declaration, and a comment after it on
        /// its last line, replaced by spaces, so every later position and line stays the same. It is the source itself when there is no well-formed declaration.</param>
        /// <param name="Module">The declaration, or null.</param>
        /// <param name="Error">What is wrong with a declaration that starts but does not parse, as "file:line: message"; or null.</param>
        public sealed record Result(string Text, ModuleDeclaration Module, string Error);

        /// <summary>Separates the module declaration of a file, if it has one, from the rest of its text.</summary>
        public static Result Read(string text, string file)
        {
            var reader = new Reader(text);
            reader.SkipTrivia();
            var start = reader.Position;
            if (!reader.TryWord("module"))
                return new Result(text, null, null);

            var line = LineAt(text, start);
            try
            {
                var name = reader.DottedName();
                var uses = reader.TryWord("uses") ? reader.Names() : Array.Empty<string>();
                var lawsUse = Array.Empty<string>();
                if (reader.TryWord("laws"))
                {
                    if (!reader.TryWord("use"))
                        throw reader.Expected("'use' after 'laws'");
                    lawsUse = reader.Names();
                }
                if (!reader.TrySymbol(';'))
                    throw reader.Expected(lawsUse.Length > 0 ? "',' or ';'" : uses.Length > 0 ? "',', 'laws use' or ';'" : "'uses', 'laws use' or ';'");
                return new Result(Blank(text, start, PastLineComment(text, reader.End)), new ModuleDeclaration(name, uses, lawsUse, file, line), null);
            }
            catch (FormatException e)
            {
                return new Result(text, null, $"{file}:{LineAt(text, reader.Position)}: module declaration: {e.Message}");
            }
        }

        private static int LineAt(string text, int position)
            => text.AsSpan(0, position).Count('\n') + 1;

        // Left in place, the comment would stand alone on its line and become the documentation of the next declaration.
        private static int PastLineComment(string text, int end)
        {
            var newLine = text.IndexOf('\n', end);
            var lineEnd = newLine < 0 ? text.Length : newLine;
            return text.AsSpan(end, lineEnd - end).TrimStart().StartsWith("//") ? lineEnd : end;
        }

        private static string Blank(string text, int start, int end)
            => string.Concat(text.AsSpan(0, start),
                string.Concat(text.Substring(start, end - start).Select(c => c is '\n' or '\r' ? c : ' ')),
                text.AsSpan(end));

        private sealed class Reader
        {
            private readonly string _text;

            /// <summary>The start of the next token.</summary>
            public int Position { get; private set; }

            /// <summary>The end of the last token read, before the white space and comments that follow it.</summary>
            public int End { get; private set; }

            public Reader(string text)
                => _text = text;

            public FormatException Expected(string what)
                => new($"expected {what}");

            public bool TrySymbol(char c)
            {
                if (Position >= _text.Length || _text[Position] != c)
                    return false;
                Take(1);
                return true;
            }

            public bool TryWord(string word)
            {
                if (WordLength() != word.Length || string.CompareOrdinal(_text, Position, word, 0, word.Length) != 0)
                    return false;
                Take(word.Length);
                return true;
            }

            public string[] Names()
            {
                var names = new List<string>();
                do names.Add(DottedName());
                while (TrySymbol(','));
                return names.ToArray();
            }

            public string DottedName()
            {
                var parts = new List<string>();
                do
                {
                    var length = WordLength();
                    if (length == 0)
                        throw Expected("a module name");
                    parts.Add(_text.Substring(Position, length));
                    Take(length);
                }
                while (TrySymbol('.'));
                return string.Join(".", parts);
            }

            private void Take(int length)
            {
                End = Position += length;
                SkipTrivia();
            }

            // The identifiers of the Plato grammar: a letter or underscore, then letters, digits and underscores.
            private int WordLength()
            {
                var i = Position;
                while (i < _text.Length && (_text[i] == '_' || char.IsAsciiLetter(_text[i]) || i > Position && char.IsAsciiDigit(_text[i])))
                    i++;
                return i - Position;
            }

            public void SkipTrivia()
            {
                while (Position < _text.Length)
                {
                    if (char.IsWhiteSpace(_text[Position]) || _text[Position] == '\uFEFF')
                        Position++;
                    else if (StartsWith("//"))
                        Position = PastOrEnd("\n");
                    else if (StartsWith("/*"))
                        Position = PastOrEnd("*/");
                    else
                        return;
                }
            }

            private bool StartsWith(string s)
                => string.CompareOrdinal(_text, Position, s, 0, s.Length) == 0;

            private int PastOrEnd(string s)
            {
                var i = _text.IndexOf(s, Position + (s == "*/" ? 2 : 0), StringComparison.Ordinal);
                return i < 0 ? _text.Length : i + s.Length;
            }
        }
    }
}
