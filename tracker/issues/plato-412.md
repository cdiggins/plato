---
id: plato-412
title: ToSdf: concrete geometry shapes as signed distance fields
type: feature
status: in-progress
priority: p2
effort: M
risk: low
area: plato
sprint: 
created: 2026-08-02
closed:
links: [stdlib/geometry/fields-implicits.library.plato, stdlib/geometry/implicit-sdf.library.plato, stdlib/tests/implicit-sdf.laws.plato, tracker/issues/plato-409.md]
---

## Problem

The implicit corner of the stdlib and the boundary-representation corner never met. There
were closed-form distance primitives over raw points and vectors, and there were concrete
shape types (`Sphere`, `Circle`, `Plane`, `Triangle2D/3D`, `Quad2D/3D`, `Line2D/3D`,
`Capsule2D/3D`, …), and nothing turned one into the other. A caller holding a `Sphere` had
to know the primitive's name, its centred frame, and how to write the lambda — so the
implicit machinery (CSG, smoothing, offsetting, ray marching, lattice sampling) was
unreachable from ordinary geometry without hand-written glue at every call site.

Two of the primitives that a bridge most obviously wants did not exist either: the triangle
and the quadrilateral, in both dimensions. plato-409's operator survey recorded them as
deliberately-not-ported catalog work.

## Design decisions

- **`ToSdf`, explicit, never an implicit conversion.** The field cannot recover the shape it
  came from (`CONVENTIONS.md` - Conversions).
- **Where the lambda lives.** The primitive bodies in `implicit-sdf.library.plato` stay
  array-free and lambda-free so they port to GLSL/C++/CUDA unchanged; every `ToSdf` lives in
  `fields-implicits.library.plato`, which is already the file that holds lambda-valued
  fields. The conversion closes over its shape and defers to the primitive.
- **Three sign grades, documented per shape.** Solids give a true signed field. Half-regions
  (`Plane`, `HalfSpace`, `HalfPlane2D`) give the signed field of the region behind the
  boundary. Zero-thickness shapes — a segment, and a triangle or quad patch in SPACE — have
  no interior, so their field is non-negative and `IsInside` is false everywhere. Those carry
  a second overload taking a radius or a thickness, which is the shape's Minkowski sum with a
  ball and has an exact signed distance.
- **The 3D patch bodies are named `UnsignedDistanceTo*`.** `DistanceTo*` in that section
  means signed; a patch has no sign to give, and a name that hid the difference would be the
  easiest wrong assumption in the library to make.
- **A degenerate planar triangle is NOT inside-everywhere.** `Contains(Triangle2D, Point2D)`
  is a closed-set membership test whose three-way sign agreement reports a collinear triangle
  as containing every point. That is defensible for containment and useless for a field, so
  `DistanceToTriangle` compares each edge test against the triangle's own orientation and
  excludes the zero-orientation case. `Law_CollinearTriangleIsSegmentDistance` pins it.
- **The planar quad's sign is the even-odd crossing rule**, reusing `EdgeCrossesRay`, so
  concave quads work; the spatial quad patch uses IQ's four edge-vote test, which assumes the
  corners are coplanar.

## Related

- [plato-409](plato-409.md) — the SDF umbrella. Its survey named triangle and quad as the
  unported primitives; this issue ports them and adds the bridge that motivated them.
- `docs/plato-library-map.md` — where these files sit in the artifact map.

## Done means

- [x] A `Triangle2D` / `Quad2D` has an exact signed distance, and a `Triangle3D` / `Quad3D`
      an exact unsigned distance plus a thickened signed form
- [x] `Line2D/3D`, `Plane`, `HalfSpace`, `HalfPlane2D`, `Sphere`, `Circle`, `Capsule2D/3D`
      and `Annulus` convert to a field with `ToSdf`
- [x] Laws cross-check each new primitive against an independently written one
- [x] `plato_check` clean across the touched files (no new lint, type, or style diagnostics)
- [x] `Box3D`, `Cylinder`, `Cone`, `Torus` and `Ellipsoid` convert too, each from its own placement
      (laws in `stdlib/tests/shape-sdf.laws.plato`); the ellipsoid is a lower bound, not exact
- [x] The other solids convert: `RoundedBox3D`, `Bounds3D`, `ConicalFrustum`, `CylindricalShell`,
      `SphericalShell`, `Tetrahedron`, `Disk3D`, `Polyline3D`, and `ConvexVolume` and
      `ConvexPolytope3D` (lower bounds)
- [x] The outlines convert: `Rect2D`, `Bounds2D`, `OrientedBox2D`, `RoundedRect2D`, `RegularPolygon`,
      `RegularStar2D`, `Parallelogram2D`, `Polygon2D`, `ConvexPolygon2D`, `PolygonWithHoles2D`,
      `CircularSector`, `CircularArc2D`, `Polyline2D`, and `Ellipse` (a lower bound)

- [ ] The shapes under "Still without a `ToSdf`" convert, or are dropped with a reason

## Still without a `ToSdf`

`CircularSegment`, `SuperEllipse`, `EllipticalArc2D`, `PolygonSet2D`, `Polygon3D`, `SphericalCap`, `Wedge`,
`Prism3D`, `Pyramid3D`, `RegularPrism`, `RegularPyramid`, `SquarePyramid`, `Antiprism`, `ExtrudedSolid` and
`RevolvedSolid`. The prisms and the extruded and revolved solids need no new formula: `ExtrudedDistance` and
`RevolvedPoint` lift the outlines that now convert.

## Placement

Two helpers do the frame change these need: `LocalOffset` for a centre and an orientation, and
`AxialPoint` for a centre and an axis. Both subtract the centre first, which keeps precision far
from the origin; undoing a `Pose3D` turns world coordinates first and does not.

## Not here

A triangle-mesh conversion belongs in its own issue: the minimum over per-face unsigned fields is
itself unsigned, and recovering a sign for a closed mesh needs an angle-weighted pseudonormal or a
generalized winding number, plus a BVH to make it affordable.
