"""Clone a single generated consumer so each experiment has an independent body."""


def variants(source):
    name = "SurfaceOffPiece_c56fe58c"
    start = source.index("        public static Number " + name + "(")
    end = source.index("\n        }", start) + 10
    original = source[start:end]
    marker = 'if (Probe.Profile) Probe.Hit("' + name + '");'
    body = original.replace(marker, "")
    assert body != original
    args = "(m, f, piece, t, _cap0, _cap1, _cap2);"
    control = original.replace(marker, marker + """
            if (Probe.Mode == 3) return WithDelegate""" + args + """
            if (Probe.Mode == 4) return WithRange""" + args + """
            if (Probe.Mode == 5) return WithCache""" + args)
    call = "CallbackSpecializations.PieceDistance_fd0c2989"
    assert body.count(call) == 2 and body.count(", _var6)") == 2
    delegate = body.replace(name, "WithDelegate").replace(
        "var _var6 = _cap1;", "System.Func<VertexIndex, Point3D> pos = v => _cap1.CornerPosition(v);")
    for piece in ("piece", "_var2"):
        delegate = delegate.replace(call + "(" + piece + ", ", "Extensions.PieceDistance(" + piece + ", pos, ")
    delegate = delegate.replace(", _var6)", ")")
    direct = direct_index(body)
    # Resolve positions once on the first unconditional use. Leave larger pieces alone.
    cache = direct.replace(name, "WithCache")
    for piece in ("piece", "_var2"):
        cache = cache.replace(call + "(" + piece + ", ", "corners.Distance(")
    cache = cache.replace(", _var6)", ")").replace("NumberValue _lp4 =",
        "var corners = new Corners(piece, _var6);\n                                        NumberValue _lp4 =")
    return source[:start] + "\n".join([control, delegate, direct.replace(name, "WithRange"), cache]) + source[end:]


def direct_index(body):
    items = ", ".join(f"Unsafe.BitCast<int, Integer>({i})" for i in range(3))
    literal = f"var _s4 = Intrinsics.MakeArray<Integer>({items});"
    if body.count(literal) != 1 or body.count("_s4") != 3:
        raise ValueError("Expected a single literal [0, 1, 2] source with two uses")
    direct = body.replace(literal, "")
    direct = direct.replace("ConcreteArrayAccess.Count(_s4)", "3").replace(
        "ConcreteArrayAccess.At(_s4, _i4).Value", "_i4")
    if "_s4" in direct:
        raise ValueError("Unexpected use of the range array")
    return direct
