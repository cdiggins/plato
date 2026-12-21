---
id: plato-586
title: Coordinate consumer compiler pin with the two affected restore locks
type: debt
status: idea
priority: p2
effort: "?"
risk: "?"
area: plato
sprint:
created: 2026-12-20
closed:
links: []
---

If plato-brep adopts fda48a51, the original consumer compiler locks stop generation at NU1004 because Plato.CppWriter no longer references Plato.CSharpWriter. Review the two lock updates in Plato.CLI.json and Plato.CppWriter.json with any future pin change. Require a fresh locked generation, build and corpus comparison. The integration experiment uses isolated copies and does not change the consumer pin.
