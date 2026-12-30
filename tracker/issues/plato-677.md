---
id: plato-677
title: Two Archimedean solids have rectangles where they should have squares
type: bug
status: done
priority: p3
effort: S
risk: low
area: plato
sprint: 
created: 2026-12-30
closed: 2026-12-30
links: [plato-674, plato-297]
---

## Problem

The meshes for `TruncatedCuboctahedron` and `TruncatedIcosidodecahedron` have edges of unequal
length: the faces that should be squares are rectangles. `Bevel` truncates the rectified solid at
its corners, which cannot give equal edges for these two.

Their duals, `DisdyakisDodecahedron` and `DisdyakisTriacontahedron`, are built from these meshes,
so they differ from the true Catalan solids too. So do the distance fields of all four, which
follow the meshes.

Evidence: at circumscribed radius one, the nearest faces of the true solids lie 0.8259 and 0.9049
from the centre. The library's differ by more than 0.01. The other eleven Archimedean solids agree
with the known depths to 0.0001.

## Possible fix

Place the corners directly, or move the corners of `Bevel`'s result so that every edge has the same
length, as the constants of `Expand` and `Snub` already do.

## Done means

- [x] Every edge of both solids has the same length, with a law
- [x] `Law_ArchimedeanDepthsAreTheKnownOnes` in `stdlib/tests/shape-sdf.laws.plato` covers all
      thirteen; the circumscribed radii at edge length one are 2.3176109 and 3.8023945
- [x] The comments on the two solids in `polyhedra.library.plato`, and on
      `ToSdf(s: ArchimedeanSolid)`, no longer mention rectangles

## Outcome

`Bevel(mesh, fraction, shrink)` cuts each face to twice its sides, then shrinks it in its own plane.
The edges are equal at shrink 1 / (3 - sqrt 2) for the cube and phi / sqrt 5 for the dodecahedron.
The plain `Bevel(mesh)` still makes rectangles. It stays, with a comment saying so, because two
demos apply it to any mesh, and no equal-edge parameters are known for those.
