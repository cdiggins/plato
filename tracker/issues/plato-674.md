---
id: plato-674
title: ToSdf for triangle meshes, lofts, sweeps, CSG trees, slabs and Platonic solids
type: feature
status: ready
priority: p3
effort: M
risk: low
area: plato
sprint: 
created: 2026-12-30
closed:
links: [tracker/issues/plato-412.md, stdlib/geometry/fields-implicits.library.plato]
---

## Problem

plato-412 gave every shape on its list a `ToSdf`. These types, which also enclose a region, still
have none, so they cannot be combined with the others as distance fields.

## The shapes

- `LoftedSolid` and `SweptSolid`: no closed form. Convert through their meshes.
- `TriangleMesh3D` and `PolygonMesh3D`: the nearest face gives an unsigned distance. A sign for a
  closed mesh needs angle-weighted normals or a generalized winding number, and a bounding-volume
  hierarchy makes the search affordable.

## Done means

- [x] The slabs, the Platonic solids and the CSG tree convert, each with laws in
      `stdlib/tests/shape-sdf.laws.plato`
- [ ] A closed triangle mesh converts with the right sign near edges and corners
- [ ] Lofts and sweeps convert through their meshes, or are dropped with a reason

## Next

`ArchimedeanSolid` and `CatalanSolid` can convert in one line each through `ToConvexSdf`, which
takes any closed convex mesh with flat faces.
