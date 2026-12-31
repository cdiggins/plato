---
id: plato-246
title: BigInt (arbitrary-precision integer) type
type: idea
status: in-progress
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint: 
created: 2026-07-27
closed:
links: []
---

User idea, captured 2026-07-27.

Arbitrary-precision integer type. Needed as a building block for exact rationals ([[plato-244]]),
combinatorics, and hashing/ID arithmetic that overflows 64 bits. Backend mapping: `System.Numerics.BigInteger`
in C#; consider whether Plato's value-type/no-allocation posture permits it.

## Done means

- [ ] Portable signed limb arithmetic and exact binary values preserve finite inputs across profiles.
- [ ] User-controlled precision division has an explicit error bound and zero-divisor contract.
- [ ] Adaptive determinant and orientation signs agree with independent reference cases. Benchmark both paths.
