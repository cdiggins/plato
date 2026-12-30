// Works out which argument of a call goes to which parameter when the call names some of them.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Compiler.Checking
{
    /// <summary>How the arguments of one call fit the parameters of one function by position and name, before any type is
    /// compared: <c>Pin(0.2, half: 0.5)</c>. At most one of the problems is set, and none when <see cref="Fits"/>.</summary>
    public class ArgumentOrder
    {
        /// <summary>For each parameter, the index of its argument. Null unless every parameter has exactly one.</summary>
        public IReadOnlyList<int> ArgumentOf { get; private set; }

        public string UnknownName { get; private set; }
        public string RepeatedName { get; private set; }
        public string MissingName { get; private set; }

        public bool Fits => ArgumentOf != null;

        /// <summary>Fits <paramref name="argumentNames"/>, null for each argument given by position, to
        /// <paramref name="parameterNames"/>, null for each parameter that no call may name.</summary>
        public static ArgumentOrder Of(IReadOnlyList<string> parameterNames, IReadOnlyList<string> argumentNames)
        {
            var argumentOf = Enumerable.Repeat(-1, parameterNames.Count).ToArray();
            for (var i = 0; i < argumentNames.Count; i++)
            {
                var name = argumentNames[i];
                var parameter = name == null ? i : parameterNames.IndexOf(name);
                if (parameter < 0)
                    return new ArgumentOrder { UnknownName = name };
                if (parameter >= parameterNames.Count)
                    return new ArgumentOrder(); // more arguments than parameters
                if (argumentOf[parameter] >= 0)
                    return new ArgumentOrder { RepeatedName = parameterNames[parameter] };
                argumentOf[parameter] = i;
            }

            var missing = System.Array.IndexOf(argumentOf, -1);
            return missing < 0
                ? new ArgumentOrder { ArgumentOf = argumentOf }
                : new ArgumentOrder { MissingName = parameterNames[missing] ?? $"argument {missing + 1}" };
        }

        /// <summary>The name of each parameter as a call may write it; null for <c>_</c> and for a parameter that the
        /// compiler made up, as in the conversion from a tuple.</summary>
        public static IReadOnlyList<string> NamesOf(FunctionDef f)
        {
            var isMadeUp = f.FunctionType == FunctionType.Cast || f.FunctionType == FunctionType.Field
                || f.FunctionType == FunctionType.SumEquality
                || f.FunctionType == FunctionType.Constructor && f.NumParameters != f.OwnerType.Fields.Count;
            return f.Parameters.Select(p => isMadeUp || p.Name == "_" ? null : p.Name).ToList();
        }

        public static IReadOnlyList<string> NamesOf(TypeDef type)
            => type.Fields.Select(f => f.Name).ToList();

        /// <summary>The first name that an argument by position follows, or null: <c>Pin(r: 0.2, 0.5)</c> gives <c>r</c>.</summary>
        public static string NameBeforePosition(IReadOnlyList<string> argumentNames)
        {
            var first = argumentNames.FirstOrDefault(n => n != null);
            return argumentNames.SkipWhile(n => n == null).Any(n => n == null) ? first : null;
        }
    }

    internal static class NameLists
    {
        public static int IndexOf(this IReadOnlyList<string> names, string name)
        {
            for (var i = 0; i < names.Count; i++)
                if (names[i] == name)
                    return i;
            return -1;
        }
    }
}
