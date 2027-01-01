---
id: compiler-723
title: Replace bootstrap string discriminators and missing reference sentinels
type: debt
status: done
priority: p1
effort: M
risk: med
area: compiler
sprint: 
created: 2027-01-01
closed: 2027-01-01
links: [compiler-709]
---

## Done means

- [x] Inventory syntax kinds, grammar rules and missing links. Migrate one closed set at a time to typed alternatives, retaining external JSON spellings.
- [x] Test unknown input, recovery, missing links and round trips. Verify self-hosting and compare warm performance and representation sizes.

Coordinate with compiler-709 before editing shared files. Follow stdlib/STYLE_GUIDE.md.

## Verification

8bfc850c covers the closed recovery set (file, member list, neither). Stack frames always pointed to the preceding slot, so active length now replaces the link and its missing sentinel. Token kinds, postorder node names and grammar spellings remain text at the parser and JSON boundary. Literal rules include punctuation and identifiers. Further closed sets can migrate independently.

On 914894bd plus these changes, the second generation reproduced 330,572 bytes. Before and after produced identical bytes and exit codes on parser and compiler inputs, including appended invalid tokens, UTF-8 comments, EOF and member recovery. MSVC x64 frame size changed from 40 to 32 bytes. Node and token stayed 32 and 40 bytes.

The 61-pair warm run matched output bytes. Compiler medians were 155.917 ms managed and 24.347 native, parser 18.513 and 3.469. Earlier 31-pair ratios were 5.83 and 4.97. Load varied substantially. In 11 alternating fresh-process comparisons on identical inputs, native medians changed from 403 to 361 ms for parser and 1282 to 1230 ms for compiler. These measurements establish no isolated speedup from this change.
