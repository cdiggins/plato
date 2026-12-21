---
id: stdlib-581
title: Triage geometry counterexamples and BridgeSlot indexing errors on seed 42
type: bug
status: done
priority: p1
effort: "?"
risk: "?"
area: stdlib
sprint:
created: 2026-12-20
closed: 2026-12-20
links: []
---

Run the CLI with run stdlib/foundation stdlib/geometry stdlib/graphics stdlib/tests --laws --differential --seed=42 --trials=5 --budget=3 at 1d57820c. The three ImplicitSdfLaws and four SurfacesShapesLaws failures include negative dimensions and zero axes. Inspect admissible domains before deciding whether generators, laws or implementations need changes. Three TriangulationLaws reach an index error inside BridgeSlot, including an empty exterior with holes. Preserve these inputs and add valid boundary examples. Agreement between engines does not establish correctness.

## Done means

- [x] Correct the invalid ring handling, surface and distance checks without dropping failing cases.
- [x] Exercise the original seed and explicit valid boundary fixtures on both execution engines.

## Verification and original inputs

Both CLI revisions tested the same updated sources with cpu64. At seed 42, 1d57820c passed all 191 laws with five trials in 27.7 s and fda48a51 passed with 25 trials in 22.6 s. Another 50 trials at seed 20261220 across the three affected libraries passed all 98 laws in 25.8 s. No interpreter/C# mismatches. The fast gate passed lint, checker and index in 75.0 s.

The cylinder and box tests map arbitrary dimensions to nonnegative lengths. The cone apex is at the lower cap after translating the sample. Zero axes now check coordinate collapse before any division. Empty holes have no leftmost point, and a boundary that vanished during cleanup cannot enclose a region. The regression fixtures include a square with a real hole and two empty ones. Subsequent runs also exposed residual cosine error at superformula poles, now evaluated directly.

Original counterexamples from the unmodified program at 1d57820c follow.

```text
fail       ImplicitSdfLaws.Law_EqualRadiusCappedConeIsCylinder  case 2: p = Point3D(2, -2, -9.176390179980729), halfHeight = -6.121493659970115, radius = 2.093923740132677
fail       ImplicitSdfLaws.Law_ConeIsDegenerateCappedCone  case 2: p = Point3D(-7.055065369724792, -9.988813791418828, 3.5619409072966963), halfAngle = Angle(1.129755056989266), height = 0.5
fail       ImplicitSdfLaws.Law_BoxIsBoxSlice  case 1: p = Point2D(-2.645827239680023, 8.39944415651236), halfExtents = Vector2D(-1.667118105882368, -8.870780681665419)
fail       SurfacesShapesLaws.Law_CatenoidSeamsInU  case 4: s = Catenoid(0.25, NumberInterval(-7.3345200239375785, 0)), v = -3.0411445503314694
fail       SurfacesShapesLaws.Law_HyperboloidOfOneSheetSatisfiesItsEquation  case 1: s = HyperboloidOfOneSheet(Number3(0, 0.25, -4.299956427095437), NumberInterval(5.104800693273916, 5.154815155619204)), uv = UvCoordinate(2.7730868443721377, 6.093127436979266)
fail       SurfacesShapesLaws.Law_HyperboloidOfTwoSheetsSatisfiesItsEquation  case 3: s = HyperboloidOfTwoSheets(Number3(-7.367051885168558, 0, -9.491856191070683), NumberInterval(6.375114990572964, -8.232098593484656)), uv = UvCoordinate(4.88959255390316, 4.3329861174956825)
fail       SurfacesShapesLaws.Law_SuperellipsoidPolesAreOnTheAxis  case 1: s = Superellipsoid(Number3(9.87767687993016, -0.4309156119967419, -7.891136257858545), -3.855887844160147, -6.1274160985496895), u = 1.7748633826965765
error      TriangulationLaws.Law_HoledTriangulationFacesIndexInputPoints  case 2: r = PolygonWithHoles2D(Polygon2D([Point2D(-1.8912342991173432, 7.3875439806783305), Point2D(-3.125907756912479, -1)]), [Polygon2D([Point2D(1.3625057280820343, 1.3952943083808265), Point2D(-8.380159939816297, 4.572322394034046), Point2D(2.3300824464904544, -9.256540452715262), Point2D(-2, -4.544433753259682)])])  At(Buffer, Integer): Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index') (in BridgeSlot < BridgeHoles < TriangulateRings < Triangulate < Law_HoledTriangulationFacesIndexInputPoints)
error      TriangulationLaws.Law_HoledTriangulationPreservesPositions  case 1: r = PolygonWithHoles2D(Polygon2D([Point2D(-2.3878025693762126, -7.000686217565409)]), [Polygon2D([Point2D(-6.906467032109605, 2), Point2D(3, 2.1718809065278055)]), Polygon2D([Point2D(2.9426475860842736, 0), Point2D(6.213694240997402, 0.8996968301477359), Point2D(-2, 0.25)])])  At(Buffer, Integer): Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index') (in BridgeSlot < BridgeHoles < TriangulateRings < Triangulate < Law_HoledTriangulationPreservesPositions)
error      TriangulationLaws.Law_HoledTriangulationFacesHaveDistinctCorners  case 1: r = PolygonWithHoles2D(Polygon2D([]), [Polygon2D([Point2D(1.1768869735192915, -2.3706733027336524), Point2D(3, 9.415907682578968), Point2D(-8.102730288218115, -5.427329715074659)]), Polygon2D([Point2D(0.7019259364818815, 6.604478469399957), Point2D(4.327874078568012, 0.5), Point2D(3.203857612425395, -5.880145205129005)])])  At(Buffer, Integer): Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index') (in BridgeSlot < BridgeHoles < TriangulateRings < Triangulate < Law_HoledTriangulationFacesHaveDistinctCorners)
```
