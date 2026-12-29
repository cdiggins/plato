---
id: compiler-663
title: LawBudgetTests fails when the machine is busy: it times trials against a 0.4 s wall clock
type: debt
status: ready
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-29
closed:
links: [compiler-515]
---

`LawBudgetTests.Cold_and_cached_runs_exclude_shared_witness_setup(Differential, 1 and 2)` expects `Law_Quick` (`k == k`) to
finish its trials within `BudgetSeconds = 0.4`. With nine jobs on the machine, on 2026-12-29, it took 0.40 to 0.45 s and
the law was reported as over its budget. The test means to show that the witness's 0.8 s is not charged to the laws, so
its budget only has to be below that.

A budget and a witness delay that lie further apart, or a clock the test controls, would remove the race.

## Done means

- [ ] The test passes 20 times in a row beside a processor load that fills every core.

Measured 2026-12-29 on a busy machine, twelve runs of the six cases on each of two compilers: 9 of 72 cases failed at 4e6621f5 and 8 of 72 without the checker changes of that day, all seen between 0.40 and 0.43 s against the limit of 0.4 s.
