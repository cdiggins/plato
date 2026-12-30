---
id: plato-677
title: Two Archimedean solids have rectangles where they should have squares
type: bug
status: ready
priority: p3
effort: S
risk: low
area: plato
sprint: 
created: 2026-12-30
closed:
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

- [ ] Every edge of both solids has the same length, with a law
- [ ] `Law_ArchimedeanDepthsAreTheKnownOnes` in `stdlib/tests/shape-sdf.laws.plato` covers all
      thirteen; the circumscribed radii at edge length one are 2.3176109 and 3.8023945
- [ ] The comments on `Bevel` in `polyhedra.library.plato`, and on `ToSdf(s: ArchimedeanSolid)`,
      no longer mention rectangles
