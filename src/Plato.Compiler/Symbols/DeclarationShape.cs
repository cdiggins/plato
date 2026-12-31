// Writes the part of a type or library declaration that resolution reads before any body.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Ara3D.Geometry.AST;

namespace Ara3D.Geometry.Compiler.Symbols
{
    /// <summary>
    /// The shape of a declaration: everything <see cref="SymbolFactory.CreateTypeDefs"/> and the tables built
    /// from it read, except the bodies of its functions (TKT-1273). Two versions of a file whose declarations
    /// have equal shapes, in the same order, differ only in function bodies, comments and layout, so the symbols
    /// of the first can keep serving and take the bodies of the second
    /// (<see cref="Compilation.TryReplaceBodies"/>). Whether a function has a body at all is part of its shape:
    /// a bodiless library function is an intrinsic. The body of a Range of one parameter is part of it too, because it
    /// decides how a foreach in any other function is elaborated (<see cref="Checking.CountedForEach"/>).
    ///
    /// A field is written as its source text, so any change to one, layout included, is a change of shape: a
    /// field can carry a node the factory does not read today, and this comparison must not have to know.
    /// </summary>
    public static class DeclarationShape
    {
        private const char Sep = '\u0001';

        /// <summary>The shapes of a file's declarations in order, or null when one cannot be written (a
        /// declaration without a source range).</summary>
        public static IReadOnlyList<string> OfTree(AstNode tree)
        {
            var shapes = tree.GetAllTypes().Select(Of).ToList();
            return shapes.Contains(null) ? null : shapes;
        }

        public static string Of(AstTypeDeclaration d)
        {
            var sb = new StringBuilder();
            sb.Append(d.Kind).Append(Sep).Append(d.Name.Text)
                .Append(Sep).Append(d.IsUnique ? 'u' : '-').Append(d.IsPrimitiveDeclaration ? 'p' : '-');
            List(sb, "sealed", d.SealedBy.Select(n => n.Text));
            List(sb, "params", d.TypeParameters.Select(p => p.Name.Text));
            List(sb, "where", d.Constraints.Select(Constraint));
            List(sb, "inherits", d.Inherits.Select(Type));
            List(sb, "implements", d.Implements.Select(Type));
            List(sb, "cases", d.Cases.Select(c => $"{c.Name.Text}({string.Join(",", c.Fields.Select(Parameter))})"));
            var members = d.Members.Select(Member).ToList();
            if (members.Contains(null))
                return null;
            List(sb, "members", members);
            return sb.ToString();
        }

        private static void List(StringBuilder sb, string label, IEnumerable<string> items)
        {
            sb.Append(Sep).Append(label);
            foreach (var item in items)
                sb.Append(Sep).Append(item);
        }

        private static string Member(AstMemberDeclaration m)
        {
            switch (m)
            {
                case AstMethodDeclaration md:
                    return $"method {md.Name.Text}({string.Join(",", md.Parameters.Select(Parameter))}): {Type(md.Type)}"
                           + $" where {string.Join(",", md.Constraints.Select(Constraint))}{(md.Body == null ? ";" : " =")}"
                           + (md.Name.Text == "Range" && md.Parameters.Count == 1 ? md.Body?.GetRange().Text : "");
                case AstFieldDeclaration fd:
                    var range = fd.Location?.GetRange();
                    return range?.End?.Input == null ? null : $"field {range.Text}";
                default:
                    return null;
            }
        }

        private static string Parameter(AstParameterDeclaration p)
            => $"{p.Name.Text}: {Type(p.Type)} #{p.Index}";

        private static string Constraint(AstConstraint c)
            => $"{c.Name.Text}: {Type(c.Constraint)}";

        private static string Type(AstTypeNode t)
            => t == null
                ? "(none)"
                : t.TypeArguments.Count == 0
                    ? t.Name.Text
                    : $"{t.Name.Text}<{string.Join(",", t.TypeArguments.Select(Type))}>";
    }
}
