---
id: plato-656
title: Spike: put one edited function into a running C++ or C# program
type: idea
status: done
priority: p2
effort: M
risk: low
area: plato
sprint: 
created: 2026-12-29
closed: 2026-12-29
links: []
---

Can an edit to one function body reach a running native program without building it again, and does C++ or C# do that
better? The spike is `experiments/incremental-native/`; its README has the design and the limits, and
`docs/reports/incremental-native-2026-12-29.md` the measurements and the recommendation.

## Done means

- [x] A real library function is edited in a running C++ program and a running C# program.
- [x] Both agree with the interpreter after each edit they accept, and say why they refuse one.
- [x] The cost of an edit and of a call is measured for C++, C# and the interpreter.
