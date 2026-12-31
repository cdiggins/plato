// Makes the rules of the Plato grammar once, so that several threads can parse at the same time.
using System.Collections.Generic;
using Ara3D.Parakeet;
using Ara3D.Parakeet.Grammars;

namespace Ara3D.Geometry.AST
{
    /// <summary>
    /// A grammar makes a rule when it is first needed and keeps it in a table that only one thread may fill. Reading a rule of the
    /// grammar builds all of its parts again, even when it is already kept, so asking for every rule costs more than parsing many files.
    /// </summary>
    public static class GrammarRules
    {
        /// <summary>Makes every rule that parsing a Plato file can reach. Call it before parsing on several threads. The first call does the
        /// work, and later ones cost nothing.</summary>
        public static void Prepare()
            => _ = Prepared.Rules;

        /// <summary>The rules that a rule reaches, itself included, each once. The targets of recursive references are resolved on the way,
        /// after which they stay resolved.</summary>
        public static IReadOnlyCollection<Rule> Reachable(Rule start)
        {
            // Rules compare by content, which is slow and does not matter here.
            var found = new HashSet<Rule>(ReferenceEqualityComparer.Instance);
            var pending = new Stack<Rule>();
            pending.Push(start);
            while (pending.TryPop(out var rule))
                if (found.Add(rule))
                    foreach (var next in Next(rule))
                        pending.Push(next);
            return found;
        }

        private static IReadOnlyList<Rule> Next(Rule rule)
            => rule switch
            {
                RecursiveRule r => new[] { r.Rule },
                OnFail f => new[] { f.RecoveryRule },
                _ => rule.Children,
            };

        // The runtime lets one thread run this, and the others wait for it.
        private static class Prepared
        {
            public static readonly IReadOnlyCollection<Rule> Rules = Reachable(PlatoGrammar.Instance.StartRule);
        }
    }
}
