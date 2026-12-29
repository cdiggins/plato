// Defines the warnings of the module check.
using System.Collections.Generic;

namespace Ara3D.Geometry.Compiler.Modules
{
    /// <summary>The codes of the module check. All are warnings.</summary>
    public static class ModuleCodes
    {
        /// <summary>A type or a chosen function lies in a module that the module naming it does not list.</summary>
        public const string UnlistedUse = "MOD001";
        /// <summary>A function implements an interface for a type and is declared in the module of neither.</summary>
        public const string OrphanImplementation = "MOD002";
        /// <summary>Two modules declare the same function with the same parameter types.</summary>
        public const string DuplicateSignature = "MOD003";
        /// <summary>Modules use each other in a circle.</summary>
        public const string Cycle = "MOD004";
        /// <summary>Code outside a law file names a declaration inside one.</summary>
        public const string LawFileUse = "MOD005";
        /// <summary>A module declaration cannot be meant as written: a second one for a folder or a name, or a used module
        /// that no folder of the program declares.</summary>
        public const string Declaration = "MOD006";
    }

    /// <summary>One warning. Line is from 1, or 0 when no source position is known.</summary>
    public sealed record ModuleFinding(string Code, string File, int Line, string Message)
    {
        public override string ToString()
            => $"{File}:{Line}: warning {Code}: {Message}";
    }

    /// <summary>The outcome of a module check.</summary>
    /// <param name="Findings">The warnings, by file and line.</param>
    /// <param name="ExemptUses">Uses that would be <see cref="ModuleCodes.UnlistedUse"/>, but name a function that implements an
    /// interface for a type.</param>
    /// <param name="Unsettled">Calls for which the type checker recorded no choice, while one of the functions they could mean
    /// would have been a warning. The check cannot say whether these are wrong.</param>
    public sealed record ModuleCheckResult(IReadOnlyList<ModuleFinding> Findings, int ExemptUses, int Unsettled);
}
