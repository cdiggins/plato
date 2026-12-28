// Maps declared primitive operations to the interpreter host implementations.
using System.Buffers.Binary;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Interpreter;

/// <summary>
/// The host half of the intrinsic contract (<c>stdlib/foundation/intrinsics.library.plato</c>):
/// one entry per bodiless library signature, keyed by the name and the declared parameter type
/// names, <c>Add(Number, Number)</c>, <c>Count(Array)</c>. A bodiless function with no entry is a
/// <see cref="HostObligationException"/>, never a silent default. The table mirrors the C#
/// runtime (<c>src/Plato.Intrinsics</c>) operation for operation; the profile decides the width.
/// </summary>
public sealed class HostIntrinsics
{
    public delegate object Impl(Interpreter interp, IReadOnlyList<object> args);

    private readonly Dictionary<string, Impl> _table = new Dictionary<string, Impl>(StringComparer.Ordinal);
    public Numbers Numbers { get; }

    public HostIntrinsics(Numbers numbers)
    {
        Numbers = numbers;
        Register();
    }

    /// <summary>The table key of a declared signature: the name and the parameter types' head
    /// names, no type arguments.</summary>
    public static string KeyOf(FunctionDef f)
        => $"{f.Name}({string.Join(", ", f.Parameters.Select(p => p.Type?.Def?.Name ?? "?"))})";

    /// <summary>The entry of a declaration, looked up by <see cref="KeyOf"/> once per function:
    /// building the key string on every host call cost more than most host operations.</summary>
    public bool TryGet(FunctionDef f, out Impl impl)
    {
        if (!_byFunction.TryGetValue(f, out impl))
        {
            _table.TryGetValue(KeyOf(f), out impl);
            _byFunction[f] = impl;
        }
        return impl != null;
    }

    private readonly Dictionary<FunctionDef, Impl> _byFunction = new Dictionary<FunctionDef, Impl>(ReferenceEqualityComparer.Instance);

    /// <summary>The entry for a key built from run-time types rather than a declaration: the
    /// members the C# runtime gives a primitive struct with no Plato declaration behind them
    /// (<c>String.Count</c>, <c>String.At</c>), reached through an interface the primitive
    /// declares (<c>ICountable</c>).</summary>
    public bool TryGet(string key, out Impl impl)
        => _table.TryGetValue(key, out impl);

    public IEnumerable<string> Keys => _table.Keys;

    private void Add(string key, Impl impl) => _table[key] = impl;

    private static double D(object o) => (double)o;
    private static long L(object o) => (long)o;
    private static bool B(object o) => (bool)o;

    private void Register()
    {
        var n = Numbers;

        // Number
        Add("Add(Number, Number)", (_, a) => n.Add(D(a[0]), D(a[1])));
        Add("Subtract(Number, Number)", (_, a) => n.Subtract(D(a[0]), D(a[1])));
        Add("Multiply(Number, Number)", (_, a) => n.Multiply(D(a[0]), D(a[1])));
        Add("Divide(Number, Number)", (_, a) => n.Divide(D(a[0]), D(a[1])));
        Add("Modulo(Number, Number)", (_, a) => n.Modulo(D(a[0]), D(a[1])));
        Add("Negative(Number)", (_, a) => n.Negative(D(a[0])));
        Add("LessThanOrEquals(Number, Number)", (_, a) => Boxes.Of(D(a[0]) <= D(a[1])));
        Add("Equals(Number, Number)", (_, a) => Boxes.Of(D(a[0]) == D(a[1])));
        Add("Hash(Number)", (_, a) => n.HashNumber(D(a[0])));
        Add("Floor(Number)", (_, a) => n.Floor(D(a[0])));
        Add("Round(Number, Integer)", (_, a) => n.Round(D(a[0]), L(a[1])));
        Add("Sqrt(Number)", (_, a) => n.Sqrt(D(a[0])));
        Add("Cbrt(Number)", (_, a) => n.Cbrt(D(a[0])));
        Add("Exp(Number)", (_, a) => n.Exp(D(a[0])));
        Add("NaturalLog(Number)", (_, a) => n.NaturalLog(D(a[0])));
        Add("Pow(Number, Number)", (_, a) => n.Pow(D(a[0]), D(a[1])));
        Add("FusedMultiplyAdd(Number, Number, Number)", (_, a) => n.FusedMultiplyAdd(D(a[0]), D(a[1]), D(a[2])));
        Add("Sin(Number)", (_, a) => n.Sin(D(a[0])));
        Add("Cos(Number)", (_, a) => n.Cos(D(a[0])));
        Add("Atan2Radians(Number, Number)", (_, a) => n.Atan2(D(a[0]), D(a[1])));
        Add("MinValue(Number)", (_, a) => n.MinValue);
        Add("MaxValue(Number)", (_, a) => n.MaxValue);
        Add("Epsilon(Number)", (_, a) => n.Epsilon);
        Add("Pi(Number)", (_, a) => n.Pi);
        Add("IsNaN(Number)", (_, a) => Boxes.Of(double.IsNaN(D(a[0]))));
        Add("IsInfinite(Number)", (_, a) => Boxes.Of(double.IsInfinity(D(a[0]))));
        Add("ToInteger(Number)", (_, a) => Boxes.Of(n.ToInteger(D(a[0]))));

        // Integer
        Add("Add(Integer, Integer)", (_, a) => Boxes.Of(n.I(L(a[0]) + L(a[1]))));
        Add("Subtract(Integer, Integer)", (_, a) => Boxes.Of(n.I(L(a[0]) - L(a[1]))));
        Add("Multiply(Integer, Integer)", (_, a) => Boxes.Of(n.I(L(a[0]) * L(a[1]))));
        Add("Divide(Integer, Integer)", (_, a) => Boxes.Of(n.I(L(a[0]) / L(a[1]))));
        Add("Modulo(Integer, Integer)", (_, a) => Boxes.Of(n.I(L(a[0]) % L(a[1]))));
        Add("Negative(Integer)", (_, a) => Boxes.Of(n.I(-L(a[0]))));
        Add("LessThanOrEquals(Integer, Integer)", (_, a) => Boxes.Of(L(a[0]) <= L(a[1])));
        Add("Equals(Integer, Integer)", (_, a) => Boxes.Of(L(a[0]) == L(a[1])));
        Add("Hash(Integer)", (_, a) => Boxes.Of(n.HashInteger(L(a[0]))));
        Add("BitwiseAnd(Integer, Integer)", (_, a) => Boxes.Of(n.I(L(a[0]) & L(a[1]))));
        Add("BitwiseOr(Integer, Integer)", (_, a) => Boxes.Of(n.I(L(a[0]) | L(a[1]))));
        Add("BitwiseXor(Integer, Integer)", (_, a) => Boxes.Of(n.I(L(a[0]) ^ L(a[1]))));
        Add("BitwiseNot(Integer)", (_, a) => Boxes.Of(n.I(~L(a[0]))));
        Add("ShiftLeft(Integer, Integer)", (_, a) => Boxes.Of(n.I(L(a[0]) << (int)L(a[1]))));
        Add("ShiftRight(Integer, Integer)", (_, a) => Boxes.Of(n.I(L(a[0]) >> (int)L(a[1]))));
        Add("MinValue(Integer)", (_, a) => Boxes.Of(n.IntegerMinValue));
        Add("MaxValue(Integer)", (_, a) => Boxes.Of(n.IntegerMaxValue));
        Add("ToNumber(Integer)", (_, a) => n.ToNumber(L(a[0])));

        // Boolean
        Add("And(Boolean, Boolean)", (_, a) => Boxes.Of(B(a[0]) && B(a[1])));
        Add("Or(Boolean, Boolean)", (_, a) => Boxes.Of(B(a[0]) || B(a[1])));
        Add("Not(Boolean)", (_, a) => Boxes.Of(!B(a[0])));

        // Character and String: strings are ordered ordinally (UTF-16 code units, as string.CompareOrdinal), never by the
        // current culture; characters by code point.
        Add("LessThanOrEquals(Character, Character)", (_, a) => Boxes.Of((char)a[0] <= (char)a[1]));
        Add("LessThanOrEquals(String, String)", (_, a) => Boxes.Of(string.CompareOrdinal((string)a[0], (string)a[1]) <= 0));
        Add("Equals(String, String)", (_, a) => Boxes.Of(string.Equals((string)a[0], (string)a[1], StringComparison.Ordinal)));
        Add("Equals(Character, Character)", (_, a) => Boxes.Of((char)a[0] == (char)a[1]));
        Add("Count(String)", (_, a) => Boxes.Of((long)((string)a[0]).Length));
        Add("At(String, Integer)", (_, a) => ((string)a[0])[(int)L(a[1])]);
        Add("Substring(String, Integer, Integer)", (_, a) =>
        {
            var text = (string)a[0];
            var first = L(a[1]);
            var n = L(a[2]);
            if (first < 0)
            {
                n += first;
                first = 0;
            }
            if (n <= 0 || first >= text.Length)
                return "";
            if (n > text.Length - first)
                n = text.Length - first;
            return text.Substring((int)first, (int)n);
        });
        Add("IsNumberText(String)", (_, a) => Boxes.Of(n.TryParseNumber((string)a[0], out var ignored)));
        Add("NumberFromText(String)", (_, a) => n.TryParseNumber((string)a[0], out var v) ? v : 0.0);
        Add("IsIntegerText(String)", (_, a) => Boxes.Of(n.TryParseInteger((string)a[0], out var ignored)));
        Add("IntegerFromText(String)", (_, a) => Boxes.Of(n.TryParseInteger((string)a[0], out var v) ? v : 0L));
        Add("NumberToShortestString(Number)", (_, a) => n.ToShortestString(D(a[0])));

        // Bytes: a view of a byte array (PlatoBytes). Ordinal order, byte by byte.
        Add("LessThanOrEquals(Bytes, Bytes)", (_, a) => Boxes.Of(((PlatoBytes)a[0]).Span.SequenceCompareTo(((PlatoBytes)a[1]).Span) <= 0));
        Add("Equals(Bytes, Bytes)", (_, a) => Boxes.Of(((PlatoBytes)a[0]).Equals((PlatoBytes)a[1])));
        Add("Count(Bytes)", (_, a) => Boxes.Of((long)((PlatoBytes)a[0]).Count));
        Add("At(Bytes, Integer)", (_, a) => Boxes.Of((long)((PlatoBytes)a[0]).At(L(a[1]))));
        Add("SubBytes(Bytes, Integer, Integer)", (_, a) => ((PlatoBytes)a[0]).Sub(L(a[1]), L(a[2])));
        Add("FromIntegers(Array)", (_, a) =>
        {
            var xs = (PlatoArray)a[0];
            var bytes = new byte[xs.Count];
            for (var i = 0; i < bytes.Length; i++)
                bytes[i] = (byte)L(xs[i]);
            return new PlatoBytes(bytes, 0, bytes.Length);
        });
        Add("JoinBytes(Array)", (_, a) =>
        {
            var parts = (PlatoArray)a[0];
            var bytes = new byte[parts.Items.Sum(p => (long)((PlatoBytes)p).Count)];
            var at = 0;
            foreach (PlatoBytes part in parts.Items)
            {
                part.Span.CopyTo(bytes.AsSpan(at));
                at += part.Count;
            }
            return new PlatoBytes(bytes, 0, bytes.Length);
        });
        Add("Int32sToBytes(Array)", (_, a) =>
        {
            var xs = (PlatoArray)a[0];
            var bytes = new byte[4L * xs.Count];
            for (var i = 0; i < xs.Count; i++)
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4 * i), (int)L(xs[i]));
            return new PlatoBytes(bytes, 0, bytes.Length);
        });
        Add("Float64sToBytes(Array)", (_, a) =>
        {
            var xs = (PlatoArray)a[0];
            var bytes = new byte[8L * xs.Count];
            for (var i = 0; i < xs.Count; i++)
                BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(8 * i), D(xs[i]));
            return new PlatoBytes(bytes, 0, bytes.Length);
        });
        Add("BytesToInt32s(Bytes)", (interp, a) =>
        {
            var b = (PlatoBytes)a[0];
            var items = new object[b.Count / 4];
            for (var i = 0; i < items.Length; i++)
                items[i] = Boxes.Of((long)BinaryPrimitives.ReadInt32LittleEndian(b.Span.Slice(4 * i)));
            return new PlatoArray(interp.PrimitiveType("Integer"), items);
        });
        Add("BytesToFloat64s(Bytes)", (interp, a) =>
        {
            var b = (PlatoBytes)a[0];
            var items = new object[b.Count / 8];
            for (var i = 0; i < items.Length; i++)
                items[i] = n.N(BinaryPrimitives.ReadDoubleLittleEndian(b.Span.Slice(8 * i)));
            return new PlatoArray(interp.PrimitiveType("Number"), items);
        });
        Add("Hash(Bytes)", (_, a) => Boxes.Of(n.I((long)((PlatoBytes)a[0]).Fnv1a())));
        Add("ToText(Bytes)", (_, a) => System.Text.Encoding.Latin1.GetString(((PlatoBytes)a[0]).Span));
        Add("NumberFromBytes(Bytes)", (_, a) => n.TryParseNumber(((PlatoBytes)a[0]).Span, out var v) ? v : double.NaN);
        Add("ToInteger(Character)", (_, a) => Boxes.Of((long)(char)a[0]));
        Add("ToCharacter(Integer)", (_, a) => (char)L(a[0]));
        Add("FromCharacters(Array)", (_, a) =>
        {
            var cs = (PlatoArray)a[0];
            var chars = new char[cs.Count];
            for (var i = 0; i < chars.Length; i++)
                chars[i] = (char)cs[i];
            return new string(chars);
        });

        // Array: the five-function kernel.
        Add("Count(Array)", (_, a) => Boxes.Of((long)((PlatoArray)a[0]).Count));
        Add("At(Array, Integer)", (_, a) => ((PlatoArray)a[0]).Items[(int)L(a[1])]);
        static object MapRange(IReadOnlyList<object> a)
        {
            var count = (int)L(a[0]);
            var f = (PlatoFunction)a[1];
            var items = new object[Math.Max(count, 0)];
            for (var i = 0; i < count; i++)
                items[i] = f.Invoke(new object[] { Boxes.Of((long)i) });
            return new PlatoArray(ElementTypeOf(f.Type, 1), items);
        }
        Add("MapRange(Integer, Function1)", (interp, a) => MapRange(a));
        // The same array; the interpreter takes no leave to use threads.
        Add("ParallelMapRange(Integer, Function1)", (interp, a) => MapRange(a));
        Add("Reduce(Array, $U, Function2)", (interp, a) =>
        {
            var xs = (PlatoArray)a[0];
            var acc = a[1];
            var f = (PlatoFunction)a[2];
            for (var i = 0; i < xs.Count; i++)
                acc = f.Invoke(new[] { acc, xs[i] });
            return acc;
        });
        Add("FlatMap(Array, Function1)", (interp, a) =>
        {
            var xs = (PlatoArray)a[0];
            var f = (PlatoFunction)a[1];
            var r = new List<object>();
            TypeExpression elem = null;
            for (var i = 0; i < xs.Count; i++)
            {
                var ys = (PlatoArray)f.Invoke(new[] { xs[i] });
                elem ??= ys.ElementType;
                r.AddRange(ys.Items);
            }
            return new PlatoArray(elem ?? ElementTypeOf(ElementTypeOf(f.Type, 1), 0), r);
        });

        // List<T>, the growable builder.
        Add("Count(List)", (_, a) => Boxes.Of((long)((PlatoBuilder)a[0]).Count));
        Add("At(List, Integer)", (_, a) => ((PlatoBuilder)a[0]).At((int)L(a[1])));
        Add("Add(List, $T)", (_, a) => ((PlatoBuilder)a[0]).Add(a[1]));
        Add("AddRange(List, Array)", (_, a) => ((PlatoBuilder)a[0]).AddRange((PlatoArray)a[1]));
        Add("Set(List, Integer, $T)", (_, a) => ((PlatoBuilder)a[0]).Set((int)L(a[1]), a[2]));
        Add("Freeze(List)", (_, a) => ((PlatoBuilder)a[0]).Freeze());
        Add("EmptyList(Array)", (_, a) => new PlatoBuilder(((PlatoArray)a[0]).ElementType, false, 0));

        // Buffer<T>, the fixed-size builder.
        Add("Count(Buffer)", (_, a) => Boxes.Of((long)((PlatoBuilder)a[0]).Count));
        Add("At(Buffer, Integer)", (_, a) => ((PlatoBuilder)a[0]).At((int)L(a[1])));
        Add("Set(Buffer, Integer, $T)", (_, a) => ((PlatoBuilder)a[0]).Set((int)L(a[1]), a[2]));
        Add("Freeze(Buffer)", (_, a) => ((PlatoBuilder)a[0]).Freeze());
    }

    /// <summary>The i-th type argument of a type instance, or null.</summary>
    public static TypeExpression ElementTypeOf(TypeExpression t, int i)
        => t != null && i < t.TypeArgs.Count ? t.TypeArgs[i] : null;
}
