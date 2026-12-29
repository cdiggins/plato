// Describes a folder's module declaration: its name and the modules its code and its laws may use.
using System.Collections.Generic;
using System.Linq;

namespace Ara3D.Geometry.AST
{
    /// <summary><c>module Name uses A.B, C laws use D;</c>, which speaks for every file directly in its folder.</summary>
    /// <param name="Name">The dotted name, without white space.</param>
    /// <param name="Uses">The modules any file of the folder may name.</param>
    /// <param name="LawsUse">The further modules its law files may name.</param>
    /// <param name="File">The file that holds the declaration, as it was given to the parser.</param>
    /// <param name="Line">The line of the word <c>module</c>, from 1.</param>
    public sealed record ModuleDeclaration(string Name, IReadOnlyList<string> Uses, IReadOnlyList<string> LawsUse, string File, int Line)
    {
        /// <summary>Whether code of this module may name a declaration of the module <paramref name="other"/>.
        /// Only the modules listed count, not those that they use.</summary>
        public bool MayUse(string other, bool fromLaws)
            => other == Name || Uses.Contains(other) || fromLaws && LawsUse.Contains(other);
    }
}
