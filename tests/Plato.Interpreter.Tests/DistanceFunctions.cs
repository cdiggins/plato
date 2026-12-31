// Names the library's distance functions with arguments to call them on, for the tests that lift them.
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Interpreter;

namespace Plato.Interpreter.Tests;

/// <summary>The distance functions of implicit-sdf.library.plato, each with the arguments that follow the
/// point, as values of one interpreter's program.</summary>
public sealed class DistanceFunctions
{
    private readonly Ara3D.Geometry.Interpreter.Interpreter _interp;
    private readonly Dictionary<string, object[]> _arguments;

    public DistanceFunctions(Ara3D.Geometry.Interpreter.Interpreter interp)
    {
        _interp = interp;
        _arguments = new()
        {
            ["DistanceToSphere"] = new object[] { 1.5 },
            ["DistanceToBox"] = new object[] { Vector(1, 1.5, 0.75) },
            ["DistanceToRoundedBox"] = new object[] { Vector(1, 1.5, 0.75), 0.25 },
            ["DistanceToTorus"] = new object[] { 1.5, 0.4 },
            ["DistanceToVerticalCapsule"] = new object[] { 1.25, 0.5 },
            ["DistanceToCappedCylinder"] = new object[] { 1.0, 0.75 },
            ["DistanceToPlane"] = new object[] { Vector(0, 0.6, 0.8), 0.5 },
            ["DistanceToCapsule"] = new object[] { Point(new[] { -1.0, 0, 0.5 }), Point(new[] { 1, 0.5, 0 }), 0.5 },
            ["DistanceToCone"] = new object[] { Record("Angle", 0.5), 2.0 },
            ["DistanceToCappedCone"] = new object[] { 1.0, 1.25, 0.5 },
            ["DistanceToEllipsoid"] = new object[] { Vector(1, 1.5, 0.75) },
        };
    }

    public IEnumerable<string> Names => _arguments.Keys;

    public object[] ArgumentsOf(string name) => _arguments[name];

    public FunctionDef Named(string name)
        => _interp.FunctionsNamed(name).Single(f => f.Parameters[0].Type.Name == "Point3D");

    public PlatoRecord Record(string type, params object[] fields)
        => new(_interp.Compilation.GetTypeDef(type).ToTypeExpression(), fields);

    public PlatoRecord Point(double[] p) => Record("Point3D", p.Cast<object>().ToArray());

    private PlatoRecord Vector(double x, double y, double z) => Record("Vector3D", x, y, z);
}
