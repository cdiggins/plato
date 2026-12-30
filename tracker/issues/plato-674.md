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

- `Slab2D` and `Slab3D`: the region between two parallel lines or planes. One line each.
- `PlatonicSolid`: exact from its faces, or by folding as `DistanceToRegularPyramid` does.
- `CsgTree3D`: the fields of its leaves combined by minimum and maximum. A lower bound outside.
- `LoftedSolid` and `SweptSolid`: no closed form. Convert through their meshes.
- `TriangleMesh3D` and `PolygonMesh3D`: the nearest face gives an unsigned distance. A sign for a
  closed mesh needs angle-weighted normals or a generalized winding number, and a bounding-volume
  hierarchy makes the search affordable.

## Done means

- [ ] The slabs, the Platonic solids and the CSG tree convert, each with laws in
      `stdlib/tests/shape-sdf.laws.plato`
- [ ] A closed triangle mesh converts with the right sign near edges and corners
- [ ] Lofts and sweeps convert through their meshes, or are dropped with a reason
