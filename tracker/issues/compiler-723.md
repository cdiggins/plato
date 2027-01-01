---
id: compiler-723
title: Replace bootstrap string discriminators and missing reference sentinels
type: debt
status: ready
priority: p1
effort: M
risk: med
area: compiler
sprint: 
created: 2027-01-01
closed:
links: [compiler-709]
---

## Done means

- [ ] Inventory syntax kinds, grammar rules and missing links. Migrate one closed set at a time to typed alternatives, retaining external JSON spellings.
- [ ] Test unknown input, recovery, missing links and round trips. Verify self-hosting and compare warm performance and representation sizes.

Coordinate with compiler-709 before editing shared files. Follow stdlib/STYLE_GUIDE.md.
